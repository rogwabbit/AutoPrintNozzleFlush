using System.ComponentModel;
using System.Drawing.Printing;
using System.Runtime.InteropServices;
using System.Text;
using static AutoPrintNozzleFlush.NativeMethods;

namespace AutoPrintNozzleFlush;

/// <summary>
/// Captures, validates and describes the printer DEVMODE. The DEVMODE holds the public print
/// settings followed by the driver's private data (dmDriverExtra bytes), which is where the
/// driver-specific settings live. We always keep and replay the complete block.
/// </summary>
internal static class DevModeHelper
{
    // DEVMODEW field offsets
    private const int OffSize = 68, OffDriverExtra = 70, OffFields = 72, OffOrientation = 76, OffPaperSize = 78;
    private const int OffCopies = 86, OffPrintQuality = 90, OffColor = 92, OffDuplex = 94, OffFormName = 102;
    private const int MinDevModeSize = 220;

    private const uint DM_ORIENTATION = 0x1, DM_PAPERSIZE = 0x2, DM_COPIES = 0x100, DM_PRINTQUALITY = 0x400;
    private const uint DM_COLOR = 0x800, DM_DUPLEX = 0x1000, DM_FORMNAME = 0x10000;

    public static bool IsPrinterInstalled(string printerName, out string actualName)
    {
        foreach (string name in PrinterSettings.InstalledPrinters)
        {
            if (string.Equals(name, printerName, StringComparison.OrdinalIgnoreCase))
            {
                actualName = name;
                return true;
            }
        }
        actualName = printerName;
        return false;
    }

    /// <summary>True when the bytes look like a structurally complete DEVMODE.</summary>
    public static bool IsValid(byte[]? devMode)
    {
        if (devMode == null || devMode.Length < MinDevModeSize) return false;
        int size = BitConverter.ToUInt16(devMode, OffSize);
        int extra = BitConverter.ToUInt16(devMode, OffDriverExtra);
        return size >= MinDevModeSize && size + extra <= devMode.Length;
    }

    /// <summary>Gets the printer's current default DEVMODE via PrinterSettings.GetHdevmode.</summary>
    public static byte[] GetDefaultDevMode(string printerName)
    {
        var ps = new PrinterSettings { PrinterName = printerName };
        if (!ps.IsValid)
            throw new AppException(ExitCode.PrinterNotFound, $"The printer \"{printerName}\" is not available.");

        IntPtr hDevMode = ps.GetHdevmode();
        try
        {
            IntPtr p = GlobalLock(hDevMode);
            if (p == IntPtr.Zero) throw new Win32Exception(Marshal.GetLastWin32Error());
            try { return CopyDevMode(p); }
            finally { GlobalUnlock(hDevMode); }
        }
        finally
        {
            GlobalFree(hDevMode);
        }
    }

    /// <summary>
    /// Opens the printer driver's own settings dialog (DocumentProperties with DM_IN_PROMPT) and
    /// returns the DEVMODE the user confirmed, or null if they cancelled.
    /// </summary>
    public static byte[]? ShowDriverDialog(IntPtr owner, string printerName, byte[]? current)
    {
        IntPtr hPrinter = Open(printerName);
        IntPtr pIn = IntPtr.Zero, pOut = IntPtr.Zero;
        try
        {
            int needed = DocumentProperties(owner, hPrinter, printerName, IntPtr.Zero, IntPtr.Zero, 0);
            if (needed <= 0)
                throw new AppException(ExitCode.PrinterSettingsInvalid,
                    $"The driver for \"{printerName}\" did not respond. Check that the printer is installed correctly.");

            byte[] input = IsValid(current) ? current! : GetDefaultDevMode(printerName);
            int bufferSize = Math.Max(needed, input.Length) + 4096;
            pIn = AllocZeroed(bufferSize);
            pOut = AllocZeroed(bufferSize);
            Marshal.Copy(input, 0, pIn, input.Length);

            int result = DocumentProperties(owner, hPrinter, printerName, pOut, pIn,
                DM_IN_BUFFER | DM_OUT_BUFFER | DM_IN_PROMPT);
            if (result == IDOK) return CopyDevMode(pOut);
            if (result == IDCANCEL) return null;
            throw new AppException(ExitCode.PrinterSettingsInvalid,
                $"The printer driver settings window for \"{printerName}\" could not be opened.");
        }
        finally
        {
            if (pIn != IntPtr.Zero) Marshal.FreeHGlobal(pIn);
            if (pOut != IntPtr.Zero) Marshal.FreeHGlobal(pOut);
            ClosePrinter(hPrinter);
        }
    }

    /// <summary>
    /// Runs the saved DEVMODE through the driver (DM_IN_BUFFER | DM_OUT_BUFFER) so it is valid for
    /// printing, and returns an unmanaged buffer the caller must free with Marshal.FreeHGlobal.
    /// </summary>
    public static IntPtr PrepareForPrinting(string printerName, byte[] saved, Action<string> log)
    {
        if (!IsValid(saved))
            throw new AppException(ExitCode.PrinterSettingsInvalid,
                "The settings file does not contain valid printer driver settings.\n" +
                "Open the app, click \"Printer Driver Settings...\", then save the settings file again.");

        IntPtr hPrinter = Open(printerName);
        IntPtr pIn = IntPtr.Zero, pOut = IntPtr.Zero;
        try
        {
            int needed = DocumentProperties(IntPtr.Zero, hPrinter, printerName, IntPtr.Zero, IntPtr.Zero, 0);
            if (needed <= 0)
                throw new AppException(ExitCode.PrinterSettingsInvalid,
                    $"The driver for \"{printerName}\" did not respond. Check that the printer is installed correctly.");

            int savedSize = BitConverter.ToUInt16(saved, OffSize) + BitConverter.ToUInt16(saved, OffDriverExtra);
            if (savedSize != needed)
                log($"WARNING: The printer driver appears to have changed since the settings were captured " +
                    $"(saved {savedSize} bytes, driver now uses {needed}). Some driver settings may be ignored. " +
                    "Re-capture the printer driver settings in the app to fix this.");

            int bufferSize = Math.Max(needed, saved.Length) + 4096;
            pIn = AllocZeroed(bufferSize);
            pOut = AllocZeroed(bufferSize);
            Marshal.Copy(saved, 0, pIn, saved.Length);

            int result = DocumentProperties(IntPtr.Zero, hPrinter, printerName, pOut, pIn, DM_IN_BUFFER | DM_OUT_BUFFER);
            if (result < 0)
                throw new AppException(ExitCode.PrinterSettingsInvalid,
                    $"The driver for \"{printerName}\" rejected the saved printer settings.\n" +
                    "Open the app, click \"Printer Driver Settings...\", then save the settings file again.");

            IntPtr ready = pOut;
            pOut = IntPtr.Zero;
            return ready;
        }
        finally
        {
            if (pIn != IntPtr.Zero) Marshal.FreeHGlobal(pIn);
            if (pOut != IntPtr.Zero) Marshal.FreeHGlobal(pOut);
            ClosePrinter(hPrinter);
        }
    }

    /// <summary>Returns a description of a problem state reported by the spooler, or null if none.</summary>
    public static string? GetProblemStatus(string printerName)
    {
        if (!OpenPrinter(printerName, out IntPtr hPrinter, IntPtr.Zero)) return null;
        try
        {
            GetPrinter(hPrinter, 2, IntPtr.Zero, 0, out int needed);
            if (needed <= 0) return null;
            IntPtr buffer = Marshal.AllocHGlobal(needed);
            try
            {
                if (!GetPrinter(hPrinter, 2, buffer, needed, out _)) return null;
                var info = Marshal.PtrToStructure<PRINTER_INFO_2>(buffer);
                var problems = new List<string>();
                if ((info.Attributes & PRINTER_ATTRIBUTE_WORK_OFFLINE) != 0 || (info.Status & PRINTER_STATUS_OFFLINE) != 0)
                    problems.Add("offline");
                if ((info.Status & PRINTER_STATUS_NOT_AVAILABLE) != 0) problems.Add("not available");
                if ((info.Status & PRINTER_STATUS_PAUSED) != 0) problems.Add("paused");
                if ((info.Status & PRINTER_STATUS_ERROR) != 0) problems.Add("in an error state");
                if ((info.Status & PRINTER_STATUS_PAPER_JAM) != 0) problems.Add("paper jam");
                if ((info.Status & PRINTER_STATUS_PAPER_OUT) != 0) problems.Add("out of paper");
                if ((info.Status & PRINTER_STATUS_NO_TONER) != 0) problems.Add("out of ink/toner");
                if ((info.Status & PRINTER_STATUS_DOOR_OPEN) != 0) problems.Add("door open");
                if ((info.Status & PRINTER_STATUS_USER_INTERVENTION) != 0) problems.Add("needs attention");
                return problems.Count == 0 ? null : string.Join(", ", problems);
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }
        finally
        {
            ClosePrinter(hPrinter);
        }
    }

    /// <summary>A short human readable summary of the public part of a DEVMODE.</summary>
    public static string Describe(byte[] devMode)
    {
        if (!IsValid(devMode)) return "Invalid printer settings";

        uint fields = BitConverter.ToUInt32(devMode, OffFields);
        var parts = new List<string>();

        if ((fields & DM_FORMNAME) != 0)
        {
            string form = Encoding.Unicode.GetString(devMode, OffFormName, 64);
            int nul = form.IndexOf('\0');
            if (nul >= 0) form = form[..nul];
            if (form.Length > 0) parts.Add(form);
        }
        else if ((fields & DM_PAPERSIZE) != 0)
        {
            parts.Add($"Paper #{BitConverter.ToInt16(devMode, OffPaperSize)}");
        }

        if ((fields & DM_ORIENTATION) != 0)
            parts.Add(BitConverter.ToInt16(devMode, OffOrientation) == 2 ? "Landscape" : "Portrait");
        if ((fields & DM_COLOR) != 0)
            parts.Add(BitConverter.ToInt16(devMode, OffColor) == 2 ? "Color" : "Black & white");
        if ((fields & DM_PRINTQUALITY) != 0)
        {
            short q = BitConverter.ToInt16(devMode, OffPrintQuality);
            parts.Add(q switch
            {
                -1 => "Draft quality",
                -2 => "Low quality",
                -3 => "Medium quality",
                -4 => "High quality",
                > 0 => $"{q} dpi",
                _ => "Driver quality",
            });
        }
        if ((fields & DM_DUPLEX) != 0 && BitConverter.ToInt16(devMode, OffDuplex) > 1)
            parts.Add("Two-sided");
        if ((fields & DM_COPIES) != 0)
        {
            short copies = BitConverter.ToInt16(devMode, OffCopies);
            parts.Add(copies == 1 ? "1 copy" : $"{copies} copies");
        }

        int extra = BitConverter.ToUInt16(devMode, OffDriverExtra);
        parts.Add($"{extra:N0} bytes of driver-specific settings");
        return string.Join(", ", parts);
    }

    private static IntPtr Open(string printerName)
    {
        if (!OpenPrinter(printerName, out IntPtr hPrinter, IntPtr.Zero))
        {
            int error = Marshal.GetLastWin32Error();
            throw new AppException(ExitCode.PrinterNotFound,
                $"The printer \"{printerName}\" could not be opened ({new Win32Exception(error).Message}).\n" +
                "Check that it is installed and that you have permission to use it.");
        }
        return hPrinter;
    }

    private static IntPtr AllocZeroed(int size)
    {
        IntPtr p = Marshal.AllocHGlobal(size);
        Marshal.Copy(new byte[size], 0, p, size);
        return p;
    }

    private static byte[] CopyDevMode(IntPtr pDevMode)
    {
        int size = (ushort)Marshal.ReadInt16(pDevMode, OffSize) + (ushort)Marshal.ReadInt16(pDevMode, OffDriverExtra);
        var bytes = new byte[size];
        Marshal.Copy(pDevMode, bytes, 0, size);
        return bytes;
    }
}
