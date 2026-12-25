using System;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using static DersKaydi.Texts;

namespace DersKaydi;

/// <summary>A glowing red dot that follows the mouse. Clicks pass through it, and it shows up in the recording.</summary>
internal sealed class LaserPointer : Window
{
    private IntPtr _handle;

    public LaserPointer()
    {
        Title = T("Laser pointer", "Lazer işaretçi");
        Width = Height = 44;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        ShowActivated = false;
        Focusable = false;
        Topmost = true;
        Content = new Ellipse
        {
            Fill = new RadialGradientBrush
            {
                GradientStops =
                {
                    new GradientStop(Color.FromRgb(255, 235, 235), 0),
                    new GradientStop(Color.FromRgb(255, 30, 30), 0.18),
                    new GradientStop(Color.FromRgb(255, 0, 0), 0.38),
                    new GradientStop(Color.FromArgb(110, 255, 0, 0), 0.5),
                    new GradientStop(Color.FromArgb(0, 255, 0, 0), 1),
                },
            },
        };
        IsVisibleChanged += (_, _) =>
        {
            CompositionTarget.Rendering -= Follow;
            if (IsVisible)
                CompositionTarget.Rendering += Follow;
        };
        Closed += (_, _) => CompositionTarget.Rendering -= Follow;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        _handle = new WindowInteropHelper(this).Handle;
        Native.MakeClickThrough(_handle);
        Native.CentreOnPointer(_handle);
    }

    private void Follow(object? sender, EventArgs e) => Native.CentreOnPointer(_handle);
}
