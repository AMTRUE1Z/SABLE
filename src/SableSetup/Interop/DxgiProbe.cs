using System.Globalization;
using System.Runtime.InteropServices;

namespace SableSetup.Interop;

sealed record GpuInfo(string Name, ulong DedicatedBytes, ulong FreeBytes, bool Discrete, bool FreeMeasured);

static class DxgiProbe
{
    static readonly Guid IidFactory1 = new("770aae78-f26f-4dba-a829-253c83d1b387");
    static readonly Guid IidAdapter3 = new("645967A4-1392-4310-A798-8053CE3E93FD");
    const uint DxgiErrorNotFound = 0x887A0002;
    const uint AdapterFlagSoftware = 2;

    public static GpuInfo? TryQuery()
    {
        var iid = IidFactory1;
        int hr = CreateDXGIFactory1(ref iid, out var factory);
        if (hr != 0 || factory == IntPtr.Zero)
            return null;

        GpuInfo? best = null;
        try
        {
            var enumerate = Vtable.Get<EnumAdapters1>(factory, 12);
            var release = Vtable.Get<Release>(factory, 2);
            for (uint index = 0; index < 16; index++)
            {
                hr = enumerate(factory, index, out var adapter);
                if (unchecked((uint)hr) == DxgiErrorNotFound || adapter == IntPtr.Zero)
                    break;
                if (hr != 0)
                    break;

                try
                {
                    var info = ReadAdapter(adapter);
                    if (info == null)
                        continue;
                    if (best == null || info.DedicatedBytes > best.DedicatedBytes)
                        best = info;
                }
                finally
                {
                    Vtable.Get<Release>(adapter, 2)(adapter);
                }
            }

            release(factory);
            factory = IntPtr.Zero;
        }
        finally
        {
            if (factory != IntPtr.Zero)
                Marshal.Release(factory);
        }

        return best;
    }

    static GpuInfo? ReadAdapter(IntPtr adapter)
    {
        int bytes = Marshal.SizeOf<DxgiAdapterDesc1>();
        var mem = Marshal.AllocHGlobal(bytes);
        try
        {
            var getDesc = Vtable.Get<GetDesc1>(adapter, 10);
            if (getDesc(adapter, mem) != 0)
                return null;

            var desc = Marshal.PtrToStructure<DxgiAdapterDesc1>(mem);
            var name = (desc.Description ?? "").Trim();
            if (name.Length == 0)
                return null;
            if ((desc.Flags & AdapterFlagSoftware) != 0)
                return null;
            if (name.Contains("Microsoft Basic", StringComparison.OrdinalIgnoreCase))
                return null;

            ulong dedicated = desc.DedicatedVideoMemory;
            bool discrete = dedicated >= 512L * 1024 * 1024;
            ulong free = 0;
            bool measured = false;
            if (TryVideoMemory(adapter, out var budget, out var usage) && budget > usage)
            {
                free = budget - usage;
                measured = true;
            }
            else if (dedicated > 0)
            {
                free = (ulong)(dedicated * 0.85);
            }

            return new GpuInfo(name, dedicated, free, discrete, measured);
        }
        finally
        {
            Marshal.FreeHGlobal(mem);
        }
    }

    static bool TryVideoMemory(IntPtr adapter, out ulong budget, out ulong usage)
    {
        budget = 0;
        usage = 0;
        var qi = Vtable.Get<QueryInterface>(adapter, 0);
        var iid = IidAdapter3;
        if (qi(adapter, ref iid, out var adapter3) != 0 || adapter3 == IntPtr.Zero)
            return false;

        var mem = Marshal.AllocHGlobal(Marshal.SizeOf<VideoMemoryInfo>());
        try
        {
            var query = Vtable.Get<QueryVideoMemoryInfo>(adapter3, 14);
            // DXGI_MEMORY_SEGMENT_GROUP_LOCAL = 0, node 0.
            if (query(adapter3, 0, 0, mem) != 0)
                return false;
            var info = Marshal.PtrToStructure<VideoMemoryInfo>(mem);
            budget = info.Budget;
            usage = info.CurrentUsage;
            return budget > 0;
        }
        finally
        {
            Marshal.FreeHGlobal(mem);
            Vtable.Get<Release>(adapter3, 2)(adapter3);
        }
    }

    public static GpuInfo? TryNvidiaSmi()
    {
        string[] candidates =
        [
            Path.Combine(Environment.SystemDirectory, "nvidia-smi.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "NVIDIA Corporation", "NVSMI", "nvidia-smi.exe")
        ];
        var exe = candidates.FirstOrDefault(File.Exists);
        if (exe == null)
            return null;

        try
        {
            var psi = new System.Diagnostics.ProcessStartInfo(exe, "--query-gpu=name,memory.total,memory.free --format=csv,noheader,nounits")
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            using var process = System.Diagnostics.Process.Start(psi);
            if (process == null)
                return null;
            var stdoutTask = process.StandardOutput.ReadToEndAsync();
            var stderrTask = process.StandardError.ReadToEndAsync();
            if (!process.WaitForExit(4000))
            {
                try { process.Kill(entireProcessTree: true); } catch { /* probe is best-effort */ }
                return null;
            }

            var stdout = stdoutTask.GetAwaiter().GetResult();
            _ = stderrTask.GetAwaiter().GetResult();
            GpuInfo? best = null;
            foreach (var raw in stdout.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
            {
                var parts = raw.Split(',');
                if (parts.Length < 3)
                    continue;
                var name = string.Join(",", parts.Take(parts.Length - 2)).Trim();
                if (!double.TryParse(parts[^2].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var totalMiB))
                    continue;
                if (!double.TryParse(parts[^1].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var freeMiB))
                    continue;
                ulong dedicated = (ulong)(totalMiB * 1024 * 1024);
                ulong free = (ulong)(freeMiB * 1024 * 1024);
                var info = new GpuInfo(name, dedicated, free, dedicated >= 512L * 1024 * 1024, true);
                if (best == null || info.DedicatedBytes > best.DedicatedBytes)
                    best = info;
            }

            return best;
        }
        catch
        {
            return null;
        }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode, Pack = 8)]
    struct DxgiAdapterDesc1
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string Description;
        public uint VendorId;
        public uint DeviceId;
        public uint SubSysId;
        public uint Revision;
        public ulong DedicatedVideoMemory;
        public ulong DedicatedSystemMemory;
        public ulong SharedSystemMemory;
        public uint AdapterLuidLow;
        public int AdapterLuidHigh;
        public uint Flags;
        public uint Padding;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct VideoMemoryInfo
    {
        public ulong Budget;
        public ulong CurrentUsage;
        public ulong AvailableForReservation;
        public ulong CurrentReservation;
    }

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    delegate int EnumAdapters1(IntPtr self, uint index, out IntPtr adapter);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    delegate int GetDesc1(IntPtr self, IntPtr desc);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    delegate int QueryInterface(IntPtr self, ref Guid iid, out IntPtr ppv);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    delegate int QueryVideoMemoryInfo(IntPtr self, uint node, int segment, IntPtr info);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    delegate uint Release(IntPtr self);

    static class Vtable
    {
        public static T Get<T>(IntPtr com, int slot) where T : Delegate
        {
            var table = Marshal.ReadIntPtr(com);
            var fn = Marshal.ReadIntPtr(table, slot * IntPtr.Size);
            return Marshal.GetDelegateForFunctionPointer<T>(fn);
        }
    }

    [DllImport("dxgi.dll", ExactSpelling = true)]
    static extern int CreateDXGIFactory1(ref Guid riid, out IntPtr factory);
}
