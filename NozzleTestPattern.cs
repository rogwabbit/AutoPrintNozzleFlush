using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace AutoPrintNozzleFlush;

internal enum InkCoverage
{
    Light,
    Normal,
    Heavy,
}

internal sealed record PaperChoice(string Name, float WidthInches, float HeightInches)
{
    public static readonly PaperChoice[] All =
    [
        new("Letter (8.5 x 11 in)", 8.5f, 11f),
        new("A4 (210 x 297 mm)", 8.27f, 11.69f),
        new("Photo 4 x 6 in", 4f, 6f),
        new("Photo 5 x 7 in", 5f, 7f),
    ];

    public override string ToString() => Name;
}

/// <summary>
/// Creates a picture that pushes ink through every colour channel: solid bands of pure cyan,
/// magenta, yellow and black, mixed colours, gradients (for light inks) and fine nozzle-check lines.
/// </summary>
internal static class NozzleTestPattern
{
    private const int Dpi = 300;

    private static readonly (string Name, Color Color)[] Inks =
    [
        ("Cyan", Color.FromArgb(0, 255, 255)),
        ("Magenta", Color.FromArgb(255, 0, 255)),
        ("Yellow", Color.FromArgb(255, 255, 0)),
        ("Black", Color.FromArgb(0, 0, 0)),
    ];

    private static readonly Color[] Mixes =
    [
        Color.FromArgb(255, 0, 0), Color.FromArgb(0, 255, 0), Color.FromArgb(0, 0, 255), Color.FromArgb(128, 128, 128),
    ];

    public static void Create(string path, PaperChoice paper, InkCoverage coverage)
    {
        int width = (int)Math.Round(paper.WidthInches * Dpi);
        int height = (int)Math.Round(paper.HeightInches * Dpi);

        using var bitmap = new Bitmap(width, height, PixelFormat.Format24bppRgb);
        bitmap.SetResolution(Dpi, Dpi);
        using (Graphics g = Graphics.FromImage(bitmap))
        {
            g.Clear(Color.White);

            int margin = Dpi / 8;
            int gap = Dpi / 16;
            int x = margin, contentW = width - 2 * margin;
            int y = margin;

            // Header
            int headerH = Dpi / 4;
            using (var font = new Font("Segoe UI", headerH * 0.55f, FontStyle.Bold, GraphicsUnit.Pixel))
            {
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
                g.DrawString("AutoPrintNozzleFlush - nozzle flush pattern", font, Brushes.Black, x, y);
            }
            y += headerH + gap;

            int contentH = height - margin - y;
            (double solid, double mix, double gradient) = coverage switch
            {
                InkCoverage.Light => (0.20, 0.12, 0.25),
                InkCoverage.Heavy => (0.62, 0.12, 0.14),
                _ => (0.40, 0.14, 0.20),
            };

            // 1. Solid bands of each pure ink
            int solidH = (int)(contentH * solid);
            int bandH = (solidH - gap * (Inks.Length - 1)) / Inks.Length;
            foreach (var ink in Inks)
            {
                using var brush = new SolidBrush(ink.Color);
                g.FillRectangle(brush, x, y, contentW, bandH);
                y += bandH + gap;
            }

            // 2. Mixed colours (two inks firing together) and a neutral grey
            int mixH = (int)(contentH * mix);
            int mixW = (contentW - gap * (Mixes.Length - 1)) / Mixes.Length;
            for (int i = 0; i < Mixes.Length; i++)
            {
                using var brush = new SolidBrush(Mixes[i]);
                g.FillRectangle(brush, x + i * (mixW + gap), y, mixW, mixH);
            }
            y += mixH + gap;

            // 3. Gradients - the lighter end exercises light cyan / light magenta / grey inks
            int gradientH = (int)(contentH * gradient);
            int rampH = (gradientH - gap * (Inks.Length - 1)) / Inks.Length;
            foreach (var ink in Inks)
            {
                var rect = new Rectangle(x, y, contentW, rampH);
                using var brush = new LinearGradientBrush(rect, ink.Color, Color.White, LinearGradientMode.Horizontal);
                g.FillRectangle(brush, rect);
                y += rampH + gap;
            }

            // 4. Fine staggered lines, like a nozzle check, in each ink
            int linesH = height - margin - y;
            int colW = (contentW - gap * (Inks.Length - 1)) / Inks.Length;
            const int steps = 8, lineThickness = 2, pitch = 6;
            for (int i = 0; i < Inks.Length; i++)
            {
                using var brush = new SolidBrush(Inks[i].Color);
                int colX = x + i * (colW + gap);
                int stepW = colW / steps;
                for (int ly = 0; ly + lineThickness <= linesH; ly += pitch)
                {
                    int step = ly / pitch % steps;
                    g.FillRectangle(brush, colX + step * stepW, y + ly, stepW, lineThickness);
                }
            }
        }

        try
        {
            bitmap.Save(path, ImageFormat.Png);
        }
        catch (Exception ex)
        {
            throw new AppException(ExitCode.DocumentError,
                $"The nozzle flush picture could not be saved to:\n{path}\n\nChoose a folder you can write to, such as Documents or Pictures.", ex);
        }
    }
}
