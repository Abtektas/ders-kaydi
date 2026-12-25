using System;
using System.Linq;
using System.Threading;
using System.Windows;
using static Lectsave.Texts;

namespace Lectsave;

public partial class App : Application
{
    private Mutex? _singleInstance;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // The version before asks this, to see that this one runs.
        if (e.Args.Contains("--version"))
        {
            Console.Out.Write(Updater.CurrentVersion);
            Shutdown();
            return;
        }

        bool justUpdated = e.Args.Contains(Updater.JustUpdated);
        _singleInstance = new Mutex(true, @"Local\Lectsave", out bool isFirst);
        if (!isFirst && justUpdated)
            isFirst = WaitForOldVersion(_singleInstance);
        if (!isFirst)
        {
            Message.Show(T($"{AppName} is already open.", $"{AppName} zaten açık."));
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

        MainWindow = new MainWindow(justUpdated);
        MainWindow.Show();
    }

    private static bool WaitForOldVersion(Mutex instance)
    {
        try
        {
            return instance.WaitOne(TimeSpan.FromSeconds(20));
        }
        catch (AbandonedMutexException)
        {
            // The old version has ended, which is what we wait for.
            return true;
        }
    }

    public static void ShowError(string what, string detail) =>
        Message.Show($"{what}\n\n{T("Details", "Ayrıntı")}: {detail}");
}
