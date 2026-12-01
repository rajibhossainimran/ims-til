using IMS.Domain.Common;

namespace IMS.Domain.Entities
{
    public class AuditLog : Entity
    {
        public DateTime Timestamp { get; set; }
        public string EntityType { get; set; } = string.Empty;
        public string EntityKey { get; set; } = string.Empty;
        public string Action { get; set; } = string.Empty;
        public string ChangesJson { get; set; } = "{}";
        public long? ActorId { get; set; }
        public string? ActorName { get; set; }
        public string? IpAddress { get; set; }
    }
}
