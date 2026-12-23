using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using Microsoft.Win32;
using ScreenRecorderLib;

namespace DersKaydi;

public partial class MainWindow : Window
{
    // A recording keeps this ending until it is finished, so an interrupted lesson is easy to spot and repair.
    private const string UnfinishedSuffix = " (tamamlanmadı).mp4";
    private const long LowDiskSpace = 5L * 1024 * 1024 * 1024;

    private static readonly string Folder =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "Ders Kayıtları");

    private RecordingBar? _bar;
    private CancellationTokenSource? _conversion;
    private bool _busy;
    private bool _closeWhenIdle;
    private string? _result;

    public MainWindow()
    {
        InitializeComponent();
        Loaded += async (_, _) =>
        {
            RefreshDevices();
            await RepairUnfinishedAsync();
        };
        // Picks up a microphone or projector that was plugged in while the window was in the background.
        Activated += (_, _) =>
        {
            if (IsLoaded)
                RefreshDevices();
        };
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (_conversion != null)
        {
            var answer = MessageBox.Show(this, "Dönüştürme sürüyor. Yarıda bırakıp çıkmak istiyor musunuz?", Title,
                MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No);
            // Stay open until the partial file is cleaned up. SetIdle closes the window then.
            _closeWhenIdle = answer == MessageBoxResult.Yes;
            e.Cancel = _conversion != null;
            if (_closeWhenIdle)
                _conversion?.Cancel();
        }
        else if (_busy)
        {
            e.Cancel = true;
        }
    }

    private void RefreshDevices()
    {
        var displays = LessonRecorder.Displays();
        string? display = (DisplayList.SelectedItem as RecordableDisplay)?.DeviceName
                          ?? DisplayRecordingSource.MainMonitor?.DeviceName;
        DisplayList.ItemsSource = displays;
        DisplayList.SelectedItem = displays.FirstOrDefault(d => d.DeviceName == display) ?? displays.FirstOrDefault();
        DisplayPanel.Visibility = displays.Count > 1 ? Visibility.Visible : Visibility.Collapsed;

        var microphones = LessonRecorder.Microphones();
        string? microphone = (MicrophoneList.SelectedItem as RecordableAudioCaptureDevice)?.DeviceName;
        MicrophoneList.ItemsSource = microphones;
        MicrophoneList.SelectedItem =
            microphones.FirstOrDefault(m => m.DeviceName == microphone) ?? microphones.FirstOrDefault();
        bool any = microphones.Count > 0;
        MicrophoneSwitch.IsEnabled = any;
        MicrophoneList.Visibility = any ? Visibility.Visible : Visibility.Collapsed;
        NoMicrophone.Visibility = any ? Visibility.Collapsed : Visibility.Visible;
    }

    private void StartRecording(object sender, RoutedEventArgs e)
    {
        RefreshDevices();
        if (DisplayList.SelectedItem is not RecordableDisplay display)
        {
            App.ShowError("Kayıt başlatılamadı.", "Kaydedilecek ekran bulunamadı.");
            return;
        }

        Directory.CreateDirectory(Folder);
        if (new DriveInfo(Path.GetPathRoot(Folder)).AvailableFreeSpace < LowDiskSpace
            && MessageBox.Show(this, "Bilgisayarda az yer kalmış. Uzun bir ders sığmayabilir. Yine de başlansın mı?", Title,
                MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes)
            return;

        var microphone = MicrophoneSwitch.IsChecked == true
            ? MicrophoneList.SelectedItem as RecordableAudioCaptureDevice
            : null;
        string recording = Path.Combine(Folder, $"Ders {DateTime.Now:yyyy-MM-dd HH.mm.ss}{UnfinishedSuffix}");

        SetBusy("Kayıt başlıyor…");
        LessonRecorder recorder;
        try
        {
            recorder = new LessonRecorder(new RecordingRequest
            {
                Path = recording,
                DisplayName = display.DeviceName,
                MicrophoneId = microphone?.DeviceName,
                SystemSound = SystemSoundSwitch.IsChecked == true,
            });
            recorder.Started += () =>
            {
                Hide();
                _bar = new RecordingBar(recorder, microphone != null, LaserSwitch.IsChecked == true);
                _bar.Show();
            };
            recorder.Completed += async () =>
            {
                RecordingEnded();
                await FinishAsync(recording);
            };
            recorder.Failed += async error =>
            {
                bool wasRecording = _bar != null;
                RecordingEnded();
                App.ShowError(wasRecording
                    ? "Kayıt beklenmedik şekilde durdu. O ana kadarki bölüm kurtarılacak."
                    : "Kayıt başlatılamadı.", error);
                if (wasRecording)
                    await FinishAsync(recording);
                else
                    File.Delete(recording);
            };
            Native.KeepAwake(true);
            recorder.Start();
        }
        catch (Exception ex)
        {
            RecordingEnded();
            App.ShowError("Kayıt başlatılamadı.", ex.Message);
        }
    }

    private void RecordingEnded()
    {
        Native.KeepAwake(false);
        _bar?.Finish();
        _bar = null;
        SetIdle();
        Show();
        Activate();
    }

    private async Task FinishAsync(string recording)
    {
        string output = FreeName(recording.Substring(0, recording.Length - UnfinishedSuffix.Length));
        SetBusy("Video hazırlanıyor…");
        try
        {
            await VideoTools.FinishAsync(recording, output);
            File.Delete(recording);
            ShowResult(output, "Video hazır");
        }
        catch (Exception ex)
        {
            // The unfinished file stays where it is: it is playable and is tried again on the next start.
            App.ShowError($"Video tamamlanamadı, ama kayıt duruyor:\n{recording}", ex.Message);
        }
        finally
        {
            SetIdle();
        }
    }

    private async Task RepairUnfinishedAsync()
    {
        if (!Directory.Exists(Folder))
            return;
        foreach (string recording in Directory.GetFiles(Folder, "*" + UnfinishedSuffix))
            await FinishAsync(recording);
    }

    private async void Convert(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Dönüştürülecek videoyu seçin",
            Filter = "MP4 video|*.mp4",
            InitialDirectory = Directory.Exists(Folder) ? Folder : "",
            FileName = _result != null && File.Exists(_result) ? Path.GetFileName(_result) : "",
        };
        if (dialog.ShowDialog(this) != true)
            return;

        string input = dialog.FileName;
        SetBusy("Video inceleniyor…");
        try
        {
            var info = await VideoTools.InspectAsync(input);
            bool toH265 = !info.IsH265;
            string question = toH265
                ? "Bu video H.264 biçiminde.\n\nDaha az yer kaplayan H.265 kopyası hazırlansın mı?"
                : "Bu video H.265 biçiminde.\n\nHer cihazda açılan H.264 kopyası hazırlansın mı?";
            if (MessageBox.Show(this, question + " Asıl video silinmez.", Title,
                    MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
                return;

            string output = FreeName(Path.Combine(Path.GetDirectoryName(input)!,
                Path.GetFileNameWithoutExtension(input) + (toH265 ? " H265" : " H264")));
            _conversion = new CancellationTokenSource();
            SetBusy("Video dönüştürülüyor…", canCancel: true);
            Native.KeepAwake(true);
            await VideoTools.ConvertAsync(input, toH265, output, info.Duration,
                new Progress<double>(value =>
                {
                    BusyProgress.IsIndeterminate = false;
                    BusyProgress.Value = value;
                    BusyText.Text = $"Video dönüştürülüyor… %{value * 100:0}";
                }), _conversion.Token);
            ShowResult(output, "Dönüştürüldü");
        }
        catch (OperationCanceledException)
        {
            // The user chose this. The partial file is already gone.
        }
        catch (Exception ex)
        {
            App.ShowError("Video dönüştürülemedi.", ex.Message);
        }
        finally
        {
            Native.KeepAwake(false);
            _conversion?.Dispose();
            _conversion = null;
            SetIdle();
        }
    }

    private void CancelConversion(object sender, RoutedEventArgs e) => _conversion?.Cancel();

    private void PlayResult(object sender, RoutedEventArgs e)
    {
        if (_result != null)
            OpenWithWindows(_result);
    }

    private void OpenFolder(object sender, RoutedEventArgs e)
    {
        Directory.CreateDirectory(Folder);
        OpenWithWindows(Folder);
    }

    private static void OpenWithWindows(string path)
    {
        try
        {
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            App.ShowError("Açılamadı.", ex.Message);
        }
    }

    private void ShowResult(string path, string message)
    {
        _result = path;
        ResultText.Text = $"{message}: {Path.GetFileName(path)} ({new FileInfo(path).Length / 1048576.0:0.#} MB)";
        ResultPanel.Visibility = Visibility.Visible;
    }

    private void SetBusy(string message, bool canCancel = false)
    {
        _busy = true;
        Choices.IsEnabled = StartButton.IsEnabled = ConvertButton.IsEnabled = false;
        ResultPanel.Visibility = Visibility.Collapsed;
        BusyPanel.Visibility = Visibility.Visible;
        BusyText.Text = message;
        BusyProgress.IsIndeterminate = true;
        CancelButton.Visibility = canCancel ? Visibility.Visible : Visibility.Collapsed;
    }

    private void SetIdle()
    {
        _busy = false;
        Choices.IsEnabled = StartButton.IsEnabled = ConvertButton.IsEnabled = true;
        BusyPanel.Visibility = Visibility.Collapsed;
        if (_closeWhenIdle)
            Close();
    }

    private static string FreeName(string pathWithoutExtension)
    {
        string path = pathWithoutExtension + ".mp4";
        for (int i = 2; File.Exists(path); i++)
            path = $"{pathWithoutExtension} ({i}).mp4";
        return path;
    }
}
