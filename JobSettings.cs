using System.Text.Json;
using System.Text.Json.Serialization;

namespace AutoPrintNozzleFlush;

internal enum ScaleMode
{
    FitToPage,
    FillPage,
    ActualSize,
}

/// <summary>The contents of a .apnf settings file.</summary>
internal sealed class JobSettings
{
    public const string FileExtension = ".apnf";
    public const string FileFilter = "AutoPrintNozzleFlush settings (*.apnf)|*.apnf|All files (*.*)|*.*";

    public int FormatVersion { get; set; } = 1;
    public string PrinterName { get; set; } = "";

    /// <summary>The complete DEVMODE (public part + driver private data), base64 encoded.</summary>
    public string DevModeBase64 { get; set; } = "";

    public string DocumentPath { get; set; } = "";
    public ScaleMode ScaleMode { get; set; } = ScaleMode.FitToPage;
    public bool AutoRotate { get; set; } = true;
    public bool SkipIfPrinterOffline { get; set; }
    public string JobName { get; set; } = "AutoPrintNozzleFlush";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public byte[]? GetDevMode()
    {
        if (string.IsNullOrWhiteSpace(DevModeBase64)) return null;
        try { return Convert.FromBase64String(DevModeBase64); }
        catch (FormatException) { return null; }
    }

    public void Save(string path)
    {
        try
        {
            File.WriteAllText(path, JsonSerializer.Serialize(this, JsonOptions));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new AppException(ExitCode.SettingsFileError,
                $"The settings file could not be saved to:\n{path}\n\n{ex.Message}", ex);
        }
    }

    public static JobSettings Load(string path)
    {
        if (!File.Exists(path))
            throw new AppException(ExitCode.SettingsFileError,
                $"The settings file was not found:\n{path}\n\nCheck the path, or open the app without arguments to create a settings file.");

        string text;
        try
        {
            text = File.ReadAllText(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new AppException(ExitCode.SettingsFileError,
                $"The settings file could not be read:\n{path}\n\n{ex.Message}", ex);
        }

        try
        {
            return JsonSerializer.Deserialize<JobSettings>(text, JsonOptions)
                   ?? throw new JsonException("The file is empty.");
        }
        catch (JsonException ex)
        {
            throw new AppException(ExitCode.SettingsFileError,
                $"This does not look like a valid AutoPrintNozzleFlush settings file:\n{path}\n\nRe-create it by opening the app and saving the settings again.", ex);
        }
    }
}
