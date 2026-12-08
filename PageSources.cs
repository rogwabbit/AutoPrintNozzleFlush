using System.Drawing.Imaging;
using Windows.Data.Pdf;
using Windows.Storage;
using Windows.Storage.Streams;

namespace AutoPrintNozzleFlush;

/// <summary>A printable document: a sequence of pages that can be rendered to bitmaps.</summary>
internal interface IPageSource : IDisposable
{
    int PageCount { get; }
    SizeF GetPageSizeInches(int index);

    /// <summary>Renders a page. Sources with a fixed resolution may ignore the requested size.</summary>
    Bitmap Render(int index, int pixelWidth, int pixelHeight);
}

internal static class PageSource
{
    public static readonly string[] ImageExtensions = [".png", ".jpg", ".jpeg", ".bmp", ".gif", ".tif", ".tiff"];

    public const string OpenFilter =
        "Printable files (*.pdf;*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.tif;*.tiff)|*.pdf;*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.tif;*.tiff|" +
        "PDF documents (*.pdf)|*.pdf|Pictures (*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.tif;*.tiff)|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.tif;*.tiff";

    public static bool IsSupported(string path)
    {
        string ext = Path.GetExtension(path).ToLowerInvariant();
        return ext == ".pdf" || ImageExtensions.Contains(ext);
    }

    public static IPageSource Open(string path)
    {
        if (!File.Exists(path))
            throw new AppException(ExitCode.DocumentError,
                $"The file to print was not found:\n{path}\n\nIt may have been moved or deleted. Choose the file again in the app and re-save the settings.");

        if (!IsSupported(path))
            throw new AppException(ExitCode.DocumentError,
                $"This type of file cannot be printed:\n{path}\n\nSupported files are PDF documents and pictures (PNG, JPG, BMP, GIF, TIFF).");

        try
        {
            return Path.GetExtension(path).Equals(".pdf", StringComparison.OrdinalIgnoreCase)
                ? new PdfPageSource(path)
                : new ImagePageSource(path);
        }
        catch (AppException)
        {
            throw;
        }
        catch (Exception ex)
        {
            throw new AppException(ExitCode.DocumentError,
                $"The file could not be opened for printing:\n{path}\n\nIt may be damaged, password protected, or in use by another program.", ex);
        }
    }
}

internal sealed class ImagePageSource : IPageSource
{
    private readonly Image _image;
    private readonly bool _multiPage;

    public ImagePageSource(string path)
    {
        // Load through a memory copy so the file on disk is not locked while printing.
        _image = Image.FromStream(new MemoryStream(File.ReadAllBytes(path)));
        _multiPage = _image.FrameDimensionsList.Contains(FrameDimension.Page.Guid);
        PageCount = _multiPage ? Math.Max(1, _image.GetFrameCount(FrameDimension.Page)) : 1;
    }

    public int PageCount { get; }

    public SizeF GetPageSizeInches(int index)
    {
        Select(index);
        float dpiX = _image.HorizontalResolution > 1 ? _image.HorizontalResolution : 96f;
        float dpiY = _image.VerticalResolution > 1 ? _image.VerticalResolution : 96f;
        return new SizeF(_image.Width / dpiX, _image.Height / dpiY);
    }

    public Bitmap Render(int index, int pixelWidth, int pixelHeight)
    {
        Select(index);
        return new Bitmap(_image);
    }

    private void Select(int index)
    {
        if (_multiPage) _image.SelectActiveFrame(FrameDimension.Page, index);
    }

    public void Dispose() => _image.Dispose();
}

/// <summary>Renders PDF pages with the PDF engine built into Windows (Windows.Data.Pdf).</summary>
internal sealed class PdfPageSource : IPageSource
{
    private readonly PdfDocument _document;

    public PdfPageSource(string path)
    {
        string fullPath = Path.GetFullPath(path);
        _document = Task.Run(async () =>
        {
            StorageFile file = await StorageFile.GetFileFromPathAsync(fullPath);
            return await PdfDocument.LoadFromFileAsync(file);
        }).GetAwaiter().GetResult();

        if (_document.PageCount == 0)
            throw new AppException(ExitCode.DocumentError, $"The PDF has no pages:\n{path}");
    }

    public int PageCount => (int)_document.PageCount;

    public SizeF GetPageSizeInches(int index)
    {
        using PdfPage page = _document.GetPage((uint)index);
        return new SizeF((float)(page.Size.Width / 96.0), (float)(page.Size.Height / 96.0));
    }

    public Bitmap Render(int index, int pixelWidth, int pixelHeight)
    {
        return Task.Run(async () =>
        {
            using PdfPage page = _document.GetPage((uint)index);
            var options = new PdfPageRenderOptions
            {
                DestinationWidth = (uint)Math.Max(1, pixelWidth),
                DestinationHeight = (uint)Math.Max(1, pixelHeight),
            };
            using var stream = new InMemoryRandomAccessStream();
            await page.RenderToStreamAsync(stream, options);
            using Stream netStream = stream.AsStreamForRead();
            using var decoded = new Bitmap(netStream);
            return new Bitmap(decoded); // detach from the stream
        }).GetAwaiter().GetResult();
    }

    public void Dispose()
    {
    }
}
