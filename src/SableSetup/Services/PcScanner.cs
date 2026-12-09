using System.Diagnostics;
using Microsoft.Data.Sqlite;
using Microsoft.Win32;
using SableSetup.Interop;
using SableSetup.Models;

namespace SableSetup.Services;

static class PcScanner
{
    public static Task<ScanSummary> ScanAsync(
        ScanCategories categories,
        IProgress<ScanProgress>? progress,
        CancellationToken cancellationToken) =>
        Task.Run(() => Scan(categories, progress, cancellationToken), cancellationToken);

    public static ScanSummary Scan(
        ScanCategories categories,
        IProgress<ScanProgress>? progress,
        CancellationToken cancellationToken)
    {
        var phases = new List<ScanCategories>();
        if (categories.HasFlag(ScanCategories.Steam)) phases.Add(ScanCategories.Steam);
        if (categories.HasFlag(ScanCategories.Apps)) phases.Add(ScanCategories.Apps);
        if (categories.HasFlag(ScanCategories.Toolchain)) phases.Add(ScanCategories.Toolchain);
        if (categories.HasFlag(ScanCategories.AudioDisplay)) phases.Add(ScanCategories.AudioDisplay);

        int steam = 0, apps = 0, tools = 0, repos = 0, audio = 0, displays = 0;
        var warnings = new List<string>();
        int completed = 0;

        void Report(string detail)
        {
            double percent = phases.Count == 0 ? 100 : completed * 100d / phases.Count;
            progress?.Report(new ScanProgress(percent, detail, steam, apps, repos));
        }

        using var connection = SetupStore.OpenDatabase();
        Report("Preparing index");

        foreach (var phase in phases)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                switch (phase)
                {
                    case ScanCategories.Steam:
                        Report("Reading Steam libraries");
                        steam = ScanSteam(connection);
                        break;
                    case ScanCategories.Apps:
                        Report("Reading installed apps");
                        apps = ScanApps(connection);
                        break;
                    case ScanCategories.Toolchain:
                        Report("Probing compilers and editors");
                        tools = ScanTools(connection, cancellationToken);
                        Report("Looking for git repositories");
                        repos = ScanRepos(connection, cancellationToken);
                        break;
                    case ScanCategories.AudioDisplay:
                        Report("Enumerating audio and displays");
                        (audio, displays) = ScanDevices(connection);
                        break;
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                warnings.Add($"{phase}: {ex.Message}");
                SetupStore.Log($"scan {phase} failed: {ex}");
            }

            completed++;
            Report(phase.ToString());
        }

        WriteMeta(connection, steam, apps, tools, repos, audio, displays, warnings);
        progress?.Report(new ScanProgress(100, "Scan complete", steam, apps, repos));
        return new ScanSummary(steam, apps, tools, repos, audio, displays, warnings);
    }

    static int ScanSteam(SqliteConnection connection)
    {
        Delete(connection, "DELETE FROM steam_games;");
        string? steamPath = null;
        using (var key = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam"))
            steamPath = key?.GetValue("SteamPath") as string;

        if (string.IsNullOrWhiteSpace(steamPath) || !Directory.Exists(steamPath))
            return 0;

        var libraries = LibraryPaths(steamPath);
        using var transaction = connection.BeginTransaction();
        using var insert = connection.CreateCommand();
        insert.Transaction = transaction;
        insert.CommandText = """
            INSERT INTO steam_games (app_id, title, install_path, launch_uri)
            VALUES ($id, $title, $path, $uri)
            ON CONFLICT(app_id) DO UPDATE SET
              title = excluded.title,
              install_path = excluded.install_path,
              launch_uri = excluded.launch_uri;
            """;
        var idParam = insert.Parameters.Add("$id", SqliteType.Integer);
        var titleParam = insert.Parameters.Add("$title", SqliteType.Text);
        var pathParam = insert.Parameters.Add("$path", SqliteType.Text);
        var uriParam = insert.Parameters.Add("$uri", SqliteType.Text);

        int count = 0;
        foreach (var library in libraries)
        {
            var apps = Path.Combine(library, "steamapps");
            if (!Directory.Exists(apps))
                continue;
            IEnumerable<string> manifests;
            try { manifests = Directory.EnumerateFiles(apps, "appmanifest_*.acf"); }
            catch { continue; }

            foreach (var manifest in manifests)
            {
                VdfNode root;
                try { root = VdfReader.Parse(File.ReadAllText(manifest)); }
                catch { continue; }
                if (!root.Children.TryGetValue("AppState", out var state))
                    continue;
                if (!int.TryParse(Child(state, "appid"), out var appId) || appId <= 0)
                    continue;
                var title = Child(state, "name");
                if (string.IsNullOrWhiteSpace(title))
                    continue;
                var installDir = Child(state, "installdir");
                string? installPath = string.IsNullOrWhiteSpace(installDir)
                    ? null
                    : Path.Combine(apps, "common", installDir);
                idParam.Value = appId;
                titleParam.Value = title;
                pathParam.Value = (object?)installPath ?? DBNull.Value;
                uriParam.Value = $"steam://rungameid/{appId}";
                insert.ExecuteNonQuery();
                count++;
            }
        }

        transaction.Commit();
        return count;
    }

    static List<string> LibraryPaths(string steamPath)
    {
        var paths = new List<string>();
        void Add(string? path)
        {
            if (string.IsNullOrWhiteSpace(path))
                return;
            var full = path.Replace('/', '\\').Trim();
            if (paths.Any(existing => existing.Equals(full, StringComparison.OrdinalIgnoreCase)))
                return;
            paths.Add(full);
        }

        Add(steamPath);
        var vdf = Path.Combine(steamPath, "steamapps", "libraryfolders.vdf");
        if (!File.Exists(vdf))
            return paths;

        VdfNode root;
        try { root = VdfReader.Parse(File.ReadAllText(vdf)); }
        catch { return paths; }
        if (!root.Children.TryGetValue("libraryfolders", out var folders))
            return paths;

        foreach (var child in folders.Children.Values)
        {
            if (!string.IsNullOrWhiteSpace(child.Value))
                Add(child.Value);
            else if (child.Children.TryGetValue("path", out var pathNode))
                Add(pathNode.Value);
        }

        return paths;
    }

    static int ScanApps(SqliteConnection connection)
    {
        Delete(connection, "DELETE FROM apps;");
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var rows = new List<(string Name, string? Publisher, string? Location, string Source)>();

        void Consider(string? name, string? publisher, string? location, string source, object? systemComponent, object? parent)
        {
            if (string.IsNullOrWhiteSpace(name) || IsOne(systemComponent) || parent != null)
                return;
            var trimmed = name.Trim();
            if (trimmed.StartsWith("Update for", StringComparison.OrdinalIgnoreCase))
                return;
            if (!seen.Add(trimmed))
                return;
            rows.Add((trimmed, NullIfEmpty(publisher), NullIfEmpty(location), source));
        }

        ReadUninstall(RegistryHive.LocalMachine, RegistryView.Registry64, Consider);
        ReadUninstall(RegistryHive.LocalMachine, RegistryView.Registry32, Consider);
        ReadUninstall(RegistryHive.CurrentUser, RegistryView.Registry64, Consider);

        foreach (var root in StartMenuRoots())
        {
            if (!Directory.Exists(root))
                continue;
            IEnumerable<string> links;
            try
            {
                links = Directory.EnumerateFiles(root, "*.lnk", SearchOption.AllDirectories).Take(250);
            }
            catch
            {
                continue;
            }

            foreach (var link in links)
            {
                var name = Path.GetFileNameWithoutExtension(link);
                if (string.IsNullOrWhiteSpace(name) || !seen.Add(name))
                    continue;
                rows.Add((name.Trim(), null, link, "start-menu"));
            }
        }

        using var transaction = connection.BeginTransaction();
        using var insert = connection.CreateCommand();
        insert.Transaction = transaction;
        insert.CommandText = """
            INSERT INTO apps (name, publisher, install_location, source)
            VALUES ($name, $publisher, $location, $source);
            """;
        var nameParam = insert.Parameters.Add("$name", SqliteType.Text);
        var publisherParam = insert.Parameters.Add("$publisher", SqliteType.Text);
        var locationParam = insert.Parameters.Add("$location", SqliteType.Text);
        var sourceParam = insert.Parameters.Add("$source", SqliteType.Text);
        foreach (var row in rows)
        {
            nameParam.Value = row.Name;
            publisherParam.Value = (object?)row.Publisher ?? DBNull.Value;
            locationParam.Value = (object?)row.Location ?? DBNull.Value;
            sourceParam.Value = row.Source;
            insert.ExecuteNonQuery();
        }

        transaction.Commit();
        return rows.Count;
    }

    static void ReadUninstall(RegistryHive hive, RegistryView view, Action<string?, string?, string?, string, object?, object?> consider)
    {
        try
        {
            using var baseKey = RegistryKey.OpenBaseKey(hive, view);
            using var uninstall = baseKey.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall");
            if (uninstall == null)
                return;
            foreach (var subName in uninstall.GetSubKeyNames())
            {
                using var sub = uninstall.OpenSubKey(subName);
                if (sub == null)
                    continue;
                consider(
                    sub.GetValue("DisplayName") as string,
                    sub.GetValue("Publisher") as string,
                    sub.GetValue("InstallLocation") as string,
                    "registry",
                    sub.GetValue("SystemComponent"),
                    sub.GetValue("ParentKeyName"));
            }
        }
        catch
        {
            // Some hives are unreadable. The other views still count.
        }
    }

    static int ScanTools(SqliteConnection connection, CancellationToken cancellationToken)
    {
        Delete(connection, "DELETE FROM tools;");
        (string Name, string Args)[] tools =
        [
            ("git", "--version"),
            ("python", "--version"),
            ("py", "--version"),
            ("node", "--version"),
            ("cargo", "--version"),
            ("docker", "--version"),
            ("code", "--version"),
            ("cursor", "--version")
        ];

        using var transaction = connection.BeginTransaction();
        using var insert = connection.CreateCommand();
        insert.Transaction = transaction;
        insert.CommandText = """
            INSERT INTO tools (name, path, version)
            VALUES ($name, $path, $version)
            ON CONFLICT(name) DO UPDATE SET path = excluded.path, version = excluded.version;
            """;
        var nameParam = insert.Parameters.Add("$name", SqliteType.Text);
        var pathParam = insert.Parameters.Add("$path", SqliteType.Text);
        var versionParam = insert.Parameters.Add("$version", SqliteType.Text);
        int count = 0;
        foreach (var tool in tools)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var path = Which(tool.Name);
            if (path == null)
                continue;
            nameParam.Value = tool.Name;
            pathParam.Value = path;
            versionParam.Value = (object?)FirstLine(ReadVersion(path, tool.Args)) ?? DBNull.Value;
            insert.ExecuteNonQuery();
            count++;
        }

        transaction.Commit();
        return count;
    }

    static int ScanRepos(SqliteConnection connection, CancellationToken cancellationToken)
    {
        Delete(connection, "DELETE FROM repos;");
        var repos = FindRepos(cancellationToken);
        using var transaction = connection.BeginTransaction();
        using var insert = connection.CreateCommand();
        insert.Transaction = transaction;
        insert.CommandText = """
            INSERT INTO repos (path, name) VALUES ($path, $name)
            ON CONFLICT(path) DO UPDATE SET name = excluded.name;
            """;
        var pathParam = insert.Parameters.Add("$path", SqliteType.Text);
        var nameParam = insert.Parameters.Add("$name", SqliteType.Text);
        foreach (var repo in repos)
        {
            pathParam.Value = repo;
            nameParam.Value = Path.GetFileName(repo.TrimEnd(Path.DirectorySeparatorChar));
            insert.ExecuteNonQuery();
        }

        transaction.Commit();
        return repos.Count;
    }

    static List<string> FindRepos(CancellationToken cancellationToken)
    {
        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        string[] roots =
        [
            Path.Combine(profile, "source"),
            Path.Combine(profile, "source", "repos"),
            Path.Combine(profile, "repos"),
            Path.Combine(profile, "dev"),
            Path.Combine(profile, "Developer"),
            Path.Combine(profile, "projects"),
            Path.Combine(profile, "code"),
            Path.Combine(profile, "Documents"),
            Path.Combine(profile, "Desktop")
        ];
        var skip = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "node_modules", ".git", "bin", "obj", ".vs", "packages", "Library", "venv", ".nuget", "AppData", "Windows"
        };
        var found = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var root in roots.Where(Directory.Exists).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var queue = new Queue<(string Path, int Depth)>();
            queue.Enqueue((root, 0));
            int visited = 0;
            while (queue.Count > 0 && found.Count < 200 && visited < 2500)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var (path, depth) = queue.Dequeue();
                if (!seen.Add(path))
                    continue;
                visited++;
                if (Directory.Exists(Path.Combine(path, ".git")) || File.Exists(Path.Combine(path, ".git")))
                {
                    found.Add(path);
                    continue;
                }

                if (depth >= 3)
                    continue;

                IEnumerable<string> children;
                try { children = Directory.EnumerateDirectories(path); }
                catch { continue; }

                foreach (var child in children)
                {
                    var name = Path.GetFileName(child);
                    if (name.StartsWith('.') || skip.Contains(name))
                        continue;
                    try
                    {
                        if (new DirectoryInfo(child).Attributes.HasFlag(FileAttributes.ReparsePoint))
                            continue;
                    }
                    catch { continue; }
                    queue.Enqueue((child, depth + 1));
                }
            }
        }

        return found;
    }

    static (int Audio, int Displays) ScanDevices(SqliteConnection connection)
    {
        Delete(connection, "DELETE FROM audio_devices; DELETE FROM displays;");
        var audio = DeviceProbe.AudioEndpoints();
        var displays = DeviceProbe.Displays();
        using var transaction = connection.BeginTransaction();

        using (var insert = connection.CreateCommand())
        {
            insert.Transaction = transaction;
            insert.CommandText = """
                INSERT INTO audio_devices (id, name, kind, is_default)
                VALUES ($id, $name, $kind, $default)
                ON CONFLICT(id) DO UPDATE SET name = excluded.name, kind = excluded.kind, is_default = excluded.is_default;
                """;
            var id = insert.Parameters.Add("$id", SqliteType.Text);
            var name = insert.Parameters.Add("$name", SqliteType.Text);
            var kind = insert.Parameters.Add("$kind", SqliteType.Text);
            var isDefault = insert.Parameters.Add("$default", SqliteType.Integer);
            foreach (var endpoint in audio)
            {
                id.Value = endpoint.Id;
                name.Value = endpoint.Name;
                kind.Value = endpoint.Kind;
                isDefault.Value = endpoint.IsDefault ? 1 : 0;
                insert.ExecuteNonQuery();
            }
        }

        using (var insert = connection.CreateCommand())
        {
            insert.Transaction = transaction;
            insert.CommandText = """
                INSERT INTO displays (device_name, width, height, x, y, is_primary)
                VALUES ($name, $width, $height, $x, $y, $primary)
                ON CONFLICT(device_name) DO UPDATE SET
                  width = excluded.width, height = excluded.height, x = excluded.x, y = excluded.y, is_primary = excluded.is_primary;
                """;
            var name = insert.Parameters.Add("$name", SqliteType.Text);
            var width = insert.Parameters.Add("$width", SqliteType.Integer);
            var height = insert.Parameters.Add("$height", SqliteType.Integer);
            var x = insert.Parameters.Add("$x", SqliteType.Integer);
            var y = insert.Parameters.Add("$y", SqliteType.Integer);
            var primary = insert.Parameters.Add("$primary", SqliteType.Integer);
            foreach (var display in displays)
            {
                name.Value = string.IsNullOrWhiteSpace(display.DeviceName) ? $"display-{display.X}x{display.Y}" : display.DeviceName;
                width.Value = display.Width;
                height.Value = display.Height;
                x.Value = display.X;
                y.Value = display.Y;
                primary.Value = display.Primary ? 1 : 0;
                insert.ExecuteNonQuery();
            }
        }

        transaction.Commit();
        return (audio.Count, displays.Count);
    }

    static void WriteMeta(SqliteConnection connection, int steam, int apps, int tools, int repos, int audio, int displays, List<string> warnings)
    {
        using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO scan_meta (key, value) VALUES ($key, $value)
            ON CONFLICT(key) DO UPDATE SET value = excluded.value;
            """;
        var key = command.Parameters.Add("$key", SqliteType.Text);
        var value = command.Parameters.Add("$value", SqliteType.Text);
        void Put(string k, string v)
        {
            key.Value = k;
            value.Value = v;
            command.ExecuteNonQuery();
        }

        Put("scanned_at", DateTimeOffset.Now.ToString("O"));
        Put("steam_count", steam.ToString());
        Put("app_count", apps.ToString());
        Put("tool_count", tools.ToString());
        Put("repo_count", repos.ToString());
        Put("audio_count", audio.ToString());
        Put("display_count", displays.ToString());
        Put("warnings", string.Join(" | ", warnings));
    }

    static void Delete(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    static string? Child(VdfNode node, string key) =>
        node.Children.TryGetValue(key, out var child) ? child.Value : null;

    static bool IsOne(object? value) => value switch
    {
        int i => i == 1,
        long l => l == 1,
        string s => s == "1",
        _ => false
    };

    static string? NullIfEmpty(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    static IEnumerable<string> StartMenuRoots()
    {
        yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonStartMenu), "Programs");
        yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.StartMenu), "Programs");
    }

    static string? Which(string name)
    {
        try
        {
            var psi = new ProcessStartInfo("where.exe", name)
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            using var process = Process.Start(psi);
            if (process == null)
                return null;
            var output = process.StandardOutput.ReadToEnd();
            if (!process.WaitForExit(2000))
            {
                try { process.Kill(entireProcessTree: true); } catch { }
                return null;
            }

            return output.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()?.Trim();
        }
        catch
        {
            return null;
        }
    }

    static string? ReadVersion(string file, string args)
    {
        try
        {
            var psi = new ProcessStartInfo(file, args)
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            using var process = Process.Start(psi);
            if (process == null)
                return null;
            var stdout = process.StandardOutput.ReadToEndAsync();
            var stderr = process.StandardError.ReadToEndAsync();
            if (!process.WaitForExit(2500))
            {
                try { process.Kill(entireProcessTree: true); } catch { }
                return null;
            }

            var text = (stdout.GetAwaiter().GetResult() + "\n" + stderr.GetAwaiter().GetResult()).Trim();
            return string.IsNullOrWhiteSpace(text) ? null : text;
        }
        catch
        {
            return null;
        }
    }

    static string? FirstLine(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return null;
        var line = text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()?.Trim();
        return line is { Length: > 160 } ? line[..160] : line;
    }
}
