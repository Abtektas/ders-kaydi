using System;
using System.Threading;
using System.Windows;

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
            MessageBox.Show("Ders Kaydı zaten açık.", "Ders Kaydı", MessageBoxButton.OK, MessageBoxImage.Information);
            Shutdown();
            return;
        }

        DispatcherUnhandledException += (_, args) =>
        {
            args.Handled = true;
            ShowError("Beklenmeyen bir sorun oldu.", args.Exception.Message);
        };

        try
        {
            Payload.Install();
        }
        catch (Exception ex)
        {
            ShowError("Program açılamadı.", ex.Message);
            Shutdown();
            return;
        }

        MainWindow = new MainWindow();
        MainWindow.Show();
    }

    public static void ShowError(string what, string detail) =>
        MessageBox.Show($"{what}\n\nAyrıntı: {detail}", "Ders Kaydı", MessageBoxButton.OK, MessageBoxImage.Warning);
}
