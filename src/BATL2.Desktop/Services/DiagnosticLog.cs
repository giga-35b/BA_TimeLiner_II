using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using BATL2.Core.Domain;

namespace BATL2.Desktop.Services;

public static class DiagnosticLog
{
    private static readonly object SyncRoot = new();
    private static readonly string RunId = Guid.NewGuid().ToString("N")[..8];
    private static readonly string LogDirectory = ResolveLogDirectory();

    public static string CurrentLogPath { get; } = Path.Combine(
        LogDirectory,
        $"BATL2-{DateTime.Now:yyyyMMdd}.log");

    public static void Initialize()
    {
        Write("Application starting");
        Write($"Version={BatLAppVersion.Current}; OS={RuntimeInformation.OSDescription}; " +
              $"Architecture={RuntimeInformation.ProcessArchitecture}; Framework={RuntimeInformation.FrameworkDescription}");
        Write($"BaseDirectory={AppContext.BaseDirectory}; WorkspaceRoot={WorkspacePaths.Root}; " +
              $"CurrentDirectory={Environment.CurrentDirectory}");
    }

    public static IDisposable Begin(string operation, string? details = null)
    {
        Write($"BEGIN {operation}{FormatDetails(details)}");
        return new OperationScope(operation);
    }

    public static void WriteUserAction(string action, string? details = null) =>
        Write($"USER {action}{FormatDetails(details)}");

    public static void Write(string message)
    {
        try
        {
            var line = $"[{DateTimeOffset.Now:O}] [run:{RunId}] [thread:{Environment.CurrentManagedThreadId}] {message}{Environment.NewLine}";
            lock (SyncRoot)
            {
                Directory.CreateDirectory(LogDirectory);
                File.AppendAllText(CurrentLogPath, line);
            }
        }
        catch
        {
            // Diagnostics must never interfere with normal application work.
        }
    }

    public static void WriteException(string context, Exception exception) =>
        Write($"EXCEPTION {context}: {exception}");

    private static string ResolveLogDirectory()
    {
        var portableDirectory = Path.Combine(WorkspacePaths.Root, "logs");
        try
        {
            Directory.CreateDirectory(portableDirectory);
            var probe = Path.Combine(portableDirectory, $".write-test-{Environment.ProcessId}");
            File.WriteAllText(probe, string.Empty);
            File.Delete(probe);
            return portableDirectory;
        }
        catch
        {
            return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "BATL2",
                "logs");
        }
    }

    private static string FormatDetails(string? details) =>
        string.IsNullOrWhiteSpace(details) ? string.Empty : $" | {details}";

    private sealed class OperationScope(string operation) : IDisposable
    {
        private readonly Stopwatch _stopwatch = Stopwatch.StartNew();
        private int _disposed;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 0)
            {
                Write($"END {operation} | elapsed={_stopwatch.Elapsed.TotalMilliseconds:0.###}ms");
            }
        }
    }
}
