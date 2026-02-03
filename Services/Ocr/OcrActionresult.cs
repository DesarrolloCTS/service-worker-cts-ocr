namespace GestorDocumentosWorker.Services.Ocr
{
    public class OcrActionResult
    {
        
        public string status { get; set; } = "pending";
        public int? pages { get; set; }
        public int? indexedPages { get; set; }
        public int attempts { get; set; } = 0;
        public string? lastError { get; set; }
        public string? errorMessage { get; set; }
        public DateTime? startedAt { get; set; }
        public DateTime? finishedAt { get; set; }
        public string? skipReason { get; set; }
      
    }
}
