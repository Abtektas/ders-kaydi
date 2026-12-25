using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using static DersKaydi.Texts;

namespace DersKaydi;

/// <summary>The small strip shown while recording. It is visible to the teacher but not in the video.</summary>
internal partial class RecordingBar : Window
{
    private const int LaserHotKey = 1;

    // A working microphone always picks up some noise. Total silence means it is muted, unplugged or blocked.
    private const float SilentLevel = 0.0005f;
    private static readonly TimeSpan SilenceBeforeWarning = TimeSpan.FromSeconds(6);

    private static readonly TimeSpan PictureLossBeforeWarning = TimeSpan.FromSeconds(4);

    private readonly LessonRecorder _recorder;
    private readonly bool _hasMicrophone;
    private readonly LaserPointer _laser = new();
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(100) };
    private DateTime _lastSound = DateTime.UtcNow;
    private DateTime _lastPicture = DateTime.UtcNow;
    private bool _paused;
    private bool _stopping;
    private bool _finished;

    public event Action? StopRequested;

    public RecordingBar(LessonRecorder recorder, bool hasMicrophone, bool laserOn)
    {
        InitializeComponent();
        _recorder = recorder;
        _hasMicrophone = hasMicrophone;
        MicrophonePanel.Visibility = hasMicrophone ? Visibility.Visible : Visibility.Collapsed;
        _timer.Tick += (_, _) => Refresh();
        _timer.Start();
        Loaded += (_, _) =>
        {
            Left = SystemParameters.WorkArea.Right - ActualWidth - 16;
            Top = SystemParameters.WorkArea.Bottom - ActualHeight - 16;
            SetLaser(laserOn);
        };
    }

    /// <summary>Closes the strip for good. Closing it any other way stops the recording instead.</summary>
    public void Finish()
    {
        _finished = true;
        Close();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var source = (HwndSource)PresentationSource.FromVisual(this)!;
        // The test shows the strip once, to take its picture.
        if (Environment.GetEnvironmentVariable("DERSKAYDI_SHOW_STRIP") != "1")
            Native.HideFromCapture(source.Handle);
        source.AddHook(OnMessage);
        if (!Native.RegisterHotKey(source.Handle, LaserHotKey, Native.MOD_NOREPEAT, Native.VK_F9))
            LaserButton.Content = T("Laser", "Lazer");
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (_finished)
            return;
        e.Cancel = true;
        RequestStop();
    }

    protected override void OnClosed(EventArgs e)
    {
        _timer.Stop();
        _laser.Close();
        Native.UnregisterHotKey(new WindowInteropHelper(this).Handle, LaserHotKey);
        base.OnClosed(e);
    }

    private IntPtr OnMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (message == Native.WM_HOTKEY && wParam.ToInt32() == LaserHotKey)
        {
            SetLaser(!_laser.IsVisible);
            handled = true;
        }
        return IntPtr.Zero;
    }

    private void Refresh()
    {
        TimeSpan elapsed = _recorder.Elapsed;
        Clock.Text = elapsed.ToString(elapsed.TotalHours >= 1 ? @"h\:mm\:ss" : @"mm\:ss");
        DateTime now = DateTime.UtcNow;
        float level = _recorder.TakeMicrophonePeak();
        // Loudness is perceived on a curve. The root makes quiet speech visible on the bar.
        MicrophoneLevel.Value = Math.Sqrt(level);
        if (level > SilentLevel || _paused)
            _lastSound = now;
        if (_recorder.IsCapturing || _paused)
            _lastPicture = now;

        string? warning =
            now - _lastPicture > PictureLossBeforeWarning
                ? T("Windows does not allow recording the screen right now. Recording will continue by itself.", "Windows şu an ekranı kaydettirmiyor. Kayıt kendiliğinden devam edecek.")
            : _hasMicrophone && now - _lastSound > SilenceBeforeWarning
                ? T("The microphone is silent. Check that it is connected and switched on.", "Mikrofondan ses gelmiyor. Mikrofonun takılı ve açık olduğuna bakın.")
            : null;
        Warning.Text = warning ?? "";
        Warning.Visibility = warning == null ? Visibility.Collapsed : Visibility.Visible;
    }

    private void SetLaser(bool on)
    {
        if (on)
            _laser.Show();
        else
            _laser.Hide();
        LaserButton.Background = on ? new SolidColorBrush(Color.FromRgb(255, 226, 222)) : Brushes.White;
        LaserButton.BorderBrush = (Brush)FindResource(on ? "Record" : "Line");
    }

    private void ToggleLaser(object sender, RoutedEventArgs e) => SetLaser(!_laser.IsVisible);

    private async void TogglePause(object sender, RoutedEventArgs e)
    {
        _paused = !_paused;
        PauseButton.Content = _paused ? T("Resume", "Devam et") : T("Pause", "Duraklat");
        Light.Fill = _paused ? Brushes.Gray : (Brush)FindResource("Record");
        if (!_paused)
        {
            _recorder.Resume();
            return;
        }
        PauseButton.IsEnabled = false;
        await _recorder.PauseAsync();
        PauseButton.IsEnabled = true;
    }

    private void Stop(object sender, RoutedEventArgs e) => RequestStop();

    private void RequestStop()
    {
        if (_stopping)
            return;
        _stopping = true;
        IsEnabled = false;
        StopRequested?.Invoke();
    }

    private void Drag(object sender, MouseButtonEventArgs e) => DragMove();
}
