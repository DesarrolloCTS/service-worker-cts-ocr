using System;

namespace GestorDocumentosWorker.Entities
{
    public partial class FileEntity : BaseEntity
    {
        public string name { get; set; } = string.Empty;
        public bool editable { get; set; } = false;
        public string path { get; set; } = string.Empty;
        public decimal size { get; set; } = 0;
        public string? index_order { get; set; }
        public string? ocr { get; set; } // JSONB
        public int? folder_id { get; set; }
    }
}


