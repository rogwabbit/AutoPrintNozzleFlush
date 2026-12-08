using System.Diagnostics;
using System.Security.Principal;
using System.Text;
using System.Xml.Linq;

namespace AutoPrintNozzleFlush;

internal sealed record ScheduleSpec(bool Weekly, int Interval, DayOfWeek[] Days, TimeSpan Time);

/// <summary>Creates and removes Windows Task Scheduler tasks through schtasks.exe.</summary>
internal static class TaskSchedulerHelper
{
    public const string TaskFolder = "AutoPrintNozzleFlush";

    public static string FullTaskName(string name) => $@"{TaskFolder}\{name}";

    public static string? ValidateTaskName(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return "Enter a name for the scheduled task.";
        if (name.IndexOfAny(['\\', '/', ':', '*', '?', '"', '<', '>', '|']) >= 0)
            return "The task name cannot contain any of these characters:  \\ / : * ? \" < > |";
        return null;
    }

    public static void CreateOrUpdate(string name, string exePath, string settingsPath, ScheduleSpec spec)
    {
        XNamespace ns = "http://schemas.microsoft.com/windows/2004/02/mit/task";

        XElement schedule = spec.Weekly
            ? new XElement(ns + "ScheduleByWeek",
                new XElement(ns + "DaysOfWeek", spec.Days.Distinct().OrderBy(d => d).Select(d => new XElement(ns + d.ToString()))),
                new XElement(ns + "WeeksInterval", spec.Interval))
            : new XElement(ns + "ScheduleByDay", new XElement(ns + "DaysInterval", spec.Interval));

        DateTime start = DateTime.Today + spec.Time;
        string user = WindowsIdentity.GetCurrent().Name;

        var task = new XElement(ns + "Task", new XAttribute("version", "1.2"),
            new XElement(ns + "RegistrationInfo",
                new XElement(ns + "Description", $"Prints a nozzle flush page using the settings in {settingsPath}")),
            new XElement(ns + "Triggers",
                new XElement(ns + "CalendarTrigger",
                    new XElement(ns + "StartBoundary", start.ToString("yyyy-MM-dd'T'HH:mm:ss")),
                    new XElement(ns + "Enabled", "true"),
                    schedule)),
            new XElement(ns + "Principals",
                new XElement(ns + "Principal", new XAttribute("id", "Author"),
                    new XElement(ns + "UserId", user),
                    new XElement(ns + "LogonType", "InteractiveToken"),
                    new XElement(ns + "RunLevel", "LeastPrivilege"))),
            new XElement(ns + "Settings",
                new XElement(ns + "MultipleInstancesPolicy", "IgnoreNew"),
                new XElement(ns + "DisallowStartIfOnBatteries", "false"),
                new XElement(ns + "StopIfGoingOnBatteries", "false"),
                // Run as soon as possible if the PC was off at the scheduled time.
                new XElement(ns + "StartWhenAvailable", "true"),
                new XElement(ns + "Enabled", "true"),
                new XElement(ns + "ExecutionTimeLimit", "PT1H")),
            new XElement(ns + "Actions", new XAttribute("Context", "Author"),
                new XElement(ns + "Exec",
                    new XElement(ns + "Command", exePath),
                    new XElement(ns + "Arguments", $"-settings=\"{settingsPath}\""))));

        string xmlPath = Path.Combine(Path.GetTempPath(), $"apnf-task-{Guid.NewGuid():N}.xml");
        try
        {
            File.WriteAllText(xmlPath, "<?xml version=\"1.0\" encoding=\"UTF-16\"?>\r\n" + task, Encoding.Unicode);
            Run("/Create", "/TN", FullTaskName(name), "/XML", xmlPath, "/F");
        }
        finally
        {
            try { File.Delete(xmlPath); } catch { /* best effort */ }
        }
    }

    public static bool Exists(string name)
    {
        try
        {
            Run("/Query", "/TN", FullTaskName(name));
            return true;
        }
        catch (AppException)
        {
            return false;
        }
    }

    public static void Delete(string name) => Run("/Delete", "/TN", FullTaskName(name), "/F");

    private static void Run(params string[] args)
    {
        var psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "schtasks.exe"))
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (string arg in args) psi.ArgumentList.Add(arg);

        try
        {
            using Process process = Process.Start(psi)!;
            Task<string> stdout = process.StandardOutput.ReadToEndAsync();
            string stderr = process.StandardError.ReadToEnd();
            process.WaitForExit();
            if (process.ExitCode != 0)
            {
                string detail = string.IsNullOrWhiteSpace(stderr) ? stdout.Result : stderr;
                throw new AppException(ExitCode.Unexpected, $"Windows Task Scheduler reported a problem:\n{detail.Trim()}");
            }
        }
        catch (Exception ex) when (ex is not AppException)
        {
            throw new AppException(ExitCode.Unexpected, $"Windows Task Scheduler could not be started: {ex.Message}", ex);
        }
    }
}
