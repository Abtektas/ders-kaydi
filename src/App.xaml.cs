using System;
using System.Threading;
using System.Windows;
using static DersKaydi.Texts;

namespace DersKaydi;

public partial class App : Application
{
    private Mutex? _singleInstance;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _singleInstance = new Mutex(true, @"Local\DersKaydi", out bool isFirst);
        if (!isFirst)
        {
            MessageBox.Show(T($"{AppName} is already open.", $"{AppName} zaten açık."), AppName, MessageBoxButton.OK, MessageBoxImage.Information);
            Shutdown();
            return;
        }

        DispatcherUnhandledException += (_, args) =>
        {
            args.Handled = true;
            ShowError(T("Something unexpected went wrong.", "Beklenmeyen bir sorun oldu."), args.Exception.Message);
        };

        try
        {
            Payload.Install();
        }
        catch (Exception ex)
        {
            ShowError(T("The program could not start.", "Program açılamadı."), ex.Message);
            Shutdown();
            return;
        }

        MainWindow = new MainWindow();
        MainWindow.Show();
    }

    public static void ShowError(string what, string detail) =>
        MessageBox.Show($"{what}\n\n{T("Details", "Ayrıntı")}: {detail}", AppName, MessageBoxButton.OK, MessageBoxImage.Warning);
}
