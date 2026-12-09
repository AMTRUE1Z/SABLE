using System.Diagnostics;
using System.IO.Compression;

var pid = ArgInt("--pid");
var zip = Arg("--zip");
var dir = Arg("--dir");
var exe = Arg("--exe") ?? "Sable.exe";
var log = Path.Combine(Path.GetTempPath(), "sable-updater.log");

try
{
    if (string.IsNullOrWhiteSpace(zip) || string.IsNullOrWhiteSpace(dir) || !File.Exists(zip))
        throw new InvalidOperationException("Updater needs --zip and --dir.");

    Log(log, $"waiting for {pid}");
    if (pid > 0)
    {
        try
        {
            using var process = Process.GetProcessById(pid);
            if (!process.WaitForExit(60000))
                throw new InvalidOperationException("Sable did not exit.");
        }
        catch (ArgumentException)
        {
            // Already gone.
        }
    }

    Thread.Sleep(400);
    Directory.CreateDirectory(dir);
    Log(log, $"extracting {zip} -> {dir}");
    ZipFile.ExtractToDirectory(zip, dir, overwriteFiles: true);
    var launch = Path.Combine(dir, exe);
    Log(log, "starting " + launch);
    Process.Start(new ProcessStartInfo(launch) { UseShellExecute = true, WorkingDirectory = dir });
    try { File.Delete(zip); } catch { /* next launch can remove it */ }
    return 0;
}
catch (Exception ex)
{
    Log(log, ex.ToString());
    return 1;
}

static string? Arg(string name)
{
    var args = Environment.GetCommandLineArgs();
    for (var i = 0; i < args.Length - 1; i++)
    {
        if (args[i].Equals(name, StringComparison.OrdinalIgnoreCase))
            return args[i + 1];
    }

    return null;
}

static int ArgInt(string name) => int.TryParse(Arg(name), out var value) ? value : 0;

static void Log(string path, string line)
{
    try { File.AppendAllText(path, DateTimeOffset.Now.ToString("O") + "  " + line + Environment.NewLine); }
    catch { /* updater must still exit */ }
}
