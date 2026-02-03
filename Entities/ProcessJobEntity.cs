using System;

namespace GestorDocumentosWorker.Entities
{
    public class ProcessJobEntity : BaseEntity
    {
        public string job_type { get; set; } = string.Empty; // READ_SHEETS, READ_HEADERS, LOAD_VALUES, DELETE_AND_RELOAD
        public string status { get; set; } = "PENDING"; // PENDING, PROCESSING, COMPLETED, FAILED, CANCELLED
        public string file_path { get; set; } = string.Empty;
        public string? sheet_name { get; set; }
        public int? template_id { get; set; }
        public int progress { get; set; } = 0; // 0-100
        public string? progress_message { get; set; }
        public string? error_message { get; set; }
        public int? created_by { get; set; }
        public DateTime? started_at { get; set; }
        public DateTime? completed_at { get; set; }
    }
}
