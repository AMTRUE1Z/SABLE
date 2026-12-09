using System.Runtime.InteropServices;

namespace SableSetup.Interop;

sealed record AudioEndpoint(string Id, string Name, string Kind, bool IsDefault);

sealed record DisplayInfo(string DeviceName, int Width, int Height, int X, int Y, bool Primary);

static class DeviceProbe
{
    public static IReadOnlyList<AudioEndpoint> AudioEndpoints()
    {
        var list = new List<AudioEndpoint>();
        try
        {
            var enumerator = (IMMDeviceEnumerator)new MMDeviceEnumerator();
            try
            {
                Collect(enumerator, 0, "render", list);
                Collect(enumerator, 1, "capture", list);
            }
            finally
            {
                Marshal.ReleaseComObject(enumerator);
            }
        }
        catch
        {
            // Audio enumeration is optional. The scan records the miss.
        }

        return list;
    }

    static void Collect(IMMDeviceEnumerator enumerator, int flow, string kind, List<AudioEndpoint> list)
    {
        if (enumerator.EnumAudioEndpoints(flow, 1, out var collection) != 0 || collection == null)
            return;

        string? defaultId = null;
        if (enumerator.GetDefaultAudioEndpoint(flow, 0, out var defaultDevice) == 0 && defaultDevice != null)
        {
            try
            {
                if (defaultDevice.GetId(out var id) == 0)
                    defaultId = id;
            }
            finally
            {
                Marshal.ReleaseComObject(defaultDevice);
            }
        }

        try
        {
            collection.GetCount(out var count);
            for (int i = 0; i < count; i++)
            {
                if (collection.Item(i, out var device) != 0 || device == null)
                    continue;
                try
                {
                    device.GetId(out var id);
                    var name = FriendlyName(device) ?? id ?? kind;
                    bool isDefault = defaultId != null && string.Equals(defaultId, id, StringComparison.OrdinalIgnoreCase);
                    if (!string.IsNullOrWhiteSpace(id))
                        list.Add(new AudioEndpoint(id, name, kind, isDefault));
                }
                finally
                {
                    Marshal.ReleaseComObject(device);
                }
            }
        }
        finally
        {
            Marshal.ReleaseComObject(collection);
        }
    }

    static string? FriendlyName(IMMDevice device)
    {
        if (device.OpenPropertyStore(0, out var store) != 0 || store == null)
            return null;
        try
        {
            var key = new PropertyKey
            {
                Fmtid = new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"),
                Pid = 14
            };
            if (store.GetValue(ref key, out var value) != 0)
                return null;
            try
            {
                return value.Vt == 31 && value.Pointer != IntPtr.Zero
                    ? Marshal.PtrToStringUni(value.Pointer)
                    : null;
            }
            finally
            {
                PropVariantClear(ref value);
            }
        }
        finally
        {
            Marshal.ReleaseComObject(store);
        }
    }

    public static IReadOnlyList<DisplayInfo> Displays()
    {
        var list = new List<DisplayInfo>();
        EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (IntPtr monitor, IntPtr hdc, ref Rect _, IntPtr data) =>
        {
            var info = new MonitorInfoEx { Size = Marshal.SizeOf<MonitorInfoEx>() };
            if (GetMonitorInfo(monitor, ref info))
            {
                var rect = info.Monitor;
                list.Add(new DisplayInfo(
                    info.Device ?? "",
                    Math.Max(0, rect.Right - rect.Left),
                    Math.Max(0, rect.Bottom - rect.Top),
                    rect.Left,
                    rect.Top,
                    (info.Flags & 1) != 0));
            }

            return true;
        }, IntPtr.Zero);
        return list;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct PropertyKey
    {
        public Guid Fmtid;
        public uint Pid;
    }

    [StructLayout(LayoutKind.Explicit)]
    struct PropVariant
    {
        [FieldOffset(0)] public ushort Vt;
        [FieldOffset(8)] public IntPtr Pointer;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct Rect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    struct MonitorInfoEx
    {
        public int Size;
        public Rect Monitor;
        public Rect Work;
        public uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string Device;
    }

    delegate bool MonitorEnumProc(IntPtr monitor, IntPtr hdc, ref Rect rect, IntPtr data);

    [DllImport("user32.dll")]
    static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr clip, MonitorEnumProc proc, IntPtr data);

    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfoEx info);

    [DllImport("ole32.dll")]
    static extern int PropVariantClear(ref PropVariant value);

    [ComImport]
    [Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    class MMDeviceEnumerator
    {
    }

    [ComImport]
    [Guid("A95664D2-9614-4F35-A746-DE8DB63617E6")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(int dataFlow, int stateMask, out IMMDeviceCollection devices);
        [PreserveSig] int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice device);
    }

    [ComImport]
    [Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceCollection
    {
        [PreserveSig] int GetCount(out int count);
        [PreserveSig] int Item(int index, out IMMDevice device);
    }

    [ComImport]
    [Guid("D666063F-1587-4E43-81F1-B948E807363F")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDevice
    {
        [PreserveSig] int Activate(ref Guid iid, int clsCtx, IntPtr activationParams, out IntPtr iface);
        [PreserveSig] int OpenPropertyStore(int access, out IPropertyStore store);
        [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
        [PreserveSig] int GetState(out int state);
    }

    [ComImport]
    [Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPropertyStore
    {
        [PreserveSig] int GetCount(out int count);
        [PreserveSig] int GetAt(int index, out PropertyKey key);
        [PreserveSig] int GetValue(ref PropertyKey key, out PropVariant value);
    }
}
