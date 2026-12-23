using System;
using System.Runtime.InteropServices;

namespace DersKaydi;

internal static class Native
{
    public const int WM_HOTKEY = 0x0312;
    public const uint VK_F9 = 0x78;
    public const uint MOD_NOREPEAT = 0x4000;

    private const int GWL_EXSTYLE = -20;
    private const int WS_EX_TRANSPARENT = 0x20;
    private const int WS_EX_TOOLWINDOW = 0x80;
    private const int WS_EX_NOACTIVATE = 0x08000000;

    private const uint WDA_EXCLUDEFROMCAPTURE = 0x11;

    private const uint ES_CONTINUOUS = 0x80000000;
    private const uint ES_SYSTEM_REQUIRED = 0x1;
    private const uint ES_DISPLAY_REQUIRED = 0x2;

    private const uint SWP_NOSIZE = 0x1;
    private const uint SWP_NOACTIVATE = 0x10;
    private static readonly IntPtr HWND_TOPMOST = new(-1);

    [StructLayout(LayoutKind.Sequential)]
    public struct Point
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect
    {
        public int Left, Top, Right, Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MftRegisterTypeInfo
    {
        public Guid MajorType;
        public Guid Subtype;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool SetDllDirectory(string path);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool RegisterHotKey(IntPtr window, int id, uint modifiers, uint key);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool UnregisterHotKey(IntPtr window, int id);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetCursorPos(out Point point);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowRect(IntPtr window, out Rect rect);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);

    [DllImport("user32.dll")]
    private static extern int GetWindowLong(IntPtr window, int index);

    [DllImport("user32.dll")]
    private static extern int SetWindowLong(IntPtr window, int index, int value);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowDisplayAffinity(IntPtr window, uint affinity);

    [DllImport("kernel32.dll")]
    private static extern uint SetThreadExecutionState(uint state);

    [DllImport("mfplat.dll")]
    private static extern int MFTEnumEx(Guid category, uint flags, IntPtr inputType,
        ref MftRegisterTypeInfo outputType, out IntPtr activates, out uint count);

    public static void MakeClickThrough(IntPtr window) =>
        SetWindowLong(window, GWL_EXSTYLE,
            GetWindowLong(window, GWL_EXSTYLE) | WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE);

    /// <summary>Keeps a window visible to the user but out of the recording. Needs Windows 10 2004 or later.</summary>
    public static bool HideFromCapture(IntPtr window) => SetWindowDisplayAffinity(window, WDA_EXCLUDEFROMCAPTURE);

    /// <summary>Centres a window on the mouse pointer, above everything, including a full-screen slide show.</summary>
    public static void CentreOnPointer(IntPtr window)
    {
        if (GetCursorPos(out Point p) && GetWindowRect(window, out Rect r))
            SetWindowPos(window, HWND_TOPMOST, p.X - (r.Right - r.Left) / 2, p.Y - (r.Bottom - r.Top) / 2,
                0, 0, SWP_NOSIZE | SWP_NOACTIVATE);
    }

    public static void KeepAwake(bool on) =>
        SetThreadExecutionState(on ? ES_CONTINUOUS | ES_SYSTEM_REQUIRED | ES_DISPLAY_REQUIRED : ES_CONTINUOUS);

    /// <summary>
    /// True when the graphics card can encode H.265. A software encoder does not count: it cannot keep up with
    /// 1080p at 60 frames per second on an ordinary laptop.
    /// </summary>
    public static bool HasHardwareH265Encoder()
    {
        const uint hardware = 0x4, sortAndFilter = 0x40;
        var videoEncoders = new Guid("f79eac7d-e545-4387-bdee-d647d7bde42a");
        var h265 = new MftRegisterTypeInfo
        {
            MajorType = new Guid("73646976-0000-0010-8000-00AA00389B71"),
            Subtype = new Guid("43564548-0000-0010-8000-00AA00389B71"),
        };
        if (MFTEnumEx(videoEncoders, hardware | sortAndFilter, IntPtr.Zero, ref h265, out IntPtr list, out uint count) < 0)
            return false;

        for (int i = 0; i < count; i++)
            Marshal.Release(Marshal.ReadIntPtr(list, i * IntPtr.Size));
        Marshal.FreeCoTaskMem(list);
        return count > 0;
    }
}
