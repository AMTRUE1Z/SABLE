using System.Diagnostics;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;

namespace SableSetup.Services;

sealed record UpdateOffer(string Version, string AssetUrl, string AssetName);

static class AppUpdate
{
    public const string PackageName = "Sable-win-x64.zip";

    public static string InstallDir => Path.Combine(SetupStore.Root, "app");

    public static bool IsInstalledCopy
    {
        get
        {
            var current = Path.GetFullPath(AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar));
            var installed = Path.GetFullPath(InstallDir.TrimEnd(Path.DirectorySeparatorChar));
            return current.Equals(installed, StringComparison.OrdinalIgnoreCase);
        }
    }

    public static async Task<UpdateOffer?> CheckAsync(string repo, string channel, CancellationToken cancellationToken)
    {
        repo = repo.Trim().Trim('/');
        if (!repo.Contains('/'))
            return null;

        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
        http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("Sable", SableSetup.Models.AppRelease.Version));
        http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        using var response = await http.GetAsync($"https://api.github.com/repos/{repo}/releases?per_page=15", cancellationToken);
        response.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
        if (!Version.TryParse(SableSetup.Models.AppRelease.Version, out var local))
            return null;

        var wantPreview = channel.Equals("preview", StringComparison.OrdinalIgnoreCase);
        foreach (var release in doc.RootElement.EnumerateArray())
        {
            var prerelease = release.TryGetProperty("prerelease", out var flag) && flag.GetBoolean();
            if (prerelease && !wantPreview)
                continue;
            var tag = release.TryGetProperty("tag_name", out var tagValue) ? tagValue.GetString() : null;
            if (!Version.TryParse(Normalize(tag), out var remote) || remote <= local)
                continue;
            if (!release.TryGetProperty("assets", out var assets))
                continue;
            foreach (var asset in assets.EnumerateArray())
            {
                var name = asset.TryGetProperty("name", out var nameValue) ? nameValue.GetString() : null;
                var url = asset.TryGetProperty("browser_download_url", out var urlValue) ? urlValue.GetString() : null;
                if (name != null && url != null && name.Equals(PackageName, StringComparison.OrdinalIgnoreCase))
                    return new UpdateOffer(remote.ToString(), url, name);
            }
        }

        return null;
    }

    public static async Task<string> DownloadAsync(UpdateOffer offer, CancellationToken cancellationToken)
    {
        var folder = Path.Combine(SetupStore.Root, "updates");
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, "pending.zip");
        using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
        http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("Sable", SableSetup.Models.AppRelease.Version));
        await using var stream = await http.GetStreamAsync(offer.AssetUrl, cancellationToken);
        await using var file = File.Create(path);
        await stream.CopyToAsync(file, cancellationToken);
        return path;
    }

    public static void Apply(string zipPath)
    {
        var source = Path.Combine(AppContext.BaseDirectory, "SableUpdater.exe");
        if (!File.Exists(source))
            throw new FileNotFoundException("SableUpdater.exe is not next to Sable.exe.", source);

        var folder = Path.Combine(SetupStore.Root, "updates");
        Directory.CreateDirectory(folder);
        var updater = Path.Combine(folder, "SableUpdater.exe");
        File.Copy(source, updater, overwrite: true);
        Process.Start(new ProcessStartInfo(updater)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            Arguments = $"--pid {Environment.ProcessId} --zip \"{zipPath}\" --dir \"{AppContext.BaseDirectory}\" --exe Sable.exe"
        });
    }

    static string Normalize(string? tag)
    {
        var value = (tag ?? "").Trim().TrimStart('v', 'V');
        var parts = value.Split('.', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length switch
        {
            1 => value + ".0.0",
            2 => value + ".0",
            _ => value
        };
    }
}
