using System;

namespace GestorDocumentosWorker.Entities
{
    public class FolderEntity : BaseEntity
    {
        public string name { get; set; } = string.Empty;
        public bool editable { get; set; } = false;
        public string visible_name { get; set; } = string.Empty;
        public string path { get; set; } = string.Empty;
        public decimal size { get; set; } = 0;
        public int count_files { get; set; } = 0;
        public string? link_share { get; set; }
        public string? index_order { get; set; }
        public string? content_files { get; set; } // JSONB
        public string? content_files_count { get; set; } // JSONB
        public int? parent_id { get; set; }
    }
}
