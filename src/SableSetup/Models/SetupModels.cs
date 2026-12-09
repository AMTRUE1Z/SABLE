namespace SableSetup.Models;

public enum ChatterboxTier
{
    Nano = 1,
    Turbo = 2,
    Original = 3
}

public static class TierIds
{
    public static string ToId(ChatterboxTier tier) => tier switch
    {
        ChatterboxTier.Nano => "nano",
        ChatterboxTier.Original => "original",
        _ => "turbo"
    };

    public static ChatterboxTier Parse(string? id) => id switch
    {
        "nano" => ChatterboxTier.Nano,
        "original" => ChatterboxTier.Original,
        _ => ChatterboxTier.Turbo
    };

    public static string DisplayName(ChatterboxTier tier) => tier switch
    {
        ChatterboxTier.Nano => "Chatterbox-Nano",
        ChatterboxTier.Original => "Chatterbox Original",
        _ => "Chatterbox-Turbo"
    };
}

[Flags]
public enum ScanCategories
{
    None = 0,
    Steam = 1,
    Apps = 2,
    Toolchain = 4,
    AudioDisplay = 8,
    All = Steam | Apps | Toolchain | AudioDisplay
}

public sealed record HardwareReport(
    string CpuName,
    int Threads,
    bool Avx2,
    ulong TotalRamBytes,
    ulong FreeRamBytes,
    string GpuName,
    ulong DedicatedVramBytes,
    ulong FreeVramBytes,
    bool DiscreteGpu,
    bool FreeVramMeasured);

public sealed record BenchmarkResult(double Gflops, double MemoryGbps);

public sealed record TierEstimate(
    ChatterboxTier Tier,
    double GenerationSeconds,
    double ResourcePercent,
    string ResourceName,
    double Score,
    bool Eligible,
    string MetricText,
    string? Note);

public sealed record TierAssessment(
    HardwareReport Hardware,
    BenchmarkResult Benchmark,
    IReadOnlyList<TierEstimate> Tiers,
    ChatterboxTier Recommended);

public sealed record ScanProgress(double Percent, string Detail, int SteamGames, int Apps, int Repos);

public sealed record ScanSummary(
    int SteamGames,
    int Apps,
    int Tools,
    int Repos,
    int AudioDevices,
    int Displays,
    IReadOnlyList<string> Warnings);

public sealed class VoiceConfig
{
    public string Engine { get; set; } = "chatterbox";

    /// <summary>Weights stay on disk later. The wizard only records the tier.</summary>
    public string ModelDownload { get; set; } = "deferred";
}

public sealed class DiagnosticsConfig
{
    public string Cpu { get; set; } = "";
    public int Threads { get; set; }
    public bool Avx2 { get; set; }
    public ulong TotalRamBytes { get; set; }
    public ulong FreeRamBytes { get; set; }
    public string Gpu { get; set; } = "";
    public ulong DedicatedVramBytes { get; set; }
    public ulong FreeVramBytes { get; set; }
    public bool DiscreteGpu { get; set; }
    public bool FreeVramMeasured { get; set; }
    public double BenchmarkGflops { get; set; }
    public double BenchmarkMemoryGbps { get; set; }
    public DateTimeOffset RanAt { get; set; }
}

public sealed class ScanConfig
{
    public int SteamGames { get; set; }
    public int Apps { get; set; }
    public int Tools { get; set; }
    public int Repos { get; set; }
    public int AudioDevices { get; set; }
    public int Displays { get; set; }
    public List<string> Warnings { get; set; } = [];
}

public sealed class PreferencesConfig
{
    public bool LaunchWithWindows { get; set; }
    public bool ConfirmCommands { get; set; } = true;
    public bool KeepTranscriptsLocal { get; set; } = true;
}

public sealed class KeybindsConfig
{
    public int PushToTalkVirtualKey { get; set; } = 0xA3;
}

public sealed class PluginsConfig
{
    public bool Coding { get; set; } = true;
    public bool Pc { get; set; } = true;
    public bool Games { get; set; } = true;
}

public sealed class UpdatesConfig
{
    public bool Automatic { get; set; } = true;
    public string Channel { get; set; } = "stable";
    public string CurrentVersion { get; set; } = AppRelease.Version;
    public bool FeedConnected { get; set; }
    public string GitHubRepo { get; set; } = "";
}

public sealed class ModelRoute
{
    public string Provider { get; set; } = "deepseek-web";
    public string BaseUrl { get; set; } = "https://api.openai.com/v1";
    public string ApiKey { get; set; } = "";
    public string Model { get; set; } = "deepseek-chat";

    public string ResolveBaseUrl(ModelsConfig parent) => Provider switch
    {
        "deepseek-web" => $"http://127.0.0.1:{parent.WebPort}/v1",
        "deepseek-api" => "https://api.deepseek.com/v1",
        _ => string.IsNullOrWhiteSpace(BaseUrl) ? "https://api.openai.com/v1" : BaseUrl.Trim().TrimEnd('/')
    };

    public string ResolveApiKey(ModelsConfig parent) =>
        Provider == "deepseek-web" ? parent.LocalProxyKey : ApiKey.Trim();
}

public sealed class ModelsConfig
{
    public ModelRoute Chat { get; set; } = new() { Model = "deepseek-chat" };
    public ModelRoute Coding { get; set; } = new() { Model = "deepseek-reasoner" };
    public string DeepSeekWebToken { get; set; } = "";
    public string LocalProxyKey { get; set; } = "";
    public int WebPort { get; set; } = 8765;
}

public static class AppRelease
{
    public const string Version = "0.1.0";
}

public sealed class SetupConfig
{
    public string ChatterboxTier { get; set; } = "turbo";
    public string RecommendedTier { get; set; } = "turbo";
    public bool TierOverridden { get; set; }
    public VoiceConfig Voice { get; set; } = new();
    public DiagnosticsConfig? Diagnostics { get; set; }
    public PreferencesConfig Preferences { get; set; } = new();
    public KeybindsConfig Keybinds { get; set; } = new();
    public PluginsConfig Plugins { get; set; } = new();
    public UpdatesConfig Updates { get; set; } = new();
    public ModelsConfig Models { get; set; } = new();
    public bool ScanCompleted { get; set; }
    public ScanConfig? Scan { get; set; }
    public DateTimeOffset? SetupCompletedAt { get; set; }
}
