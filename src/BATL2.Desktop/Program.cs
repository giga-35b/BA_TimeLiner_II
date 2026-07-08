using Avalonia;
using System;
using System.IO;
using System.Threading.Tasks;
using BATL2.Desktop.Services;

namespace BATL2.Desktop;

sealed class Program
{
    // Initialization code. Don't use any Avalonia, third-party APIs or any
    // SynchronizationContext-reliant code before AppMain is called: things aren't initialized
    // yet and stuff might break.
    [STAThread]
    public static void Main(string[] args)
    {
        Environment.CurrentDirectory = WorkspacePaths.Root;
        DiagnosticLog.Initialize();
        AppDomain.CurrentDomain.UnhandledException += (_, eventArgs) =>
        {
            var exception = eventArgs.ExceptionObject as Exception ?? new Exception(eventArgs.ExceptionObject?.ToString());
            DiagnosticLog.WriteException("AppDomain.UnhandledException", exception);
            WriteCrashLog(exception);
        };
        TaskScheduler.UnobservedTaskException += (_, eventArgs) =>
        {
            DiagnosticLog.WriteException("TaskScheduler.UnobservedTaskException", eventArgs.Exception);
            WriteCrashLog(eventArgs.Exception);
        };

        try
        {
            BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        }
        catch (Exception ex)
        {
            DiagnosticLog.WriteException("Main", ex);
            WriteCrashLog(ex);
            throw;
        }
    }

    private static void WriteCrashLog(Exception exception)
    {
        try
        {
            var path = Path.Combine(AppContext.BaseDirectory, "BATL2-crash.log");
            File.AppendAllText(path, $"[{DateTimeOffset.Now:O}]\n{exception}\n\n");
        }
        catch
        {
            // Crash reporting must never hide or replace the original exception.
        }
    }

    // Avalonia configuration, don't remove; also used by visual designer.
    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
#if DEBUG
            .WithDeveloperTools()
#endif
            .WithInterFont()
            .LogToTrace();
}
