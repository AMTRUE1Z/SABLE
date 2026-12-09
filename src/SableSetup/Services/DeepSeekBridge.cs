using System.Diagnostics;
using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using SableSetup.Models;

namespace SableSetup.Services;

/// <summary>
/// Installs and runs iamdurant/deepseek2api as a local OpenAI v1 server.
/// The Go toolchain and bridge sources are downloaded into the Sable profile
/// the first time the main window opens.
/// </summary>
sealed class DeepSeekBridge : IDisposable
{
    const string GoVersion = "go1.27.5";
    const string SourceZip = "https://codeload.github.com/iamdurant/deepseek2api/zip/refs/heads/master";

    static readonly HttpClient Http = new() { Timeout = TimeSpan.FromMinutes(10) };

    readonly SemaphoreSlim _mutex = new(1, 1);
    Process? _process;
    string _fingerprint = "";
    bool _stopping;

    public string Status { get; private set; } = "DeepSeek bridge has not started.";
    public event Action<string>? StatusChanged;

    public string ExePath => Path.Combine(SetupStore.Root, "bin", "deepseek2api.exe");

    public async Task EnsureAsync(ModelsConfig models)
    {
        if (_stopping)
            return;

        await _mutex.WaitAsync();
        try
        {
            Report("Preparing the DeepSeek bridge…");
            await Task.Run(Install);
            if (_stopping)
                return;

            if (string.IsNullOrWhiteSpace(models.DeepSeekWebToken))
            {
                StopProcess();
                Report("Bridge is installed. Paste a chat.deepseek.com token to start it.");
                return;
            }

            var fingerprint = Fingerprint(models);
            if (fingerprint == _fingerprint && IsHealthy(models))
            {
                Report($"Bridge running at {models.Chat.ResolveBaseUrl(models).Replace("/v1", "")}");
                return;
            }

            StopProcess();
            StartProcess(models);
            if (!await WaitUntilHealthy(models))
                throw new InvalidOperationException("The bridge did not answer on its local port.");

            if (_stopping)
                return;
            _fingerprint = fingerprint;
            Report($"Bridge running at http://127.0.0.1:{models.WebPort}/v1");
        }
        catch (Exception ex)
        {
            SetupStore.Log("deepseek bridge: " + ex.Message);
            Report("Bridge could not start. " + ex.Message);
        }
        finally
        {
            _mutex.Release();
        }
    }

    public void Stop()
    {
        _stopping = true;
        StopProcess();
    }

    public void Dispose() => Stop();

    void Install()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(ExePath)!);
        if (File.Exists(ExePath))
            return;

        var runtime = Path.Combine(SetupStore.Root, "runtimes");
        Directory.CreateDirectory(runtime);
        var goExe = Path.Combine(runtime, "go", "bin", "go.exe");
        if (!File.Exists(goExe))
        {
            Report("Downloading the Go toolchain…");
            var zip = Path.Combine(runtime, GoVersion + ".zip");
            Download($"https://go.dev/dl/{GoVersion}.windows-amd64.zip", zip);
            Report("Unpacking the Go toolchain…");
            if (Directory.Exists(Path.Combine(runtime, "go")))
                Directory.Delete(Path.Combine(runtime, "go"), recursive: true);
            ZipFile.ExtractToDirectory(zip, runtime);
        }

        Report("Downloading the DeepSeek bridge…");
        var sourceZip = Path.Combine(runtime, "deepseek2api-src.zip");
        Download(SourceZip, sourceZip);
        var sourceParent = Path.Combine(runtime, "src");
        if (Directory.Exists(sourceParent))
            Directory.Delete(sourceParent, recursive: true);
        Directory.CreateDirectory(sourceParent);
        ZipFile.ExtractToDirectory(sourceZip, sourceParent);
        var module = Directory.GetDirectories(sourceParent).FirstOrDefault(dir => File.Exists(Path.Combine(dir, "go.mod")))
            ?? throw new InvalidOperationException("The bridge download did not include a Go module.");

        Report("Building the DeepSeek bridge…");
        var logPath = Path.Combine(SetupStore.LogsPath, "deepseek-build.log");
        Directory.CreateDirectory(SetupStore.LogsPath);
        var psi = new ProcessStartInfo(goExe, $"build -o \"{ExePath}\" .")
        {
            WorkingDirectory = module,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        psi.Environment["GOROOT"] = Path.Combine(runtime, "go");
        psi.Environment["GOPATH"] = Path.Combine(runtime, "gopath");
        psi.Environment["GOCACHE"] = Path.Combine(runtime, "gocache");
        psi.Environment["GOTOOLCHAIN"] = "local";
        psi.Environment["CGO_ENABLED"] = "0";
        psi.Environment["GO111MODULE"] = "on";
        psi.Environment["PATH"] = Path.Combine(runtime, "go", "bin") + Path.PathSeparator + Environment.GetEnvironmentVariable("PATH");

        using var build = Process.Start(psi) ?? throw new InvalidOperationException("Go could not start.");
        var stdout = build.StandardOutput.ReadToEndAsync();
        var stderr = build.StandardError.ReadToEndAsync();
        if (!build.WaitForExit(180000))
        {
            try { build.Kill(entireProcessTree: true); } catch { /* build is stuck */ }
            throw new InvalidOperationException("Building the bridge took too long.");
        }

        var output = stdout.GetAwaiter().GetResult() + stderr.GetAwaiter().GetResult();
        File.WriteAllText(logPath, output);
        if (build.ExitCode != 0 || !File.Exists(ExePath))
            throw new InvalidOperationException("The bridge build failed. Details are in logs\\deepseek-build.log.");
    }

    void StartProcess(ModelsConfig models)
    {
        var logPath = Path.Combine(SetupStore.LogsPath, "deepseek-bridge.log");
        Directory.CreateDirectory(SetupStore.LogsPath);
        var psi = new ProcessStartInfo(ExePath)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = Path.GetDirectoryName(ExePath)!,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        psi.Environment["PORT"] = models.WebPort.ToString();
        psi.Environment["PROXY_API_KEY"] = models.LocalProxyKey;
        psi.Environment["DEEPSEEK_TOKEN"] = models.DeepSeekWebToken.Trim();
        psi.Environment["DEEPSEEK_BASE_URL"] = "https://chat.deepseek.com";
        psi.Environment["DEFAULT_MODEL"] = "deepseek-chat";

        _process = Process.Start(psi) ?? throw new InvalidOperationException("The bridge process did not start.");
        _process.OutputDataReceived += (_, e) => AppendLog(logPath, e.Data);
        _process.ErrorDataReceived += (_, e) => AppendLog(logPath, e.Data);
        _process.BeginOutputReadLine();
        _process.BeginErrorReadLine();
    }

    void StopProcess()
    {
        var process = _process;
        _process = null;
        _fingerprint = "";
        if (process == null)
            return;
        try
        {
            if (!process.HasExited)
                process.Kill(entireProcessTree: true);
        }
        catch
        {
            // Already gone.
        }
        finally
        {
            process.Dispose();
        }
    }

    async Task<bool> WaitUntilHealthy(ModelsConfig models)
    {
        for (var i = 0; i < 20 && !_stopping; i++)
        {
            if (await Task.Run(() => IsHealthy(models)))
                return true;
            if (_process is { HasExited: true })
                return false;
            await Task.Delay(300);
        }

        return await Task.Run(() => IsHealthy(models));
    }

    bool IsHealthy(ModelsConfig models)
    {
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(2) };
            using var request = new HttpRequestMessage(HttpMethod.Get, $"http://127.0.0.1:{models.WebPort}/v1/models");
            request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", models.LocalProxyKey);
            using var response = http.Send(request);
            return response.IsSuccessStatusCode;
        }
        catch
        {
            return false;
        }
    }

    static string Fingerprint(ModelsConfig models)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(models.DeepSeekWebToken.Trim() + "|" + models.LocalProxyKey + "|" + models.WebPort));
        return Convert.ToHexString(bytes);
    }

    static void Download(string url, string destination)
    {
        using var response = Http.GetAsync(url).GetAwaiter().GetResult();
        response.EnsureSuccessStatusCode();
        using var stream = response.Content.ReadAsStream();
        using var file = File.Create(destination);
        stream.CopyTo(file);
    }

    static void AppendLog(string path, string? line)
    {
        if (string.IsNullOrEmpty(line))
            return;
        try
        {
            File.AppendAllText(path, line + Environment.NewLine);
        }
        catch
        {
            // Logging must not stop the bridge.
        }
    }

    void Report(string status)
    {
        Status = status;
        StatusChanged?.Invoke(status);
    }
}
