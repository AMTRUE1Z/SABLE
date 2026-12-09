using System.Windows;
using System.Windows.Threading;

namespace SableSetup;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        ShutdownMode = ShutdownMode.OnExplicitShutdown;

        var selfTest = e.Args.Any(arg => arg.Equals("--self-test", StringComparison.OrdinalIgnoreCase));
        if (!selfTest)
        {
            DispatcherUnhandledException += OnUnhandled;
        }

        if (selfTest)
        {
            var code = SelfTest.Run();
            Shutdown(code);
            return;
        }

        Window window = Services.SetupStore.IsComplete()
            ? new ShellWindow()
            : new MainWindow();
        MainWindow = window;
        window.Show();
        ShutdownMode = ShutdownMode.OnMainWindowClose;
    }

    static void OnUnhandled(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        try { Services.SetupStore.Log(e.Exception.ToString()); } catch { }
        MessageBox.Show(e.Exception.Message, "Sable Setup", MessageBoxButton.OK, MessageBoxImage.Error);
        e.Handled = true;
        Current.Shutdown(1);
    }
}
