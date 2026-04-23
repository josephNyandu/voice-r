using Serilog;
using Serilog.Events;

namespace CtrlPModal;

/// <summary>
/// Façade de journalisation propulsée par Serilog.
/// Fichiers rotatifs journaliers dans %LocalAppData%\CtrlPModal\logs\
/// + sortie Debug (fenêtre Output de Visual Studio).
/// </summary>
internal static class AppLog
{
    private static string? _filePath;

    internal static string? FilePath => _filePath;

    internal static void Init()
    {
        var dir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "CtrlPModal",
            "logs");
        Directory.CreateDirectory(dir);
        _filePath = Path.Combine(dir, "app-.log");

        Log.Logger = new LoggerConfiguration()
#if DEBUG
            .MinimumLevel.Debug()
#else
            .MinimumLevel.Information()
#endif
            .WriteTo.File(
                path: Path.Combine(dir, "app-.log"),
                rollingInterval: RollingInterval.Day,
                retainedFileCountLimit: 30,
                outputTemplate: "[{Timestamp:HH:mm:ss.fff} {Level:u3}] {Message:lj}{NewLine}{Exception}",
                shared: true)
            .WriteTo.Debug(
                outputTemplate: "[{Timestamp:HH:mm:ss.fff} {Level:u3}] {Message:lj}{NewLine}{Exception}")
            .Enrich.WithProperty("App", "CtrlPModal")
            .CreateLogger();

        Log.Information("========== session ==========");
        Log.Information("OS : {OS}", Environment.OSVersion);
        Log.Information("Runtime : {Runtime}", Environment.Version);
        Log.Information("==============================");
    }

    internal static void Debug(string message) =>
        Log.Debug(message);

    internal static void Debug(string template, params object[] args) =>
        Log.Debug(template, args);

    internal static void Info(string message) =>
        Log.Information(message);

    internal static void Info(string template, params object[] args) =>
        Log.Information(template, args);

    internal static void Warn(string message, Exception? ex = null)
    {
        if (ex != null)
            Log.Warning(ex, message);
        else
            Log.Warning(message);
    }

    internal static void Error(string message, Exception? ex = null)
    {
        if (ex != null)
            Log.Error(ex, message);
        else
            Log.Error(message);
    }

    internal static void CloseAndFlush() =>
        Log.CloseAndFlush();
}
