using System.IO;
using System.Runtime.CompilerServices;

namespace Miri.App;

/// <summary>
/// Entry point (instead of WPF's generated Main) so a crash before App.OnStartup, which happens on some
/// PCs, still leaves its reason in %LOCALAPPDATA%\Miri-crash.log for the installer to show.
/// </summary>
public static class Program
{
    [STAThread]
    public static void Main()
    {
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Record(e.ExceptionObject);
        try
        {
            var app = new App();
            app.InitializeComponent();
            app.Run();
        }
        catch (Exception ex)
        {
            Record(ex);
            throw;
        }
    }

    private static object? _lastRecorded;

    /// <summary>
    /// Miri-crash.log holds the last crash (the installer shows it); crash-history.log keeps every crash.
    /// The same exception is recorded once, though Main's catch and UnhandledException both see it.
    /// </summary>
    private static void Record(object error)
    {
        if (ReferenceEquals(Interlocked.Exchange(ref _lastRecorded, error), error)) return;
        try
        {
            File.WriteAllText(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Miri-crash.log"),
                $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} Windows {Environment.OSVersion.Version}{Environment.NewLine}{error}");
        }
        catch { }
        try { AppendCrashHistory(error); }
        catch { }
    }

    /// <summary>
    /// Kept out of Record and never inlined: if Miri.Core.dll can't load, only this call fails (inside a try),
    /// and Miri-crash.log above is still written with the real exception.
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void AppendCrashHistory(object error)
    {
        var text = $"Windows {Environment.OSVersion.Version}{Environment.NewLine}{error}";
        Miri.Core.Logs.CrashHistory.Write(Miri.Core.LogFile.KeyOf(error?.ToString() ?? ""), text);
    }
}
