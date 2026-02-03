using System;

namespace GestorDocumentosWorker.Entities
{
    public class MetadataFieldEntity : BaseEntity
    {
        public string name { get; set; } = string.Empty;
        public bool editable { get; set; } = true;
        public string data_type { get; set; } = "string";
    }

    public class MetadataValueEntity : BaseEntity
    {
        public int file_id { get; set; }
        public string? capture_by { get; set; }
        public string? capture_value { get; set; }
        public int field_id { get; set; }
    }

    public class MetadataTemplateEntity : BaseEntity
    {
        public string name { get; set; } = string.Empty;
        public bool editable { get; set; } = true;
        public string? description { get; set; }
        public string? history_actions { get; set; } // JSONB
    }

    public class MetadataTemplateFieldsEntity : BaseEntity
    {
        public int metadata_template_id { get; set; }
        public int metadata_field_id { get; set; }
        public int order { get; set; } = 0;
    }
}
