using TesseractOCR;
using TesseractOCR.Pix;
using TesseractOCR.Enums;
using GestorDocumentosWorker.Services.Ocr;
public class TesseractService : IOcrService
{
    private readonly string _tessdataPath = "/usr/share/tesseract-ocr/5/tessdata";

    public async Task<string> RunOnImageAsync(string imagePath)
    {
        return await Task.Run(() =>
        {
            using var engine = new Engine(_tessdataPath, Language.SpanishCastilian);
            using var img = Image.LoadFromFile(imagePath);
            using var page = engine.Process(img);
            return page.Text;
        });
    }
}
