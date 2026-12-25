using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using static Lectsave.Texts;

namespace Lectsave;

/// <summary>A message or a question. The buttons of a Windows message box follow Windows, not our language.</summary>
internal static class Message
{
    public static void Show(string text) => Open(text, T("OK", "Tamam"), null, true);

    /// <summary>Enter answers yes only when that does no harm.</summary>
    public static bool Ask(string question, bool enterIsYes = false) =>
        Open(question, T("Yes", "Evet"), T("No", "Hayır"), enterIsYes);

    private static bool Open(string text, string yes, string? no, bool enterIsYes)
    {
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var window = new Window
        {
            Title = AppName,
            Width = 440,
            SizeToContent = SizeToContent.Height,
            ResizeMode = ResizeMode.NoResize,
            ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.CenterScreen,
            Background = Brushes.White,
            FontFamily = new FontFamily("Segoe UI"),
            FontSize = 16,
            Content = new StackPanel
            {
                Margin = new Thickness(24),
                Children = { new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 20) }, buttons },
            },
        };
        if (Application.Current.MainWindow is { IsVisible: true } main && main != window)
        {
            window.Owner = main;
            window.WindowStartupLocation = WindowStartupLocation.CenterOwner;
        }

        // Escape and the cross answer no.
        var yesButton = new Button { Content = yes, MinWidth = 90, IsDefault = enterIsYes, IsCancel = no == null };
        yesButton.Click += (_, _) => window.DialogResult = true;
        buttons.Children.Add(yesButton);
        var focused = yesButton;
        if (no != null)
        {
            var noButton = new Button { Content = no, MinWidth = 90, Margin = new Thickness(10, 0, 0, 0), IsDefault = !enterIsYes, IsCancel = true };
            buttons.Children.Add(noButton);
            if (!enterIsYes)
                focused = noButton;
        }
        window.Loaded += (_, _) => focused.Focus();
        return window.ShowDialog() == true;
    }
}
