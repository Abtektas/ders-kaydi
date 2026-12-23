using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Threading;
using ScreenRecorderLib;

namespace DersKaydi;

internal sealed class RecordingRequest
{
    public string Path = "";
    public string DisplayName = "";
    public string? MicrophoneId;
    public bool SystemSound;
}

/// <summary>
/// Records one screen as 1080p, 60 fps MP4. Tries H.265 on the graphics card first, then H.264 on the graphics
/// card, then H.264 on the processor. All events are raised on the thread that created the object.
/// </summary>
internal sealed class LessonRecorder
{
    private const int Width = 1920, Height = 1080, FramesPerSecond = 60;

    // An encoder that cannot do the job fails before this many frames, so the next one is tried.
    private const int FramesUntilTrusted = 5;

    private enum Attempt { H265Hardware, H264Hardware, H264Software }

    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;
    private readonly RecordingRequest _request;
    private readonly Queue<Attempt> _attempts = new();
    private Recorder? _recorder;
    private string? _microphoneSourceId;
    private bool _started;
    private bool _stopRequested;
    private volatile float _microphoneLevel;

    public event Action? Started;
    public event Action? Completed;
    public event Action<string>? Failed;

    public LessonRecorder(RecordingRequest request)
    {
        _request = request;
        if (Native.HasHardwareH265Encoder())
            _attempts.Enqueue(Attempt.H265Hardware);
        _attempts.Enqueue(Attempt.H264Hardware);
        _attempts.Enqueue(Attempt.H264Software);
    }

    /// <summary>The loudest microphone sample (0 to 1) since the last call.</summary>
    public float TakeMicrophoneLevel()
    {
        float level = _microphoneLevel;
        _microphoneLevel = 0;
        return level;
    }

    public static List<RecordableDisplay> Displays() => Recorder.GetDisplays();

    public static List<RecordableAudioCaptureDevice> Microphones() =>
        Recorder.GetSystemAudioCaptureDevices().OrderByDescending(d => d.IsDefaultDevice).ToList();

    public void Start()
    {
        System.IO.File.Delete(Payload.RecordingLogPath);
        StartNext();
    }

    public void Pause() => _recorder?.Pause();

    public void Resume() => _recorder?.Resume();

    public void Stop()
    {
        _stopRequested = true;
        _recorder?.Stop();
    }

    private void StartNext()
    {
        var recorder = Recorder.CreateRecorder(Options(_attempts.Dequeue()));
        _recorder = recorder;

        recorder.OnFrameRecorded += (_, e) =>
        {
            if (e.FrameNumber == FramesUntilTrusted)
                Post(() =>
                {
                    _started = true;
                    Started?.Invoke();
                });
        };
        recorder.OnAudioPacketRecorded += (_, e) =>
        {
            foreach (var source in e.AudioData?.Sources ?? Enumerable.Empty<AudioPacketSource>())
                if (source.Id == _microphoneSourceId)
                    _microphoneLevel = Math.Max(_microphoneLevel, (float)source.Gain);
        };
        recorder.OnRecordingComplete += (_, _) => Post(() =>
        {
            Release(recorder);
            Completed?.Invoke();
        });
        recorder.OnRecordingFailed += (_, e) => Post(() =>
        {
            Release(recorder);
            if (!_started && !_stopRequested && _attempts.Count > 0)
                StartNext();
            else
                Failed?.Invoke(e.Error);
        });

        recorder.Record(_request.Path);
    }

    private RecorderOptions Options(Attempt attempt)
    {
        var sound = new AudioOptions
        {
            Bitrate = AudioBitrate.bitrate_192kbps,
            Channels = AudioChannels.Stereo,
        };
        if (_request.SystemSound && LoopbackAudioSource.Default is { } speakers)
            sound.AudioSources.Add(speakers);
        if (_request.MicrophoneId is { } id)
        {
            var microphone = new CaptureAudioSource(id);
            _microphoneSourceId = microphone.ID;
            sound.AudioSources.Add(microphone);
        }
        sound.IsAudioEnabled = sound.AudioSources.Count > 0;

        var options = RecorderOptions.Default;
        options.AudioOptions = sound;
        options.SourceOptions.RecordingSources.Add(new DisplayRecordingSource(_request.DisplayName));
        options.OutputOptions = new OutputOptions
        {
            OutputFrameSize = new ScreenSize(Width, Height),
            Stretch = StretchMode.Uniform,
        };
        options.VideoEncoderOptions = new VideoEncoderOptions
        {
            Encoder = attempt == Attempt.H265Hardware ? new H265VideoEncoder() : new H264VideoEncoder(),
            IsHardwareEncodingEnabled = attempt != Attempt.H264Software,
            Framerate = FramesPerSecond,
            IsFixedFramerate = true,
            // High enough to keep small text sharp. The bitrate only matters to encoders without a quality mode.
            Quality = 80,
            Bitrate = 8_000_000,
            // A fragmented file stays playable if the computer dies in the middle of a lesson.
            IsFragmentedMp4Enabled = true,
        };
        // Kept for the last recording only, to find out what went wrong on a computer we cannot see.
        bool trace = Environment.GetEnvironmentVariable("DERSKAYDI_TRACE") == "1";
        options.LogOptions = new LogOptions
        {
            IsLogEnabled = true,
            LogFilePath = Payload.RecordingLogPath,
            LogSeverityLevel = trace ? LogLevel.Trace : LogLevel.Warn,
        };
        return options;
    }

    // Disposing waits for the library's own thread, which is the one that raised the event.
    private void Release(Recorder recorder)
    {
        _recorder = null;
        Task.Run(() => recorder.Dispose());
    }

    private void Post(Action action) => _dispatcher.BeginInvoke(action);
}
