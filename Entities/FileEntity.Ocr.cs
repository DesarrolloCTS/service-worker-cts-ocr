using System.Text.Json;
using GestorDocumentosWorker.Services.Ocr;

namespace GestorDocumentosWorker.Entities
{
    public partial class FileEntity
    {
        public OcrActionResult? OcrObject =>
            string.IsNullOrEmpty(ocr)
                ? null
                : JsonSerializer.Deserialize<OcrActionResult>(ocr);

        public string? OcrStatus => OcrObject?.status;

        public bool HasText =>
            OcrObject?.status == "done" &&
            (OcrObject?.indexedPages ?? 0) > 0;

        public bool HasEmbeddedText =>
            OcrObject?.status == "skipped" &&
            OcrObject?.skipReason == "embedded_text";
                public bool OcrFailed =>
        OcrObject?.status == "failed";

        public bool CanRetryOcr =>
            OcrFailed &&
            (OcrObject?.attempts ?? 0) < 3;

    }
}
