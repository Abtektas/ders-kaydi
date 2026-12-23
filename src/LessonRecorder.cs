using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Threading;
using System.Threading.Tasks;

namespace DersKaydi;

/// <summary>
/// Records one screen as 1080p, 60 fps MP4 parts in a folder. FFmpeg captures and encodes the picture, and we feed
/// it the mixed sound. Pausing ends a part and resuming begins one. A new part also begins by itself when Windows
/// interrupts the capture, which it does for a lock screen, a permission prompt or a projector being plugged in.
/// </summary>
internal sealed class LessonRecorder : IDisposable
{
    private readonly RecordingFolder _folder;
    private readonly Display _display;
    private readonly SoundSource? _microphone;
    private readonly List<SoundSource> _sounds = new();
    private string _encoder = Encoder.Software;
    private bool _useGdi;
    private RecordingPart? _part;
    private int _partCount;
    private bool _wanted;
    private Task _recording = Task.CompletedTask;
    private TimeSpan _finishedParts;

    public LessonRecorder(RecordingFolder folder, Display display, string? microphoneId, bool computerSound)
    {
        _folder = folder;
        _display = display;
        File.Delete(Payload.RecordingLogPath);
        if (microphoneId != null)
            _sounds.Add(_microphone = new SoundSource(microphoneId));
        if (computerSound)
            _sounds.Add(new SoundSource(null));
    }

    public TimeSpan Elapsed => _finishedParts + (_part?.Position ?? TimeSpan.Zero);

    /// <summary>False while Windows does not let us see the screen.</summary>
    public bool IsCapturing => _part?.HasPicture == true;

    /// <summary>The loudest microphone sample (0 to 1) since the last call.</summary>
    public float TakeMicrophonePeak() => _microphone?.TakePeak() ?? 0;

    /// <summary>Returns once the first pictures are recorded. Throws if that is impossible.</summary>
    public async Task StartAsync()
    {
        _encoder = await Encoder.FindBestAsync();
        if (!await TryFirstPartAsync())
        {
            // The fast way to read the screen needs a working graphics driver. The old way always works.
            _useGdi = true;
            if (!await TryFirstPartAsync())
            {
                _encoder = Encoder.Software;
                if (!await TryFirstPartAsync())
                    throw new IOException(FFmpeg.LastLine(_part!.Log));
            }
        }
        _wanted = true;
        _recording = KeepRecordingAsync();
    }

    public async Task PauseAsync()
    {
        _wanted = false;
        _part?.RequestStop();
        await _recording;
    }

    public void Resume()
    {
        _wanted = true;
        BeginPart();
        _recording = KeepRecordingAsync();
    }

    public void Dispose()
    {
        foreach (var sound in _sounds)
            sound.Dispose();
    }

    private async Task<bool> TryFirstPartAsync()
    {
        BeginPart();
        await Task.WhenAny(_part!.FirstPicture, _part.Ended, Task.Delay(TimeSpan.FromSeconds(20)));
        if (IsCapturing)
            return true;
        _part.RequestStop();
        await _part.Ended;
        return false;
    }

    private void BeginPart() =>
        _part = new RecordingPart(_folder.PartPath(++_partCount), _display, _useGdi, _encoder, _sounds);

    private async Task KeepRecordingAsync()
    {
        while (true)
        {
            await _part!.Ended;
            _finishedParts += _part.Position;
            _part = null;
            if (!_wanted)
                return;
            await Task.Delay(1000);
            if (!_wanted)
                return;
            BeginPart();
        }
    }
}

/// <summary>One run of FFmpeg, writing one file.</summary>
internal sealed class RecordingPart
{
    // The newest sound is still on its way from the sound card, so the mix runs a little behind.
    private const int SoundDelay = SampleClock.Rate / 5;
    private const int MixSize = SampleClock.Rate / 50;

    private readonly Process _process;
    private readonly IReadOnlyList<SoundSource> _sounds;
    private readonly NamedPipeServerStream? _pipe;
    private readonly TaskCompletionSource<bool> _firstPicture = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly long _startSample;
    private long _positionTicks;

    public RecordingPart(string path, Display display, bool useGdi, string encoder, IReadOnlyList<SoundSource> sounds)
    {
        _sounds = sounds;
        string soundInput = "", soundOutput = "";
        if (sounds.Count > 0)
        {
            string name = "DersKaydi-" + Guid.NewGuid().ToString("N");
            _pipe = CreatePrivatePipe(name);
            soundInput = $@"-thread_queue_size 4096 -probesize 32 -analyzeduration 0 -f s16le -ar {SampleClock.Rate} -ac 2 -i \\.\pipe\{name} ";
            soundOutput = "-map 0:a -c:a aac -b:a 192k ";
        }

        // Sound and picture both count from this moment. The first picture comes later, and "setpts" works out by how
        // much. "fps" then fills the beginning and keeps the rate at exactly 60.
        _startSample = SampleClock.Now;
        long startMicroseconds = (DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).Ticks / 10;
        string device, screenInput, screen;
        if (useGdi)
        {
            // Stamps every picture with the time of day, which -copyts preserves.
            device = "-copyts ";
            screenInput = "-thread_queue_size 64 -f gdigrab -framerate 60 " +
                          $"-offset_x {display.Left} -offset_y {display.Top} -video_size {display.Width}x{display.Height} -i desktop ";
            screen = $"[{(sounds.Count > 0 ? 1 : 0)}:v]setpts='PTS-{startMicroseconds}/1000000/TB'";
        }
        else
        {
            // Stamps pictures from zero, so the time of day is noted when the first one arrives.
            device = $"-init_hw_device d3d11va=screen:{display.Adapter} -filter_hw_device screen ";
            screenInput = "";
            screen = $"ddagrab=output_idx={display.Output}:framerate=60," +
                     $"setpts='PTS-STARTPTS+if(eq(N,0),st(0,(RTCTIME-{startMicroseconds})/1000000/TB),ld(0))'," +
                     "hwdownload,format=bgra";
        }

        string arguments =
            $"-loglevel warning -y {device}{soundInput}{screenInput}-filter_complex \"{screen}," +
            "scale=1920:1080:force_original_aspect_ratio=decrease:force_divisible_by=2:flags=bicubic:out_color_matrix=bt709:out_range=tv," +
            "pad=1920:1080:-1:-1,setsar=1,format=nv12,fps=60:start_time=0[v]\" " +
            $"-map [v] {encoder}{FFmpeg.Tag(encoder.Contains("hevc"))} -g 120 " +
            "-colorspace bt709 -color_primaries bt709 -color_trc bt709 -color_range tv " + soundOutput +
            // This kind of MP4 is written in small complete pieces, so it survives a crash.
            "-movflags +frag_keyframe+empty_moov+default_base_moof -max_muxing_queue_size 4096 " +
            $"-stats_period 0.25 -progress pipe:1 -f mp4 {FFmpeg.Quote(path)}";
        _process = FFmpeg.Start(arguments);
        Ended = RunAsync(arguments);
    }

    public Task Ended { get; }

    public Task FirstPicture => _firstPicture.Task;

    public bool HasPicture => _firstPicture.Task.IsCompleted && !Ended.IsCompleted;

    public TimeSpan Position => new(Interlocked.Read(ref _positionTicks));

    public string Log { get; private set; } = "";

    /// <summary>Asks FFmpeg to finish the file. "Ended" completes when it has.</summary>
    public void RequestStop()
    {
        try
        {
            _process.StandardInput.Write('q');
            _process.StandardInput.Flush();
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException)
        {
            // It already ended.
        }
        // The file is complete up to the last second or two even if FFmpeg has to be stopped the hard way.
        Task.Delay(TimeSpan.FromSeconds(20)).ContinueWith(_ =>
        {
            if (!Ended.IsCompleted)
                FFmpeg.Kill(_process);
        });
    }

    private async Task RunAsync(string arguments)
    {
        Task<string> log = _process.StandardError.ReadToEndAsync();
        if (_pipe != null)
            new Thread(SendSound) { IsBackground = true, Name = "Mixer" }.Start();
        await FFmpeg.FollowProgressAsync(_process, position =>
        {
            if (position <= TimeSpan.Zero)
                return;
            Interlocked.Exchange(ref _positionTicks, position.Ticks);
            _firstPicture.TrySetResult(true);
        });
        Log = await log;
        await Task.Run(_process.WaitForExit);
        _pipe?.Dispose();
        File.AppendAllText(Payload.RecordingLogPath,
            $"{DateTime.Now:HH:mm:ss} exit {_process.ExitCode}\r\n{arguments}\r\n{Log}\r\n");
        _process.Dispose();
    }

    private void SendSound()
    {
        try
        {
            _pipe!.WaitForConnection();
            float[] mix = new float[MixSize * 2];
            byte[] bytes = new byte[MixSize * 4];
            for (long at = _startSample; ; at += MixSize)
            {
                while (SampleClock.Now - SoundDelay < at + MixSize)
                    Thread.Sleep(5);
                Array.Clear(mix, 0, mix.Length);
                foreach (var sound in _sounds)
                    sound.AddTo(mix, at);
                for (int i = 0; i < mix.Length; i++)
                {
                    short sample = (short)(Math.Max(-1f, Math.Min(1f, mix[i])) * short.MaxValue);
                    bytes[i * 2] = (byte)sample;
                    bytes[i * 2 + 1] = (byte)(sample >> 8);
                }
                _pipe.Write(bytes, 0, bytes.Length);
            }
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException or InvalidOperationException)
        {
            // FFmpeg ended and closed the pipe.
        }
    }

    // By default Windows lets every user of the computer read from a pipe. This one carries the microphone.
    private static NamedPipeServerStream CreatePrivatePipe(string name)
    {
        var security = new PipeSecurity();
        using (var user = WindowsIdentity.GetCurrent())
            security.AddAccessRule(new PipeAccessRule(user.User!, PipeAccessRights.FullControl, AccessControlType.Allow));
        return new NamedPipeServerStream(name, PipeDirection.Out, 1, PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous, 0, 1 << 20, security);
    }
}
