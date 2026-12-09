using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Windows;

namespace Sable.Setup;

static class Program
{
    [STAThread]
    static void Main()
    {
        var appDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Sable", "app");
        var beside = Path.Combine(AppContext.BaseDirectory, "Sable-win-x64.zip");
        try
        {
            Directory.CreateDirectory(appDir);
            if (!File.Exists(beside))
            {
                MessageBox.Show(
                    "Place Sable-win-x64.zip next to Sable-Setup.exe, then run setup again.",
                    "Sable Setup");
                return;
            }

            ZipFile.ExtractToDirectory(beside, appDir, overwriteFiles: true);
            var launch = Path.Combine(appDir, "Sable.exe");
            if (!File.Exists(launch))
                throw new FileNotFoundException("The package does not contain Sable.exe.", launch);

            Process.Start(new ProcessStartInfo(launch) { UseShellExecute = true, WorkingDirectory = appDir });
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Sable Setup");
        }
    }
}
