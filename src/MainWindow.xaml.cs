using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using Microsoft.Win32;
using static Lectsave.Texts;

namespace Lectsave;

public partial class MainWindow : Window
{
    private const long LowDiskSpace = 5L * 1024 * 1024 * 1024;

    private CancellationTokenSource? _conversion;
    private CancellationTokenSource? _download;
    private Updater? _update;
    private readonly bool _justUpdated;
    private bool _busy;
    private bool _closeWhenIdle;
    private readonly DispatcherTimer _confirmation = new() { Interval = TimeSpan.FromSeconds(3) };
    private string? _result;
    private Func<string> _resultMessage = () => "";

    public MainWindow(bool justUpdated)
    {
        InitializeComponent();
        _justUpdated = justUpdated;
        ShowUpdateText();
        _confirmation.Tick += (_, _) => ShowNamePart(SavedName);
        Loaded += async (_, _) =>
        {
            RefreshDevices();
            _ = Encoder.FindBestAsync();
            _ = LookForUpdateAsync();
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
            bool stop = Message.Ask(T("A video is still being converted. Stop and close the program?", "Dönüştürme sürüyor. Yarıda bırakıp çıkmak istiyor musunuz?"));
            // Stay open until the partial file is cleaned up. SetIdle closes the window then.
            _closeWhenIdle = stop;
            e.Cancel = _conversion != null;
            if (_closeWhenIdle)
                _conversion?.Cancel();
        }
        else if (_download != null)
        {
            // Nothing is lost: the old version stays, and SetIdle closes the window.
            e.Cancel = _closeWhenIdle = true;
            _download.Cancel();
        }
        else if (_busy)
        {
            e.Cancel = true;
        }
        else if (!TrySaveName())
        {
            // Closing does not move the focus, so a name that was typed but not saved is still waiting here.
            App.ShowError(T("The file name could not be changed.", "Dosya adı değiştirilemedi."), T("The video keeps its old name: ", "Video eski adıyla duruyor: ") + Path.GetFileName(_result));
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
            App.ShowError(T("Recording could not start.", "Kayıt başlatılamadı."), T("The screen to record was not found.", "Kaydedilecek ekran bulunamadı."));
            return;
        }

        string videos = RecordingFolder.Videos;
        Directory.CreateDirectory(videos);
        if (new DriveInfo(Path.GetPathRoot(videos)).AvailableFreeSpace < LowDiskSpace
            && !Message.Ask(T("The disk is almost full. A long lesson may not fit. Start anyway?", "Bilgisayarda az yer kalmış. Uzun bir ders sığmayabilir. Yine de başlansın mı?")))
            return;

        var microphone = MicrophoneSwitch.IsChecked == true ? MicrophoneList.SelectedItem as Microphone : null;
        SetBusy(T("Starting…", "Kayıt başlıyor…"));
        // Out of the way before the first picture is taken.
        WindowState = WindowState.Minimized;
        var folder = RecordingFolder.Create(videos);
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
            App.ShowError(T("Recording could not start.", "Kayıt başlatılamadı."), ex.Message);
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
        SetBusy(T("Preparing the video…", "Video hazırlanıyor…"));
        try
        {
            ShowResult(await folder.FinishAsync(), () => T("The video is ready", "Video hazır"));
        }
        catch (Exception ex)
        {
            // The parts stay where they are and are tried again on the next start.
            App.ShowError(T("The video could not be completed, but the recording was not deleted. The program tries again the next time it starts.", "Video tamamlanamadı, ama kayıt silinmedi. Programı yeniden açınca tekrar denenecek."), ex.Message);
        }
        finally
        {
            SetIdle();
        }
    }

    private async Task RepairInterruptedAsync()
    {
        foreach (var folder in RecordingFolder.Interrupted().ToList())
            await FinishAsync(folder);
    }

    private async void Convert(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = T("Choose a video to convert", "Dönüştürülecek videoyu seçin"),
            Filter = "MP4|*.mp4",
            InitialDirectory = Directory.Exists(RecordingFolder.Videos) ? RecordingFolder.Videos : "",
            FileName = _result != null && File.Exists(_result) ? Path.GetFileName(_result) : "",
        };
        if (dialog.ShowDialog(this) != true)
            return;

        string input = dialog.FileName;
        SetBusy(T("Checking the video…", "Video inceleniyor…"));
        try
        {
            var info = await FFmpeg.InspectAsync(input)
                       ?? throw new InvalidDataException(T("This file is not a readable video.", "Bu dosya okunabilir bir video değil."));
            bool toH265 = !info.IsH265;
            string question = toH265
                ? T("This video is in H.264.\n\nMake a smaller H.265 copy?", "Bu video H.264 biçiminde.\n\nDaha az yer kaplayan H.265 kopyası hazırlansın mı?")
                : T("This video is in H.265.\n\nMake an H.264 copy that plays on every device?", "Bu video H.265 biçiminde.\n\nHer cihazda açılan H.264 kopyası hazırlansın mı?");
            if (!Message.Ask(question + T(" The original stays.", " Asıl video silinmez."), enterIsYes: true))
                return;

            string output = RecordingFolder.FreeName(Path.Combine(Path.GetDirectoryName(input)!,
                Path.GetFileNameWithoutExtension(input) + (toH265 ? " H265" : " H264")));
            _conversion = new CancellationTokenSource();
            SetBusy(T("Converting the video…", "Video dönüştürülüyor…"), canCancel: true);
            Native.KeepAwake(true);
            await FFmpeg.ConvertAsync(input, toH265, output, info.Duration,
                new Progress<double>(value =>
                {
                    BusyProgress.IsIndeterminate = false;
                    BusyProgress.Value = value;
                    BusyText.Text = T($"Converting the video… {value * 100:0}%", $"Video dönüştürülüyor… %{value * 100:0}");
                }), _conversion.Token);
            ShowResult(output, () => T("Converted", "Dönüştürüldü"));
        }
        catch (OperationCanceledException)
        {
            // The user chose this. The partial file is already gone.
        }
        catch (Exception ex)
        {
            App.ShowError(T("The video could not be converted.", "Video dönüştürülemedi."), ex.Message);
        }
        finally
        {
            Native.KeepAwake(false);
            _conversion?.Dispose();
            _conversion = null;
            SetIdle();
        }
    }

    private void CancelWork(object sender, RoutedEventArgs e)
    {
        _conversion?.Cancel();
        _download?.Cancel();
    }

    private async Task LookForUpdateAsync()
    {
        try
        {
            await Updater.RemoveOldVersionAsync();
            _update = await Updater.FindAsync();
        }
        catch (Exception ex)
        {
            // Perhaps there is no internet. That is no reason to disturb a lesson.
            Trace.WriteLine(ex);
        }
        ShowUpdateText();
    }

    private void ShowUpdateText()
    {
        UpdateText.Text = _update != null
            ? T($"Version {_update.Version} is available.", $"Yeni sürüm var: {_update.Version}")
            : T($"{AppName} is updated to version {Updater.CurrentVersion}.", $"{AppName} güncellendi. Sürüm: {Updater.CurrentVersion}");
        UpdatePanel.Visibility = _update != null || _justUpdated ? Visibility.Visible : Visibility.Collapsed;
        UpdateButton.Visibility = _update != null ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>Nothing can be recorded meanwhile, and the button is out of reach during a recording.</summary>
    private async void Update(object sender, RoutedEventArgs e)
    {
        if (_update == null || !TrySaveName())
            return;
        _download = new CancellationTokenSource();
        SetBusy(T("Downloading the new version…", "Yeni sürüm indiriliyor…"), canCancel: true);
        try
        {
            await _update.InstallAsync(new Progress<double>(value =>
            {
                BusyProgress.IsIndeterminate = false;
                BusyProgress.Value = value;
            }), _download.Token);
            // The new version is waiting for this one to end.
            Application.Current.Shutdown();
            return;
        }
        catch (OperationCanceledException)
        {
            // The user chose this. This version stays.
        }
        catch (Exception ex)
        {
            App.ShowError(T("The update did not work. You can go on with this version.", "Güncelleme yapılamadı. Bu sürümü kullanmaya devam edebilirsiniz."), ex.Message);
        }
        _download.Dispose();
        _download = null;
        SetIdle();
        if (_result != null)
            ResultPanel.Visibility = Visibility.Visible;
    }

    private void PlayResult(object sender, RoutedEventArgs e)
    {
        if (_result != null)
            OpenWithWindows(_result);
    }

    private void OpenFolder(object sender, RoutedEventArgs e)
    {
        string videos = RecordingFolder.Videos;
        Directory.CreateDirectory(videos);
        OpenWithWindows(videos);
    }

    private static void OpenWithWindows(string path)
    {
        try
        {
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            App.ShowError(T("It could not be opened.", "Açılamadı."), ex.Message);
        }
    }

    private void ShowResult(string path, Func<string> message)
    {
        _result = path;
        _resultMessage = message;
        ShowResultText();
        ResultPanel.Visibility = Visibility.Visible;
        EditName();
    }

    private void ShowResultText()
    {
        if (_result != null && File.Exists(_result))
            ResultText.Text = $"{_resultMessage()} ({new FileInfo(_result).Length / 1048576.0:0.#} MB)";
        NameConfirmationText.Text = "✓ " + T("Saved: ", "Kaydedildi: ") + SavedNameText.Text;
    }

    private void ChangeLanguage(object sender, RoutedEventArgs e)
    {
        Texts.Current.IsTurkish = !Texts.Current.IsTurkish;
        // The texts that do not come straight from the window.
        RefreshDevices();
        ShowResultText();
        ShowUpdateText();
    }

    private void EditName(object sender, RoutedEventArgs e) => EditName();

    /// <summary>Ready to type a name over the current one.</summary>
    private void EditName()
    {
        NameBox.Text = Path.GetFileNameWithoutExtension(_result);
        NameProblem.Visibility = Visibility.Collapsed;
        ShowNamePart(NameEditor);
        NameBox.Focus();
        NameBox.SelectAll();
    }

    private void ShowNamePart(UIElement part)
    {
        _confirmation.Stop();
        foreach (UIElement each in new UIElement[] { NameEditor, NameConfirmation, SavedName })
            each.Visibility = each == part ? Visibility.Visible : Visibility.Hidden;
    }

    private void SaveName(object sender, RoutedEventArgs e) => SaveName();

    private void SaveNameOnEnter(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter)
            return;
        // Otherwise Enter would press the default button and start a new recording.
        e.Handled = true;
        SaveName();
    }

    private void SaveName()
    {
        // The box disappears now. A second Enter must not reach the button that starts a recording.
        if (TrySaveName(confirmAlways: true))
            PlayButton.Focus();
    }

    // A typed name counts even without pressing "Save".
    private void LeaveName(object sender, RoutedEventArgs e) => TrySaveName();

    /// <summary>Renames the video and says so for a moment. After a failure the box stays, with the reason below it.</summary>
    private bool TrySaveName(bool confirmAlways = false)
    {
        if (_result == null || NameEditor.Visibility != Visibility.Visible)
            return true;
        if (NameBox.Text == Path.GetFileNameWithoutExtension(_result) && !confirmAlways)
            return true;
        try
        {
            _result = RecordingFolder.Rename(_result, NameBox.Text);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            NameProblem.Visibility = Visibility.Visible;
            return false;
        }
        SavedNameText.Text = Path.GetFileName(_result);
        ShowResultText();
        NameProblem.Visibility = Visibility.Collapsed;
        ShowNamePart(NameConfirmation);
        _confirmation.Start();
        return true;
    }

    private void SetBusy(string message, bool canCancel = false)
    {
        _busy = true;
        Choices.IsEnabled = StartButton.IsEnabled = ConvertButton.IsEnabled = LanguageButton.IsEnabled = UpdateButton.IsEnabled = false;
        ResultPanel.Visibility = Visibility.Collapsed;
        BusyPanel.Visibility = Visibility.Visible;
        BusyText.Text = message;
        BusyProgress.IsIndeterminate = true;
        CancelButton.Visibility = canCancel ? Visibility.Visible : Visibility.Collapsed;
    }

    private void SetIdle()
    {
        _busy = false;
        Choices.IsEnabled = StartButton.IsEnabled = ConvertButton.IsEnabled = LanguageButton.IsEnabled = UpdateButton.IsEnabled = true;
        BusyPanel.Visibility = Visibility.Collapsed;
        if (_closeWhenIdle)
            Close();
    }
}
