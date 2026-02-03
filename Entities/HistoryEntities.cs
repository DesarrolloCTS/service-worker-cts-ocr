using System;
using System.Text.Json.Serialization;

namespace GestorDocumentosWorker.Entities
{
    public class FileHistoryEntity : BaseEntity
    {
        public int file_id { get; set; }
        public int user_id { get; set; }
        public string action { get; set; } = string.Empty; // ACTIONS enum as string
        public string? details { get; set; } // JSONB
    }

    public class FolderHistoryEntity : BaseEntity
    {
        public int folder_id { get; set; }
        public int user_id { get; set; }
        public string action { get; set; } = string.Empty; // ACTIONS enum as string
        public string? details { get; set; } // JSONB
    }

    public class HistoryAction
    {
        [JsonPropertyName("action")]
        public string action { get; set; } = string.Empty; // CREATE, UPDATE, etc.

        [JsonPropertyName("details")]
        public Dictionary<string, object>? details { get; set; }

        [JsonPropertyName("timestamp")]
        public DateTime timestamp { get; set; } = DateTime.UtcNow;

        [JsonPropertyName("user")]
        public HistoryActionUser? user { get; set; }
    }

    public class HistoryActionUser
    {
        [JsonPropertyName("id")]
        public int? id { get; set; }

        [JsonPropertyName("email")]
        public string? email { get; set; }

        [JsonPropertyName("name")]
        public string? name { get; set; }
    }
}
