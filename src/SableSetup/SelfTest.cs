using System.Runtime.InteropServices;
using System.Text.Json;
using SableSetup.Models;
using SableSetup.Services;

namespace SableSetup;

static class SelfTest
{
    [DllImport("kernel32.dll")]
    static extern bool AttachConsole(int processId);

    public static int Run()
    {
        AttachConsole(-1);
        var home = Path.Combine(Path.GetTempPath(), "sable-self-test-" + Guid.NewGuid().ToString("N"));
        Environment.SetEnvironmentVariable("SABLE_HOME", home);
        var reportPath = Path.Combine(home, "self-test.txt");
        var lines = new List<string>();
        try
        {
            Directory.CreateDirectory(home);
            AssertVdf();
            lines.Add("vdf: ok");

            AssertGuardrail();
            lines.Add("guardrail: tier 3 blocked under 3GB free VRAM");

            var hardware = HardwareProbe.Capture();
            lines.Add("cpu: " + hardware.CpuName);
            lines.Add($"threads: {hardware.Threads} avx2: {hardware.Avx2}");
            lines.Add($"ram: {hardware.FreeRamBytes}/{hardware.TotalRamBytes}");
            lines.Add($"gpu: {hardware.GpuName} discrete={hardware.DiscreteGpu} vram={hardware.DedicatedVramBytes} free={hardware.FreeVramBytes} measured={hardware.FreeVramMeasured}");
            lines.Add("chip: " + HardwareProbe.ChipText(hardware));
            if (hardware.Threads < 1 || hardware.TotalRamBytes == 0)
                throw new InvalidOperationException("Hardware probe returned an empty machine.");

            var benchmark = ComputeBenchmark.Run(TimeSpan.FromMilliseconds(700), TimeSpan.FromMilliseconds(350), CancellationToken.None);
            lines.Add($"benchmark: {benchmark.Gflops:0.00} GFLOP/s, {benchmark.MemoryGbps:0.00} GB/s");
            if (benchmark.Gflops <= 0 || benchmark.MemoryGbps <= 0)
                throw new InvalidOperationException("Benchmark produced a zero rate.");

            var assessment = TierAdvisor.Score(hardware, benchmark);
            foreach (var tier in assessment.Tiers)
                lines.Add($"{tier.Tier}: {tier.MetricText} score={tier.Score:0.00} eligible={tier.Eligible} {tier.Note}");
            lines.Add("recommended: " + assessment.Recommended);
            if (assessment.Tiers.Count != 3)
                throw new InvalidOperationException("Expected three tiers.");
            if (assessment.Tiers.Any(tier => tier.Tier == ChatterboxTier.Original && tier.Eligible) &&
                Gb(hardware.FreeVramBytes) < 3)
                throw new InvalidOperationException("Tier 3 was marked eligible without 3GB free VRAM.");

            var scan = PcScanner.Scan(ScanCategories.All, null, CancellationToken.None);
            lines.Add($"scan: steam={scan.SteamGames} apps={scan.Apps} tools={scan.Tools} repos={scan.Repos} audio={scan.AudioDevices} displays={scan.Displays}");
            if (scan.Warnings.Count > 0)
                lines.Add("warnings: " + string.Join(" | ", scan.Warnings));
            if (scan.Apps < 1 || scan.Displays < 1)
                throw new InvalidOperationException("Scan missed apps or displays on this PC.");

            var config = SetupStore.Build(assessment.Recommended, assessment, overridden: false, scan);
            SetupStore.Save(config);
            if (!File.Exists(SetupStore.ConfigPath) || !File.Exists(SetupStore.DatabasePath))
                throw new InvalidOperationException("Profile files were not written.");
            var roundTrip = JsonSerializer.Deserialize<SetupConfig>(File.ReadAllText(SetupStore.ConfigPath), new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true
            });
            if (roundTrip?.ChatterboxTier != TierIds.ToId(assessment.Recommended))
                throw new InvalidOperationException("config.json did not round-trip the tier.");

            lines.Add("config: " + SetupStore.ConfigPath);
            lines.Add("db: " + SetupStore.DatabasePath);
            lines.Add("PASS");
            Write(reportPath, lines);
            Console.WriteLine(string.Join(Environment.NewLine, lines));
            return 0;
        }
        catch (Exception ex)
        {
            lines.Add("FAIL");
            lines.Add(ex.ToString());
            try { Write(reportPath, lines); } catch { /* the exception is the result */ }
            Console.Error.WriteLine(ex);
            return 1;
        }
    }

    static void AssertVdf()
    {
        const string text = """
            "libraryfolders"
            {
                "0"
                {
                    "path" "C:\\Games\\Steam"
                }
                "1"
                {
                    "path" "D:\\SteamLibrary"
                }
            }
            """;
        var root = VdfReader.Parse(text);
        var folders = root.Children["libraryfolders"];
        if (folders.Children["0"].Children["path"].Value != @"C:\Games\Steam")
            throw new InvalidOperationException("VDF parser missed the first library path.");
        if (folders.Children["1"].Children["path"].Value != @"D:\SteamLibrary")
            throw new InvalidOperationException("VDF parser missed the second library path.");

        const string manifest = """
            "AppState"
            {
                "appid" "730"
                "name" "Counter-Strike 2"
                "installdir" "Counter-Strike Global Offensive"
            }
            """;
        var app = VdfReader.Parse(manifest);
        if (app.Children["AppState"].Children["name"].Value != "Counter-Strike 2")
            throw new InvalidOperationException("VDF parser missed the manifest name.");
    }

    static void AssertGuardrail()
    {
        var hardware = new HardwareReport(
            "Test CPU",
            16,
            true,
            32ul << 30,
            24ul << 30,
            "NVIDIA GeForce RTX 3050",
            4ul << 30,
            2ul << 30,
            true,
            true);
        var assessment = TierAdvisor.Score(hardware, new BenchmarkResult(12, 20));
        var original = assessment.Tiers.Single(tier => tier.Tier == ChatterboxTier.Original);
        if (original.Eligible || assessment.Recommended == ChatterboxTier.Original)
            throw new InvalidOperationException("Tier 3 was recommended with only 2GB free VRAM.");
    }

    static double Gb(ulong bytes) => bytes / 1024d / 1024d / 1024d;

    static void Write(string path, List<string> lines)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllLines(path, lines);
    }
}
