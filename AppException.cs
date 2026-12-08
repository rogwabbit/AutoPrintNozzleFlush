namespace AutoPrintNozzleFlush;

/// <summary>Process exit codes returned to the command line.</summary>
internal enum ExitCode
{
    Success = 0,
    BadArguments = 1,
    SettingsFileError = 2,
    PrinterNotFound = 3,
    DocumentError = 4,
    PrintFailed = 5,
    PrinterSettingsInvalid = 6,
    PrinterOffline = 7,
    Unexpected = 99,
}

/// <summary>An error with a message that is safe and friendly enough to show to the user.</summary>
internal sealed class AppException : Exception
{
    public ExitCode Code { get; }

    public AppException(ExitCode code, string message, Exception? inner = null) : base(message, inner)
    {
        Code = code;
    }
}

internal static class Logger
{
    public static string LogPath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "AutoPrintNozzleFlush", "AutoPrintNozzleFlush.log");

    public static void Log(string message)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(LogPath)!);
            var info = new FileInfo(LogPath);
            if (info.Exists && info.Length > 1_000_000)
                File.Move(LogPath, LogPath + ".old", overwrite: true);
            File.AppendAllText(LogPath, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}  {message}{Environment.NewLine}");
        }
        catch
        {
            // Logging must never stop a print job.
        }
    }
}
