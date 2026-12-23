using IMS.Domain.Common;

namespace IMS.Domain.Entities.Identity
{
    public class Role : Entity
    {
        public string Name { get; set; } = string.Empty;
        public string? Description { get; set; }
        public bool IsSystemRole { get; set; }
        public int? PurchaseEditLimit { get; set; }
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

        public ICollection<UserRole> UserRoles { get; set; } = new List<UserRole>();
        public ICollection<RolePermission> RolePermissions { get; set; } = new List<RolePermission>();

        public static class WellKnown
        {
            public const string SuperAdmin = "SUPER_ADMIN";
        }
    }
}
