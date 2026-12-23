using System;
using System.ComponentModel;
using System.Diagnostics;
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

    // JOBOBJECT_EXTENDED_LIMIT_INFORMATION. Only the flags are used.
    [StructLayout(LayoutKind.Sequential)]
    private struct JobLimits
    {
        public long PerProcessUserTimeLimit, PerJobUserTimeLimit;
        public uint LimitFlags;
        public UIntPtr MinimumWorkingSetSize, MaximumWorkingSetSize;
        public uint ActiveProcessLimit;
        public UIntPtr Affinity;
        public uint PriorityClass, SchedulingClass;
        public ulong ReadOperations, WriteOperations, OtherOperations, ReadBytes, WriteBytes, OtherBytes;
        public UIntPtr ProcessMemoryLimit, JobMemoryLimit, PeakProcessMemoryUsed, PeakJobMemoryUsed;
    }

    private static readonly IntPtr HelperJob = CreateHelperJob();

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateJobObject(IntPtr security, string? name);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetInformationJobObject(IntPtr job, int kind, ref JobLimits limits, uint size);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AssignProcessToJobObject(IntPtr job, IntPtr process);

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

    /// <summary>Makes Windows end a helper program together with this one, even if this one crashes.</summary>
    public static void EndWithThisProgram(Process process) => AssignProcessToJobObject(HelperJob, process.Handle);

    private static IntPtr CreateHelperJob()
    {
        const int extendedLimitInformation = 9;
        IntPtr job = CreateJobObject(IntPtr.Zero, null);
        var limits = new JobLimits { LimitFlags = 0x2000 }; // JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE
        if (job == IntPtr.Zero
            || !SetInformationJobObject(job, extendedLimitInformation, ref limits, (uint)Marshal.SizeOf<JobLimits>()))
            throw new Win32Exception();
        return job;
    }
}
