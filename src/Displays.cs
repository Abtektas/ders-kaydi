using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using static DersKaydi.Texts;

namespace DersKaydi;

/// <summary>A connected screen, with the graphics card and output numbers FFmpeg needs to capture it.</summary>
internal sealed class Display
{
    public int Adapter;
    public int Output;
    public string DeviceName = "";
    public int Left, Top, Width, Height;
    public bool IsMain => Left == 0 && Top == 0; // It holds the origin of the desktop.
    public string Name { get; set; } = "";

    public static List<Display> All()
    {
        var displays = new List<Display>();
        var factoryId = typeof(IDXGIFactory1).GUID;
        Marshal.ThrowExceptionForHR(CreateDXGIFactory1(ref factoryId, out IDXGIFactory1 factory));
        for (int a = 0; factory.EnumAdapters1((uint)a, out IDXGIAdapter adapter) >= 0; a++)
        {
            for (int o = 0; adapter.EnumOutputs((uint)o, out IDXGIOutput output) >= 0; o++)
            {
                if (output.GetDesc(out OutputDescription d) >= 0 && d.AttachedToDesktop != 0)
                {
                    var display = new Display
                    {
                        Adapter = a,
                        Output = o,
                        DeviceName = d.DeviceName,
                        Left = d.Left,
                        Top = d.Top,
                        Width = d.Right - d.Left,
                        Height = d.Bottom - d.Top,
                    };
                    display.Name = T($"Screen {displays.Count + 1}", $"{displays.Count + 1}. ekran") +
                                   $", {display.Width}x{display.Height}" + (display.IsMain ? T(" (main screen)", " (ana ekran)") : "");
                    displays.Add(display);
                }
                Marshal.ReleaseComObject(output);
            }
            Marshal.ReleaseComObject(adapter);
        }
        Marshal.ReleaseComObject(factory);
        return displays;
    }

    [DllImport("dxgi.dll")]
    private static extern int CreateDXGIFactory1(ref Guid id, out IDXGIFactory1 factory);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct OutputDescription
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string DeviceName;
        public int Left, Top, Right, Bottom;
        public int AttachedToDesktop;
        public int Rotation;
        public IntPtr Monitor;
    }

    // Methods named with an underscore are not used. They only keep the others at the right place in the COM table.

    [ComImport, Guid("770aae78-f26f-4dba-a829-253c83d1b387"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDXGIFactory1
    {
        void _SetPrivateData();
        void _SetPrivateDataInterface();
        void _GetPrivateData();
        void _GetParent();
        void _EnumAdapters();
        void _MakeWindowAssociation();
        void _GetWindowAssociation();
        void _CreateSwapChain();
        void _CreateSoftwareAdapter();
        [PreserveSig] int EnumAdapters1(uint index, out IDXGIAdapter adapter);
    }

    [ComImport, Guid("2411e7e1-12ac-4ccf-bd14-9798e8534dc0"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDXGIAdapter
    {
        void _SetPrivateData();
        void _SetPrivateDataInterface();
        void _GetPrivateData();
        void _GetParent();
        [PreserveSig] int EnumOutputs(uint index, out IDXGIOutput output);
    }

    [ComImport, Guid("ae02eedb-c735-4690-8d52-5a8dc20213aa"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDXGIOutput
    {
        void _SetPrivateData();
        void _SetPrivateDataInterface();
        void _GetPrivateData();
        void _GetParent();
        [PreserveSig] int GetDesc(out OutputDescription description);
    }
}
