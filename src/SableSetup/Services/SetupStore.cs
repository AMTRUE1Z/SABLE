using System.Text.Json;
using Microsoft.Data.Sqlite;
using SableSetup.Models;

namespace SableSetup.Services;

static class SetupStore
{
    static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    public static string Root =>
        Environment.GetEnvironmentVariable("SABLE_HOME")
        ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Sable");

    public static string ConfigPath => Path.Combine(Root, "config.json");
    public static string DatabasePath => Path.Combine(Root, "context.db");
    public static string ModelsPath => Path.Combine(Root, "models");
    public static string LogsPath => Path.Combine(Root, "logs");

    public static void EnsureLayout()
    {
        Directory.CreateDirectory(Root);
        Directory.CreateDirectory(ModelsPath);
        Directory.CreateDirectory(LogsPath);
    }

    public static void Log(string message)
    {
        try
        {
            EnsureLayout();
            var line = $"{DateTimeOffset.Now:O}  {message}{Environment.NewLine}";
            File.AppendAllText(Path.Combine(LogsPath, "setup.log"), line);
        }
        catch
        {
            // Diagnostics must not take the wizard down.
        }
    }

    public static SqliteConnection OpenDatabase()
    {
        EnsureLayout();
        var builder = new SqliteConnectionStringBuilder
        {
            DataSource = DatabasePath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Pooling = false
        };
        var connection = new SqliteConnection(builder.ToString());
        connection.Open();
        using var pragma = connection.CreateCommand();
        pragma.CommandText = "PRAGMA journal_mode=DELETE;";
        pragma.ExecuteNonQuery();
        EnsureSchema(connection);
        return connection;
    }

    public static void EnsureDatabase()
    {
        using var connection = OpenDatabase();
    }

    public static SetupConfig? TryLoad()
    {
        if (!File.Exists(ConfigPath))
            return null;

        return JsonSerializer.Deserialize<SetupConfig>(File.ReadAllText(ConfigPath), new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true
        });
    }

    public static bool IsComplete() => TryLoad()?.SetupCompletedAt is not null;

    public static void DeleteProfileData()
    {
        foreach (var path in new[]
        {
            ConfigPath,
            ConfigPath + ".tmp",
            DatabasePath,
            DatabasePath + "-wal",
            DatabasePath + "-shm"
        })
        {
            try
            {
                if (File.Exists(path))
                    File.Delete(path);
            }
            catch (Exception ex)
            {
                Log("delete " + path + ": " + ex.Message);
            }
        }
    }

    public static void Save(SetupConfig config)
    {
        EnsureLayout();
        EnsureDatabase();
        var json = JsonSerializer.Serialize(config, JsonOptions);
        var temp = ConfigPath + ".tmp";
        File.WriteAllText(temp, json);
        File.Move(temp, ConfigPath, overwrite: true);
        Log($"saved config tier={config.ChatterboxTier} scan={config.ScanCompleted}");
    }

    public static SetupConfig Build(
        ChatterboxTier selected,
        TierAssessment? assessment,
        bool overridden,
        ScanSummary? scan,
        PreferencesConfig? preferences = null,
        PluginsConfig? plugins = null,
        UpdatesConfig? updates = null)
    {
        var config = new SetupConfig
        {
            ChatterboxTier = TierIds.ToId(selected),
            RecommendedTier = TierIds.ToId(assessment?.Recommended ?? selected),
            TierOverridden = overridden,
            Preferences = preferences ?? new PreferencesConfig(),
            Plugins = plugins ?? new PluginsConfig(),
            Updates = updates ?? new UpdatesConfig(),
            ScanCompleted = scan != null,
            SetupCompletedAt = DateTimeOffset.Now,
            Scan = scan == null ? null : new ScanConfig
            {
                SteamGames = scan.SteamGames,
                Apps = scan.Apps,
                Tools = scan.Tools,
                Repos = scan.Repos,
                AudioDevices = scan.AudioDevices,
                Displays = scan.Displays,
                Warnings = scan.Warnings.ToList()
            }
        };

        if (assessment != null)
        {
            var hardware = assessment.Hardware;
            config.Diagnostics = new DiagnosticsConfig
            {
                Cpu = hardware.CpuName,
                Threads = hardware.Threads,
                Avx2 = hardware.Avx2,
                TotalRamBytes = hardware.TotalRamBytes,
                FreeRamBytes = hardware.FreeRamBytes,
                Gpu = hardware.GpuName,
                DedicatedVramBytes = hardware.DedicatedVramBytes,
                FreeVramBytes = hardware.FreeVramBytes,
                DiscreteGpu = hardware.DiscreteGpu,
                FreeVramMeasured = hardware.FreeVramMeasured,
                BenchmarkGflops = Math.Round(assessment.Benchmark.Gflops, 3),
                BenchmarkMemoryGbps = Math.Round(assessment.Benchmark.MemoryGbps, 3),
                RanAt = DateTimeOffset.Now
            };
        }

        return config;
    }

    public static void EnsureSchema(SqliteConnection connection)
    {
        using var command = connection.CreateCommand();
        command.CommandText = """
            CREATE TABLE IF NOT EXISTS steam_games (
              app_id INTEGER PRIMARY KEY,
              title TEXT NOT NULL,
              install_path TEXT,
              launch_uri TEXT NOT NULL
            );
            CREATE TABLE IF NOT EXISTS apps (
              name TEXT NOT NULL,
              publisher TEXT,
              install_location TEXT,
              source TEXT NOT NULL
            );
            CREATE TABLE IF NOT EXISTS tools (
              name TEXT PRIMARY KEY,
              path TEXT NOT NULL,
              version TEXT
            );
            CREATE TABLE IF NOT EXISTS repos (
              path TEXT PRIMARY KEY,
              name TEXT NOT NULL
            );
            CREATE TABLE IF NOT EXISTS audio_devices (
              id TEXT PRIMARY KEY,
              name TEXT NOT NULL,
              kind TEXT NOT NULL,
              is_default INTEGER NOT NULL
            );
            CREATE TABLE IF NOT EXISTS displays (
              device_name TEXT PRIMARY KEY,
              width INTEGER NOT NULL,
              height INTEGER NOT NULL,
              x INTEGER NOT NULL,
              y INTEGER NOT NULL,
              is_primary INTEGER NOT NULL
            );
            CREATE TABLE IF NOT EXISTS scan_meta (
              key TEXT PRIMARY KEY,
              value TEXT NOT NULL
            );
            """;
        command.ExecuteNonQuery();
    }
}
