using System;

namespace GestorDocumentosWorker.Services.Ocr
{
    public class DocumentPageElastic
    {
        public int file_id { get; set; }
        public int page { get; set; }
        public string text { get; set; } = string.Empty;
        public DateTime indexed_at { get; set; } = DateTime.UtcNow;
    }
}
