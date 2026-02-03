public interface IPdfImageService
{
    Task<IReadOnlyList<string>> PdfToImagesAsync(string pdfPath);
}
