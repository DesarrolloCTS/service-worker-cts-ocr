using System;

namespace GestorDocumentosWorker.Entities
{
    public class UserEntity : BaseEntity
    {
        public string name { get; set; } = string.Empty;
        public string last_name { get; set; } = string.Empty;
        public string? phone { get; set; }
        public string? address { get; set; } // JSONB stored as string (can be parsed with System.Text.Json)
        public string employee_number { get; set; } = string.Empty;
        public string position { get; set; } = string.Empty;
        public string department { get; set; } = string.Empty;
        public bool editable { get; set; } = true;
        public string email { get; set; } = string.Empty;
        public string password { get; set; } = string.Empty;
        public string? validate_code { get; set; }
        public DateTime? expires_code { get; set; }
        public DateTime? expiration_date { get; set; }
        public bool is_active { get; set; } = true;
        public bool is_validated { get; set; } = false;
        public string? two_factor_secret { get; set; }
        public string rol { get; set; } = Role.VIEWER.ToString();
        public string? gender { get; set; }
        public int? parent_id { get; set; }
    }
}
