using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using Avalonia.Threading;

namespace BATL2.Desktop.Services;

/// <summary>
/// Records UI-thread stalls without adding periodic noise to the normal log.
/// A pending dispatcher ping older than five seconds means the UI thread is
/// blocked in layout, rendering, a synchronous handler, or the platform backend.
/// </summary>
public static class UiResponsivenessMonitor
{
    private static readonly TimeSpan ProbeInterval = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan StallThreshold = TimeSpan.FromSeconds(5);
    private static Timer? _timer;
    private static long _lastAcknowledgedTimestamp;
    private static int _pingPending;
    private static int _stallReported;
    private static int _hangDumpStarted;

    public static void Start()
    {
        _lastAcknowledgedTimestamp = Stopwatch.GetTimestamp();
        _timer ??= new Timer(
            static _ => Probe(),
            null,
            ProbeInterval,
            ProbeInterval);
        DiagnosticLog.Write("UI responsiveness monitor started");
    }

    public static void Stop()
    {
        Interlocked.Exchange(ref _timer, null)?.Dispose();
    }

    private static void Probe()
    {
        var elapsed = Stopwatch.GetElapsedTime(Volatile.Read(ref _lastAcknowledgedTimestamp));
        if (Volatile.Read(ref _pingPending) != 0 &&
            elapsed >= StallThreshold &&
            Interlocked.CompareExchange(ref _stallReported, 1, 0) == 0)
        {
            DiagnosticLog.Write(
                $"UI STALL detected | dispatcher ping unacknowledged for {elapsed.TotalSeconds:0.###}s");
            if (Interlocked.CompareExchange(ref _hangDumpStarted, 1, 0) == 0)
            {
                ThreadPool.QueueUserWorkItem(static _ => CaptureHangDump());
            }
        }

        if (Interlocked.CompareExchange(ref _pingPending, 1, 0) != 0)
        {
            return;
        }

        Dispatcher.UIThread.Post(
            static () =>
            {
                var now = Stopwatch.GetTimestamp();
                var stalledFor = Stopwatch.GetElapsedTime(
                    Volatile.Read(ref _lastAcknowledgedTimestamp),
                    now);
                Volatile.Write(ref _lastAcknowledgedTimestamp, now);
                Volatile.Write(ref _pingPending, 0);
                if (Interlocked.Exchange(ref _stallReported, 0) != 0)
                {
                    DiagnosticLog.Write(
                        $"UI STALL recovered | dispatcher resumed after {stalledFor.TotalSeconds:0.###}s");
                }
            },
            DispatcherPriority.Background);
    }

    private static void CaptureHangDump()
    {
        try
        {
            var createDumpPath = Path.Combine(AppContext.BaseDirectory, "createdump.exe");
            if (!File.Exists(createDumpPath))
            {
                DiagnosticLog.Write($"UI STALL dump skipped | createdump not found: {createDumpPath}");
                return;
            }

            var logDirectory = Path.GetDirectoryName(DiagnosticLog.CurrentLogPath) ?? AppContext.BaseDirectory;
            Directory.CreateDirectory(logDirectory);
            var dumpPath = Path.Combine(
                logDirectory,
                $"BATL2-hang-{DateTime.Now:yyyyMMdd-HHmmss}-p{Environment.ProcessId}.dmp");
            var dumpToolLogPath = Path.ChangeExtension(dumpPath, ".createdump.log");
            var startInfo = new ProcessStartInfo(createDumpPath)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                WorkingDirectory = AppContext.BaseDirectory
            };
            startInfo.ArgumentList.Add("--triage");
            startInfo.ArgumentList.Add("--name");
            startInfo.ArgumentList.Add(dumpPath);
            startInfo.ArgumentList.Add("--logtofile");
            startInfo.ArgumentList.Add(dumpToolLogPath);
            DiagnosticLog.Write($"UI STALL dump starting | path={dumpPath}");
            using var process = Process.Start(startInfo);
            if (process is null)
            {
                DiagnosticLog.Write("UI STALL dump failed | createdump process did not start");
                return;
            }

            if (!process.WaitForExit(60_000))
            {
                DiagnosticLog.Write("UI STALL dump timed out after 60s");
                return;
            }

            var size = File.Exists(dumpPath) ? new FileInfo(dumpPath).Length : 0;
            DiagnosticLog.Write(
                $"UI STALL dump completed | exitCode={process.ExitCode}; bytes={size}; path={dumpPath}");
        }
        catch (Exception exception)
        {
            DiagnosticLog.WriteException("UI STALL dump", exception);
        }
    }
}
