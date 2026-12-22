using System.IO;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Axola.Services;

namespace Axola;

public partial class App : Application
{
    private static readonly object LogLock = new();

    public static string DataFolder
    {
        get
        {
            // Test runs can set AXOLA_DATA_DIR to keep their settings and log separate.
            var custom = Environment.GetEnvironmentVariable("AXOLA_DATA_DIR");
            if (!string.IsNullOrWhiteSpace(custom)) return custom;
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AXOLA");
        }
    }
    public static string VersionText => "1.0.0";

    public static void Log(string message)
    {
        try
        {
            lock (LogLock)
            {
                Directory.CreateDirectory(DataFolder);
                File.AppendAllText(Path.Combine(DataFolder, "axola.log"), $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {message}{Environment.NewLine}");
            }
        }
        catch
        {
            // Logging must never break playback.
        }
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += (_, args) => Log("Unhandled: " + args.ExceptionObject);
        Log("AXOLA " + VersionText + " starting. Args: " + string.Join(" | ", e.Args));
        // Software rendering keeps idle memory low and avoids GPU driver flicker while resizing.
        RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly;
        Log("Renderer: software.");

        var settings = new SettingsService();
        settings.Load();
        ThemeManager.Apply(settings.Settings.Theme, settings.Settings.Accent);

        var window = new MainWindow(settings, e.Args);
        MainWindow = window;
        window.Show();
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        Log("UI exception: " + e.Exception);
        e.Handled = true;
        MessageBox.Show(
            "AXOLA hit an unexpected error.\n\n" + e.Exception.Message + "\n\nDetails were written to:\n" + Path.Combine(DataFolder, "axola.log"),
            "AXOLA Media Player",
            MessageBoxButton.OK,
            MessageBoxImage.Warning);
    }
}
