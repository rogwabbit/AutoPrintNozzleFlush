namespace AutoPrintNozzleFlush;

internal static class Program
{
    private const string Usage = """
        AutoPrintNozzleFlush - prints a file with saved printer driver settings.

        Usage:
          AutoPrintNozzleFlush.exe                          Open the app to create a settings file
          AutoPrintNozzleFlush.exe "C:\Flush.apnf"          Open a settings file in the app
          AutoPrintNozzleFlush.exe -settings="C:\Flush.apnf" Print using a settings file

        Options:
          -settings=<file>   Settings file (.apnf) created in the app. Prints immediately.
          -output=<file>     Print to this file instead of the printer port
                             (useful for testing with "Microsoft Print to PDF").
          -testpage=<file>   Create a nozzle flush picture (PNG, Letter size) and exit.
          -help              Show this help.

        Exit codes:
          0  Printed successfully          4  File to print missing or unsupported
          1  Bad command line arguments    5  Printing failed
          2  Settings file missing/invalid 6  Saved printer driver settings are invalid
          3  Printer not found             7  Printer offline (when "skip if offline" is on)
                                           99 Unexpected error

        Tip: this is a windowed app, so an interactive prompt does not wait for it.
        To wait and read the exit code use:
          cmd:         start /wait "" AutoPrintNozzleFlush.exe -settings="C:\Flush.apnf"
          PowerShell:  (Start-Process AutoPrintNozzleFlush.exe '-settings="C:\Flush.apnf"' -Wait -PassThru).ExitCode
        Batch files and Task Scheduler wait automatically.
        """;

    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length == 0) return RunGui(null);

        // A single bare path opens that settings file in the GUI.
        if (args.Length == 1 && !args[0].StartsWith('-') && !args[0].StartsWith('/'))
            return RunGui(args[0].Trim('"'));

        return RunCommandLine(args);
    }

    private static int RunGui(string? settingsFile)
    {
        ApplicationConfiguration.Initialize();
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) =>
        {
            Logger.Log("GUI error: " + e.Exception);
            MessageBox.Show(
                e.Exception is AppException ? e.Exception.Message : "Something unexpected went wrong:\n\n" + e.Exception.Message,
                "AutoPrintNozzleFlush", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        };
        Application.Run(new MainForm(settingsFile));
        return (int)ExitCode.Success;
    }

    private static int RunCommandLine(string[] args)
    {
        // Show output in the console we were started from (if any).
        NativeMethods.AttachConsole(NativeMethods.ATTACH_PARENT_PROCESS);

        try
        {
            string? settingsFile = null, outputFile = null, testPage = null;
            bool help = false;

            for (int i = 0; i < args.Length; i++)
            {
                string arg = args[i];
                if (!arg.StartsWith('-') && !arg.StartsWith('/'))
                    throw new AppException(ExitCode.BadArguments, $"Unexpected argument: {arg}");

                string key = arg.TrimStart('-', '/');
                string? value = null;
                int eq = key.IndexOf('=');
                if (eq >= 0)
                {
                    value = key[(eq + 1)..].Trim('"');
                    key = key[..eq];
                }

                switch (key.ToLowerInvariant())
                {
                    case "help" or "h" or "?":
                        help = true;
                        break;
                    case "settings":
                        settingsFile = RequireValue(key, value, args, ref i);
                        break;
                    case "output":
                        outputFile = RequireValue(key, value, args, ref i);
                        break;
                    case "testpage":
                        testPage = RequireValue(key, value, args, ref i);
                        break;
                    default:
                        throw new AppException(ExitCode.BadArguments, $"Unknown option: {arg}");
                }
            }

            if (help)
            {
                Console.WriteLine();
                Console.WriteLine(Usage);
                return (int)ExitCode.Success;
            }

            if (testPage != null)
            {
                NozzleTestPattern.Create(Path.GetFullPath(testPage), PaperChoice.All[0], InkCoverage.Normal);
                Say($"Created nozzle flush picture: {Path.GetFullPath(testPage)}");
                if (settingsFile == null) return (int)ExitCode.Success;
            }

            if (settingsFile == null)
                throw new AppException(ExitCode.BadArguments, "No settings file was given. Use -settings=\"C:\\path\\file.apnf\".");

            string fullPath = Path.GetFullPath(settingsFile);
            JobSettings settings = JobSettings.Load(fullPath);
            Say($"Printing \"{settings.DocumentPath}\" to \"{settings.PrinterName}\" using {fullPath}");
            int pages = PrintEngine.Print(settings, Path.GetDirectoryName(fullPath), outputFile, Say);
            Say($"Done. {pages} page(s) sent to \"{settings.PrinterName}\".");
            return (int)ExitCode.Success;
        }
        catch (AppException ex)
        {
            Say("ERROR: " + ex.Message);
            if (ex.Code == ExitCode.BadArguments) Say("Run AutoPrintNozzleFlush.exe -help to see the available options.");
            if (ex.InnerException != null) Logger.Log("Detail: " + ex.InnerException);
            Say($"Exit code {(int)ex.Code} ({ex.Code}).");
            return (int)ex.Code;
        }
        catch (Exception ex)
        {
            Say("ERROR: Something unexpected went wrong: " + ex.Message);
            Logger.Log("Detail: " + ex);
            Say($"Exit code {(int)ExitCode.Unexpected}. Details are in {Logger.LogPath}");
            return (int)ExitCode.Unexpected;
        }
    }

    private static string RequireValue(string key, string? value, string[] args, ref int i)
    {
        if (value == null && i + 1 < args.Length && !args[i + 1].StartsWith('-'))
            value = args[++i].Trim('"');
        if (string.IsNullOrWhiteSpace(value))
            throw new AppException(ExitCode.BadArguments, $"The -{key} option needs a file path, for example -{key}=\"C:\\path\\file\".");
        return value;
    }

    private static void Say(string message)
    {
        Logger.Log(message.Replace("\n", " "));
        try { Console.WriteLine(message); } catch { /* no console */ }
    }
}
