using System.Runtime.CompilerServices;
using Miri.Core;

namespace Miri.Home;

public static class Program
{
    internal static string MutexName => @"Local\Miri.House.SingleInstance" + MiriSettings.DevSuffix;
    internal static string QuitEventName => @"Local\Miri.House.Quit" + MiriSettings.DevSuffix;

    private static object? _lastRecorded;

    [STAThread]
    public static int Main(string[] args)
    {
        AppDomain.CurrentDomain.UnhandledException += (_, e) => OnCrash(e.ExceptionObject);
        try
        {
            if (args.Any(a => string.Equals(a, "--restore", StringComparison.OrdinalIgnoreCase)))
                return RunRestore();

            using var mutex = new Mutex(initiallyOwned: true, MutexName, out bool first);
            if (!first) return 0;
            try
            {
                var app = new HomeApp();
                app.Run();
                return 0;
            }
            finally
            {
                try { mutex.ReleaseMutex(); } catch { }
            }
        }
        catch (Exception ex)
        {
            OnCrash(ex);
            throw;
        }
    }

    private static int RunRestore()
    {
        try
        {
            using var ev = EventWaitHandle.OpenExisting(QuitEventName);
            ev.Set();
        }
        catch (WaitHandleCannotBeOpenedException) { }

        using var mutex = new Mutex(initiallyOwned: false, MutexName);
        bool acquired = false;
        try
        {
            acquired = mutex.WaitOne(TimeSpan.FromSeconds(10));
        }
        catch (AbandonedMutexException)
        {
            acquired = true;
        }

        try
        {
            return new Wallpaper(new WindowsDesktop(), Wallpaper.DefaultDir, Wallpaper.DefaultWindowsCopy).Restore() ? 0 : 1;
        }
        finally
        {
            if (acquired)
            {
                try { mutex.ReleaseMutex(); } catch { }
            }
        }
    }

    private static void OnCrash(object error)
    {
        if (ReferenceEquals(Interlocked.Exchange(ref _lastRecorded, error), error)) return;
        try { AppendCrashHistory(error); } catch { }
        try { new Wallpaper(new WindowsDesktop(), Wallpaper.DefaultDir, Wallpaper.DefaultWindowsCopy).Restore(); } catch { }
    }

    // Never inlined so a missing Miri.Core.dll fails inside the try above.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void AppendCrashHistory(object error)
    {
        var text = $"Miri.Home Windows {Environment.OSVersion.Version}{Environment.NewLine}{error}";
        Logs.CrashHistory.Write(LogFile.KeyOf(error?.ToString() ?? ""), text);
    }
}
