using SableSetup.Models;

namespace SableSetup.Services;

static class TierAdvisor
{
    const double NanoFootprintGb = 0.40;
    const double TurboFootprintGb = 1.50;
    const double OriginalFootprintGb = 2.80;

    public static TierAssessment Score(HardwareReport hardware, BenchmarkResult benchmark)
    {
        double freeRamGb = Math.Max(Gb(hardware.FreeRamBytes), 0.5);
        double totalVramGb = Gb(hardware.DedicatedVramBytes);
        double freeVramGb = Gb(hardware.FreeVramBytes);

        double perThread = benchmark.Gflops / Math.Max(hardware.Threads, 1);
        // The kernel is a relative proxy, not peak FLOPs. 0.20 GFLOP/s per thread
        // matches a current desktop (Ryzen 5 class) to the brochure Nano time of ~0.3s.
        double cpuScale = Clamp(0.20 / Math.Max(perThread, 0.05), 0.40, 2.80);

        double nanoSeconds = 0.30 * cpuScale;
        var nano = Estimate(
            ChatterboxTier.Nano,
            nanoSeconds,
            NanoFootprintGb,
            freeRamGb,
            freeRamGb,
            "RAM",
            eligible: true,
            note: null);

        bool turboOnGpu = hardware.DiscreteGpu && freeVramGb >= 1.2;
        double turboSeconds = turboOnGpu
            ? 0.12 * Clamp(8.0 / Math.Max(totalVramGb, 4), 0.75, 2.2)
            : 0.55 * cpuScale;
        var turbo = Estimate(
            ChatterboxTier.Turbo,
            turboSeconds,
            TurboFootprintGb,
            turboOnGpu ? Math.Max(freeVramGb, 0.25) : freeRamGb,
            turboOnGpu ? Math.Max(freeVramGb, 0.25) : freeRamGb,
            turboOnGpu ? "VRAM" : "RAM",
            eligible: true,
            note: turboOnGpu ? null : "CPU fallback on this PC");

        bool originalFits = hardware.DiscreteGpu && freeVramGb >= 3.0 && OriginalFootprintGb < freeVramGb;
        double originalSeconds = hardware.DiscreteGpu
            ? 0.60 * Clamp(12.0 / Math.Max(totalVramGb, 4), 0.70, 2.4)
            : 1.40 * cpuScale;
        string originalPool = hardware.DiscreteGpu ? "VRAM" : "RAM";
        double originalFree = hardware.DiscreteGpu ? Math.Max(freeVramGb, 0.25) : freeRamGb;
        var original = Estimate(
            ChatterboxTier.Original,
            originalSeconds,
            OriginalFootprintGb,
            originalFree,
            originalFree,
            originalPool,
            originalFits,
            originalFits ? null : "Needs 3GB free VRAM to recommend");

        var tiers = new[] { nano, turbo, original };
        var recommended = tiers.Where(tier => tier.Eligible).OrderByDescending(tier => tier.Score).First().Tier;
        return new TierAssessment(hardware, benchmark, tiers, recommended);
    }

    static TierEstimate Estimate(
        ChatterboxTier tier,
        double seconds,
        double footprintGb,
        double freeGb,
        double percentBasisGb,
        string resourceName,
        bool eligible,
        string? note)
    {
        double percent = percentBasisGb <= 0 ? 0 : footprintGb / percentBasisGb * 100d;
        double score = Speed(seconds) / Crowding(footprintGb, freeGb);
        return new TierEstimate(tier, seconds, percent, resourceName, score, eligible, Metric(percent, resourceName, seconds), note);
    }

    /// <summary>
    /// Raw footprint/free always crowns the smallest model. Crowding is pressure
    /// against a 25% free-memory headroom budget, with a floor, so Turbo can win
    /// when it is fast and still leaves room for games and builds.
    /// </summary>
    static double Crowding(double footprintGb, double freeGb)
    {
        double pressure = footprintGb / Math.Max(freeGb, 0.25);
        return Math.Max(pressure / 0.25, 0.35);
    }

    static double Speed(double seconds) => 1d / Math.Max(seconds, 0.05);

    static string Metric(double percent, string resourceName, double seconds)
    {
        string pct = percent < 10 ? percent.ToString("0.0") : percent.ToString("0");
        string time = seconds < 1 ? seconds.ToString("0.00") : seconds.ToString("0.0");
        return $"~{pct}% free {resourceName} | {time}s";
    }

    static double Gb(ulong bytes) => bytes / 1024d / 1024d / 1024d;

    static double Clamp(double value, double min, double max) => Math.Min(max, Math.Max(min, value));
}
