using System;

namespace GestorDocumentosWorker.Entities
{
    public abstract class BaseEntity
    {
        public int id { get; set; }
        public DateTime created_at { get; set; }
        public bool available { get; set; } = true;
        public DateTime updated_at { get; set; }
        public DateTime? deleted_at { get; set; }
    }
}
