using System.Runtime.InteropServices;
using System.Runtime.Intrinsics.X86;
using Microsoft.Win32;
using SableSetup.Interop;
using SableSetup.Models;

namespace SableSetup.Services;

static class HardwareProbe
{
    public static HardwareReport Capture()
    {
        ReadMemory(out var totalRam, out var freeRam);
        var gpu = CaptureGpu();
        return new HardwareReport(
            ReadCpuName(),
            Environment.ProcessorCount,
            Avx2.IsSupported,
            totalRam,
            freeRam,
            gpu.Name,
            gpu.DedicatedBytes,
            gpu.FreeBytes,
            gpu.Discrete,
            gpu.FreeMeasured);
    }

    public static string ChipText(HardwareReport hardware)
    {
        var ram = FormatGb(hardware.TotalRamBytes);
        var threads = $"{hardware.Threads} Threads";
        if (!hardware.DiscreteGpu || hardware.DedicatedVramBytes == 0)
            return $"Integrated graphics · {ram}GB RAM · {threads}";

        var vram = FormatGb(hardware.DedicatedVramBytes);
        return $"{ShortGpuName(hardware.GpuName)} ({vram}GB) · {ram}GB RAM · {threads}";
    }

    public static string FormatGb(ulong bytes)
    {
        double gb = bytes / 1024d / 1024d / 1024d;
        return gb >= 10 ? gb.ToString("0") : gb.ToString("0.#");
    }

    static string ShortGpuName(string name)
    {
        var trimmed = name.Trim();
        foreach (var prefix in new[] { "NVIDIA ", "AMD ", "Intel(R) " })
        {
            if (trimmed.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                return trimmed[prefix.Length..].Trim();
        }

        return trimmed;
    }

    static string ReadCpuName()
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0");
            var raw = key?.GetValue("ProcessorNameString") as string;
            if (string.IsNullOrWhiteSpace(raw))
                return "Unknown CPU";
            return string.Join(' ', raw.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        }
        catch
        {
            return "Unknown CPU";
        }
    }

    static void ReadMemory(out ulong total, out ulong free)
    {
        var status = new MemoryStatusEx { Length = (uint)Marshal.SizeOf<MemoryStatusEx>() };
        if (!GlobalMemoryStatusEx(ref status))
        {
            total = 0;
            free = 0;
            return;
        }

        total = status.TotalPhys;
        free = status.AvailPhys;
    }

    static GpuInfo CaptureGpu()
    {
        GpuInfo? dxgi = null;
        try { dxgi = DxgiProbe.TryQuery(); }
        catch { /* registry fallback below */ }

        if (dxgi != null && dxgi.Discrete && dxgi.Name.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase))
        {
            var nv = DxgiProbe.TryNvidiaSmi();
            if (nv != null)
                return nv;
        }

        if (dxgi != null)
            return dxgi;

        var fromRegistry = ReadGpuFromRegistry();
        if (fromRegistry != null)
            return fromRegistry;

        var nvOnly = DxgiProbe.TryNvidiaSmi();
        return nvOnly ?? new GpuInfo("Graphics adapter", 0, 0, false, false);
    }

    static GpuInfo? ReadGpuFromRegistry()
    {
        try
        {
            using var root = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}");
            if (root == null)
                return null;

            GpuInfo? best = null;
            foreach (var sub in root.GetSubKeyNames())
            {
                using var key = root.OpenSubKey(sub);
                var name = key?.GetValue("DriverDesc") as string;
                if (string.IsNullOrWhiteSpace(name) || name.Contains("Microsoft Basic", StringComparison.OrdinalIgnoreCase))
                    continue;
                ulong bytes = key?.GetValue("HardwareInformation.qwMemorySize") switch
                {
                    long l when l > 0 => (ulong)l,
                    ulong u => u,
                    byte[] raw when raw.Length >= 8 => BitConverter.ToUInt64(raw, 0),
                    _ => 0ul
                };
                var info = new GpuInfo(name.Trim(), bytes, bytes == 0 ? 0 : (ulong)(bytes * 0.85), bytes >= 512L * 1024 * 1024, false);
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

    [StructLayout(LayoutKind.Sequential)]
    struct MemoryStatusEx
    {
        public uint Length;
        public uint MemoryLoad;
        public ulong TotalPhys;
        public ulong AvailPhys;
        public ulong TotalPageFile;
        public ulong AvailPageFile;
        public ulong TotalVirtual;
        public ulong AvailVirtual;
        public ulong AvailExtendedVirtual;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool GlobalMemoryStatusEx(ref MemoryStatusEx status);
}
