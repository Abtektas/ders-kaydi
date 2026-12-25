using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using Microsoft.Win32;

namespace DersKaydi;

public partial class MainWindow : Window
{
    private const long LowDiskSpace = 5L * 1024 * 1024 * 1024;

    private static readonly string Folder =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "Ders Kayıtları");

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
            _ = Encoder.FindBestAsync();
            await RepairInterruptedAsync();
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
        else if (!TrySaveName())
        {
            // Closing does not move the focus, so a name that was typed but not saved is still waiting here.
            App.ShowError("Dosya adı değiştirilemedi.", "Video eski adıyla duruyor: " + Path.GetFileName(_result));
        }
    }

    private void RefreshDevices()
    {
        var displays = Display.All();
        string? display = (DisplayList.SelectedItem as Display)?.DeviceName;
        DisplayList.ItemsSource = displays;
        DisplayList.SelectedItem = displays.FirstOrDefault(d => d.DeviceName == display)
                                   ?? displays.FirstOrDefault(d => d.IsMain) ?? displays.FirstOrDefault();
        DisplayPanel.Visibility = displays.Count > 1 ? Visibility.Visible : Visibility.Collapsed;

        var microphones = Microphone.All();
        string? microphone = (MicrophoneList.SelectedItem as Microphone)?.Id;
        MicrophoneList.ItemsSource = microphones;
        MicrophoneList.SelectedItem =
            microphones.FirstOrDefault(m => m.Id == microphone) ?? microphones.FirstOrDefault();
        bool any = microphones.Count > 0;
        MicrophoneSwitch.IsEnabled = any;
        MicrophoneList.Visibility = any ? Visibility.Visible : Visibility.Collapsed;
        NoMicrophone.Visibility = any ? Visibility.Collapsed : Visibility.Visible;
    }

    private async void StartRecording(object sender, RoutedEventArgs e)
    {
        RefreshDevices();
        if (DisplayList.SelectedItem is not Display display)
        {
            App.ShowError("Kayıt başlatılamadı.", "Kaydedilecek ekran bulunamadı.");
            return;
        }

        Directory.CreateDirectory(Folder);
        if (new DriveInfo(Path.GetPathRoot(Folder)).AvailableFreeSpace < LowDiskSpace
            && MessageBox.Show(this, "Bilgisayarda az yer kalmış. Uzun bir ders sığmayabilir. Yine de başlansın mı?", Title,
                MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes)
            return;

        var microphone = MicrophoneSwitch.IsChecked == true ? MicrophoneList.SelectedItem as Microphone : null;
        SetBusy("Kayıt başlıyor…");
        // Out of the way before the first picture is taken.
        WindowState = WindowState.Minimized;
        var folder = RecordingFolder.Create(Folder);
        var recorder = new LessonRecorder(folder, display, microphone?.Id, SystemSoundSwitch.IsChecked == true);
        Native.KeepAwake(true);
        try
        {
            await recorder.StartAsync();
        }
        catch (Exception ex)
        {
            recorder.Dispose();
            folder.Delete();
            Native.KeepAwake(false);
            SetIdle();
            WindowState = WindowState.Normal;
            App.ShowError("Kayıt başlatılamadı.", ex.Message);
            return;
        }

        Hide();
        var bar = new RecordingBar(recorder, microphone != null, LaserSwitch.IsChecked == true);
        bar.StopRequested += async () =>
        {
            await recorder.PauseAsync();
            recorder.Dispose();
            Native.KeepAwake(false);
            bar.Finish();
            Show();
            WindowState = WindowState.Normal;
            Activate();
            await FinishAsync(folder);
        };
        bar.Show();
    }

    private async Task FinishAsync(RecordingFolder folder)
    {
        SetBusy("Video hazırlanıyor…");
        try
        {
            ShowResult(await folder.FinishAsync(), "Video hazır");
        }
        catch (Exception ex)
        {
            // The parts stay where they are and are tried again on the next start.
            App.ShowError("Video tamamlanamadı, ama kayıt silinmedi. Programı yeniden açınca tekrar denenecek.", ex.Message);
        }
        finally
        {
            SetIdle();
        }
    }

    private async Task RepairInterruptedAsync()
    {
        foreach (var folder in RecordingFolder.Interrupted(Folder).ToList())
            await FinishAsync(folder);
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
            var info = await FFmpeg.InspectAsync(input)
                       ?? throw new InvalidDataException("Bu dosya okunabilir bir video değil.");
            bool toH265 = !info.IsH265;
            string question = toH265
                ? "Bu video H.264 biçiminde.\n\nDaha az yer kaplayan H.265 kopyası hazırlansın mı?"
                : "Bu video H.265 biçiminde.\n\nHer cihazda açılan H.264 kopyası hazırlansın mı?";
            if (MessageBox.Show(this, question + " Asıl video silinmez.", Title,
                    MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
                return;

            string output = RecordingFolder.FreeName(Path.Combine(Path.GetDirectoryName(input)!,
                Path.GetFileNameWithoutExtension(input) + (toH265 ? " H265" : " H264")));
            _conversion = new CancellationTokenSource();
            SetBusy("Video dönüştürülüyor…", canCancel: true);
            Native.KeepAwake(true);
            await FFmpeg.ConvertAsync(input, toH265, output, info.Duration,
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
        ShowFile(path, message);
        ResultPanel.Visibility = Visibility.Visible;
        // Ready to type a name over the suggested one.
        NameBox.Focus();
        NameBox.SelectAll();
    }

    private void ShowFile(string path, string message)
    {
        _result = path;
        ResultText.Text = $"{message}: {Path.GetFileName(path)} ({new FileInfo(path).Length / 1048576.0:0.#} MB)";
        NameBox.Text = Path.GetFileNameWithoutExtension(path);
        NameProblem.Visibility = Visibility.Collapsed;
    }

    // Also runs when the box loses the focus, so a typed name counts even without pressing "Kaydet".
    private void SaveName(object sender, RoutedEventArgs e) => TrySaveName();

    private void SaveNameOnEnter(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter)
            return;
        // Otherwise Enter would press the default button and start a new recording.
        e.Handled = true;
        TrySaveName();
    }

    private bool TrySaveName()
    {
        if (_result == null || NameBox.Text == Path.GetFileNameWithoutExtension(_result))
            return true;
        try
        {
            ShowFile(RecordingFolder.Rename(_result, NameBox.Text), "Ad kaydedildi");
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            NameProblem.Visibility = Visibility.Visible;
            return false;
        }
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
}
