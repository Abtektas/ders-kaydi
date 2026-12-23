using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace DersKaydi;

internal sealed class Microphone
{
    public string Id = "";
    public string Name { get; set; } = "";

    /// <summary>Connected microphones, the one Windows prefers first.</summary>
    public static List<Microphone> All()
    {
        using var devices = new MMDeviceEnumerator();
        string? preferred = null;
        if (devices.HasDefaultAudioEndpoint(DataFlow.Capture, Role.Console))
            using (var device = devices.GetDefaultAudioEndpoint(DataFlow.Capture, Role.Console))
                preferred = device.ID;
        return devices.EnumerateAudioEndPoints(DataFlow.Capture, DeviceState.Active)
            .Select(device => new Microphone { Id = device.ID, Name = device.FriendlyName })
            .OrderByDescending(m => m.Id == preferred)
            .ToList();
    }
}

/// <summary>Time shared by sound and picture, counted in sound samples of the computer's steady clock.</summary>
internal static class SampleClock
{
    public const int Rate = 48000;
    private const double UnitsPerSecond = 10_000_000; // Windows stamps sound packets in units of 100 ns.

    public static long Now => FromStamp((long)(Stopwatch.GetTimestamp() * (UnitsPerSecond / Stopwatch.Frequency)));

    public static long FromStamp(long stamp) => (long)(stamp * (Rate / UnitsPerSecond));
}

/// <summary>
/// Listens to the microphone or to what the computer plays, and keeps the last seconds in a buffer in which every
/// sample sits at the moment it was heard. Windows sends nothing while the computer is silent, and every sound card
/// runs slightly fast or slow, so simply appending packets would let the sound drift away from the picture.
/// </summary>
internal sealed class SoundSource : IDisposable
{
    private const int Channels = 2;
    private const int Capacity = SampleClock.Rate * 10;
    private const int Gap = SampleClock.Rate / 50;       // 20 ms: more than this is a real pause
    private const int Drift = SampleClock.Rate / 200;    // 5 ms: corrected one sample at a time, which nobody hears

    private const AudioClientStreamFlags ConvertForUs =
        AudioClientStreamFlags.AutoConvertPcm | AudioClientStreamFlags.SrcDefaultQuality;

    private readonly string? _microphoneId;
    private readonly float[] _buffer = new float[Capacity * Channels];
    private readonly object _lock = new();
    private readonly Thread _thread;
    private volatile bool _stop;
    private long _end;           // Everything before this moment is in the buffer.
    private double _averageLag;
    private float _peak;

    /// <param name="microphoneId">The microphone to use, or null for the computer's own sound.</param>
    public SoundSource(string? microphoneId)
    {
        _microphoneId = microphoneId;
        _end = SampleClock.Now;
        _thread = new Thread(Listen) { IsBackground = true, Name = microphoneId == null ? "Computer sound" : "Microphone" };
        _thread.Start();
    }

    public void Dispose()
    {
        _stop = true;
        _thread.Join();
    }

    /// <summary>The loudest sample (0 to 1) since the last call.</summary>
    public float TakePeak()
    {
        lock (_lock)
        {
            float peak = _peak;
            _peak = 0;
            return peak;
        }
    }

    /// <summary>Adds this source to a mix that begins at the given moment. Missing sound counts as silence.</summary>
    public void AddTo(float[] mix, long start)
    {
        lock (_lock)
        {
            long from = Math.Max(start, _end - Capacity);
            long to = Math.Min(start + mix.Length / Channels, _end);
            for (long at = from; at < to; at++)
            for (int c = 0; c < Channels; c++)
                mix[(at - start) * Channels + c] += _buffer[at % Capacity * Channels + c];
        }
    }

    private void Listen()
    {
        while (!_stop)
        {
            try
            {
                ListenToDevice();
            }
            catch (Exception ex) when (ex is COMException or UnauthorizedAccessException or InvalidOperationException)
            {
                // Unplugged, switched off or blocked. The strip warns about the silence, and we keep trying.
                Thread.Sleep(500);
            }
        }
    }

    /// <summary>Returns when the computer's sound moves to another device, such as headphones that were plugged in.</summary>
    private void ListenToDevice()
    {
        using var devices = new MMDeviceEnumerator();
        using var device = _microphoneId != null
            ? devices.GetDevice(_microphoneId)
            : devices.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
        using var client = device.AudioClient;
        client.Initialize(AudioClientShareMode.Shared,
            _microphoneId != null ? ConvertForUs : ConvertForUs | AudioClientStreamFlags.Loopback,
            2_000_000, 0, WaveFormat.CreateIeeeFloatWaveFormat(SampleClock.Rate, Channels), Guid.Empty);
        using var capture = client.AudioCaptureClient;
        client.Start();

        var sinceCheck = Stopwatch.StartNew();
        float[] packet = new float[SampleClock.Rate / 10 * Channels];
        while (!_stop)
        {
            Thread.Sleep(10);
            while (capture.GetNextPacketSize() > 0)
            {
                IntPtr data = capture.GetBuffer(out int count, out AudioClientBufferFlags flags, out _, out long stamp);
                if (packet.Length < count * Channels)
                    packet = new float[count * Channels];
                if ((flags & AudioClientBufferFlags.Silent) != 0)
                    Array.Clear(packet, 0, count * Channels);
                else
                    Marshal.Copy(data, packet, 0, count * Channels);
                capture.ReleaseBuffer(count);

                long now = SampleClock.Now;
                long heardAt = SampleClock.FromStamp(stamp);
                bool trusted = (flags & AudioClientBufferFlags.TimestampError) == 0
                               && Math.Abs(now - heardAt) < SampleClock.Rate;
                Store(packet, count, trusted ? heardAt : now - count);
            }

            if (_microphoneId == null && sinceCheck.ElapsedMilliseconds > 1000)
            {
                sinceCheck.Restart();
                using var current = devices.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
                if (current.ID != device.ID)
                    return;
            }
        }
    }

    private void Store(float[] packet, int count, long heardAt)
    {
        lock (_lock)
        {
            int first = 0;
            long lag = heardAt - _end;
            if (lag > Gap)
            {
                for (long at = Math.Max(_end, heardAt - Capacity); at < heardAt; at++)
                    Put(at, 0, 0);
                _end = heardAt;
                _averageLag = 0;
            }
            else if (lag < -Gap)
            {
                first = (int)Math.Min(count, -lag);
                _averageLag = 0;
            }
            else
            {
                _averageLag += (lag - _averageLag) * 0.02;
                if (_averageLag < -Drift)
                    first = 1;
                else if (_averageLag > Drift && count > 0)
                    Put(_end++, packet[0], packet[1]);
            }

            for (int i = first; i < count; i++)
            {
                float left = packet[i * Channels], right = packet[i * Channels + 1];
                _peak = Math.Max(_peak, Math.Max(Math.Abs(left), Math.Abs(right)));
                Put(_end++, left, right);
            }
        }
    }

    private void Put(long at, float left, float right)
    {
        long i = at % Capacity * Channels;
        _buffer[i] = left;
        _buffer[i + 1] = right;
    }
}
