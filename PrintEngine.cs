using System.ComponentModel;
using System.Drawing.Drawing2D;
using System.Drawing.Printing;
using System.Runtime.InteropServices;
using static AutoPrintNozzleFlush.NativeMethods;

namespace AutoPrintNozzleFlush;

/// <summary>
/// Prints a document straight to a GDI printer DC created with the saved DEVMODE, so the driver
/// receives exactly the settings (including its private data) that were captured in the GUI.
/// </summary>
internal static class PrintEngine
{
    private const long MaxRenderPixels = 40_000_000;

    /// <param name="baseDirectory">Folder used to resolve a relative document path (the settings file's folder).</param>
    /// <param name="outputFile">Optional file to print to, for printers such as "Microsoft Print to PDF".</param>
    /// <returns>The number of pages sent to the printer.</returns>
    public static int Print(JobSettings settings, string? baseDirectory, string? outputFile, Action<string> log)
    {
        if (string.IsNullOrWhiteSpace(settings.PrinterName))
            throw new AppException(ExitCode.PrinterNotFound,
                "No printer has been chosen. Open the app, pick a printer and save the settings file again.");

        if (!DevModeHelper.IsPrinterInstalled(settings.PrinterName, out string printer))
        {
            var installed = PrinterSettings.InstalledPrinters.Cast<string>().ToList();
            string list = installed.Count == 0 ? "(no printers are installed)" : string.Join("\n", installed.Select(p => "  " + p));
            throw new AppException(ExitCode.PrinterNotFound,
                $"The printer \"{settings.PrinterName}\" is not installed on this computer.\n\nInstalled printers:\n{list}");
        }

        byte[]? devMode = settings.GetDevMode();
        if (!DevModeHelper.IsValid(devMode))
            throw new AppException(ExitCode.PrinterSettingsInvalid,
                "The printer driver settings have not been captured (or are damaged).\n" +
                "Open the app, click \"Printer Driver Settings...\", then save the settings file again.");

        if (string.IsNullOrWhiteSpace(settings.DocumentPath))
            throw new AppException(ExitCode.DocumentError,
                "No file to print has been chosen. Open the app, choose a file and save the settings file again.");

        string documentPath = settings.DocumentPath;
        if (!Path.IsPathRooted(documentPath) && !string.IsNullOrEmpty(baseDirectory))
            documentPath = Path.Combine(baseDirectory, documentPath);

        string? problem = DevModeHelper.GetProblemStatus(printer);
        if (problem != null)
        {
            if (settings.SkipIfPrinterOffline)
                throw new AppException(ExitCode.PrinterOffline,
                    $"Nothing was printed because the printer \"{printer}\" reports: {problem}.\n" +
                    "Turn the printer on / fix the problem and try again.");
            log($"WARNING: The printer reports: {problem}. The job will be sent anyway and may wait in the print queue.");
        }

        using IPageSource source = PageSource.Open(documentPath);
        IntPtr pDevMode = DevModeHelper.PrepareForPrinting(printer, devMode!, log);
        try
        {
            IntPtr hdc = CreateDC("WINSPOOL", printer, null, pDevMode);
            if (hdc == IntPtr.Zero)
                throw new AppException(ExitCode.PrintFailed,
                    $"Windows could not start printing to \"{printer}\" ({LastErrorMessage()}).");
            try
            {
                var docInfo = new DOCINFO
                {
                    cbSize = Marshal.SizeOf<DOCINFO>(),
                    lpszDocName = string.IsNullOrWhiteSpace(settings.JobName) ? "AutoPrintNozzleFlush" : settings.JobName,
                    lpszOutput = string.IsNullOrWhiteSpace(outputFile) ? null : Path.GetFullPath(outputFile),
                };
                if (StartDoc(hdc, ref docInfo) <= 0)
                    throw new AppException(ExitCode.PrintFailed,
                        $"The print job could not be started on \"{printer}\" ({LastErrorMessage()}).\n" +
                        "Check that the printer is connected and the print spooler is running.");

                bool completed = false;
                try
                {
                    for (int i = 0; i < source.PageCount; i++)
                    {
                        if (StartPage(hdc) <= 0)
                            throw new AppException(ExitCode.PrintFailed, $"The printer refused page {i + 1} ({LastErrorMessage()}).");
                        DrawPage(hdc, source, i, settings);
                        if (EndPage(hdc) <= 0)
                            throw new AppException(ExitCode.PrintFailed, $"Page {i + 1} could not be sent to the printer ({LastErrorMessage()}).");
                    }
                    completed = true;
                }
                finally
                {
                    if (!completed) AbortDoc(hdc);
                }

                if (EndDoc(hdc) <= 0)
                    throw new AppException(ExitCode.PrintFailed, $"The print job could not be completed ({LastErrorMessage()}).");
                return source.PageCount;
            }
            finally
            {
                DeleteDC(hdc);
            }
        }
        catch (AppException)
        {
            throw;
        }
        catch (Exception ex)
        {
            throw new AppException(ExitCode.PrintFailed, $"Printing failed: {ex.Message}", ex);
        }
        finally
        {
            Marshal.FreeHGlobal(pDevMode);
        }
    }

    private static void DrawPage(IntPtr hdc, IPageSource source, int index, JobSettings settings)
    {
        // The DC origin is the top-left of the printable area; HORZRES x VERTRES is its size.
        double dpiX = Math.Max(1, GetDeviceCaps(hdc, LOGPIXELSX));
        double dpiY = Math.Max(1, GetDeviceCaps(hdc, LOGPIXELSY));
        double areaW = GetDeviceCaps(hdc, HORZRES) / dpiX;
        double areaH = GetDeviceCaps(hdc, VERTRES) / dpiY;

        SizeF page = source.GetPageSizeInches(index);
        bool rotate = settings.AutoRotate
                      && Math.Abs(page.Width - page.Height) > 0.01
                      && Math.Abs(areaW - areaH) > 0.01
                      && (page.Width > page.Height) != (areaW > areaH);

        double w = rotate ? page.Height : page.Width;
        double h = rotate ? page.Width : page.Height;
        double scale = settings.ScaleMode switch
        {
            ScaleMode.FitToPage => Math.Min(areaW / w, areaH / h),
            ScaleMode.FillPage => Math.Max(areaW / w, areaH / h),
            _ => 1.0,
        };
        double destW = w * scale, destH = h * scale;
        var dest = new RectangleF(
            (float)((areaW - destW) / 2 * dpiX), (float)((areaH - destH) / 2 * dpiY),
            (float)(destW * dpiX), (float)(destH * dpiY));

        // Render size in the source's own (un-rotated) orientation, capped to keep memory sane.
        double renderW = rotate ? dest.Height : dest.Width;
        double renderH = rotate ? dest.Width : dest.Height;
        double pixels = renderW * renderH;
        if (pixels > MaxRenderPixels)
        {
            double shrink = Math.Sqrt(MaxRenderPixels / pixels);
            renderW *= shrink;
            renderH *= shrink;
        }

        using Bitmap bitmap = source.Render(index, (int)Math.Round(renderW), (int)Math.Round(renderH));
        if (rotate) bitmap.RotateFlip(RotateFlipType.Rotate90FlipNone);

        using Graphics g = Graphics.FromHdc(hdc);
        g.PageUnit = GraphicsUnit.Pixel;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.PixelOffsetMode = PixelOffsetMode.Half;
        g.DrawImage(bitmap, dest);
    }

    private static string LastErrorMessage() => new Win32Exception(Marshal.GetLastWin32Error()).Message;
}
