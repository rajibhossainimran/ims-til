using System;
using IMS.Domain.Common;

namespace IMS.Domain.Entities.Identity
{
    public class UserPermissionOverride : Entity
    {
        public long UserId { get; set; }
        public User User { get; set; } = null!;

        public long PermissionId { get; set; }
        public Permission Permission { get; set; } = null!;

        public bool IsGranted { get; set; } // true = Explicit Grant, false = Explicit Deny
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        public string? Reason { get; set; }
    }
}
