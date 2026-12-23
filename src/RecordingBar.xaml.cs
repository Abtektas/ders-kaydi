using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace DersKaydi;

/// <summary>The small strip shown while recording. It is visible to the teacher but not in the video.</summary>
internal partial class RecordingBar : Window
{
    private const int LaserHotKey = 1;

    // A working microphone always picks up some noise. Total silence means it is muted, unplugged or blocked.
    private const float SilentLevel = 0.0005f;
    private static readonly TimeSpan SilenceBeforeWarning = TimeSpan.FromSeconds(6);

    private readonly LessonRecorder _recorder;
    private readonly bool _hasMicrophone;
    private readonly LaserPointer _laser = new();
    private readonly Stopwatch _elapsed = Stopwatch.StartNew();
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(100) };
    private TimeSpan _lastSound;
    private bool _stopping;
    private bool _finished;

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
        Native.HideFromCapture(source.Handle);
        source.AddHook(OnMessage);
        if (!Native.RegisterHotKey(source.Handle, LaserHotKey, Native.MOD_NOREPEAT, Native.VK_F9))
            LaserButton.Content = "Lazer";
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
        TimeSpan now = _elapsed.Elapsed;
        Clock.Text = now.ToString(now.TotalHours >= 1 ? @"h\:mm\:ss" : @"mm\:ss");
        if (!_hasMicrophone || !_elapsed.IsRunning)
            return;

        float level = _recorder.TakeMicrophoneLevel();
        // Loudness is perceived on a curve. The root makes quiet speech visible on the bar.
        MicrophoneLevel.Value = Math.Sqrt(level);
        if (level > SilentLevel)
            _lastSound = now;
        SilenceWarning.Visibility = now - _lastSound > SilenceBeforeWarning ? Visibility.Visible : Visibility.Collapsed;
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

    private void TogglePause(object sender, RoutedEventArgs e)
    {
        if (_elapsed.IsRunning)
        {
            _recorder.Pause();
            _elapsed.Stop();
        }
        else
        {
            _recorder.Resume();
            _elapsed.Start();
            _lastSound = _elapsed.Elapsed;
        }
        PauseButton.Content = _elapsed.IsRunning ? "Duraklat" : "Devam et";
        Light.Fill = _elapsed.IsRunning ? (Brush)FindResource("Record") : Brushes.Gray;
    }

    private void Stop(object sender, RoutedEventArgs e) => RequestStop();

    private void RequestStop()
    {
        if (_stopping)
            return;
        _stopping = true;
        _elapsed.Stop();
        IsEnabled = false;
        _recorder.Stop();
    }

    private void Drag(object sender, MouseButtonEventArgs e) => DragMove();
}
