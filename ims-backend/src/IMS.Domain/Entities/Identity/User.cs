using IMS.Domain.Common;
using IMS.Domain.Entities.Organization;

namespace IMS.Domain.Entities.Identity
{
    public class User : Entity, IAuditableEntity
    {
        public string Username { get; set; } = string.Empty; // always lower case
        public string? FullName { get; set; }
        public string? Email { get; set; } // always lower case
        public string? Mobile { get; set; }
        public string? PhotoName { get; set; } // file name in the private storage
        public string PasswordHash { get; set; } = string.Empty;
        public bool IsActive { get; set; } = true;

        public long? DepartmentId { get; set; }
        public Department? Department { get; set; }

        // Only the hash is stored, so a database leak does not expose usable tokens.
        public string? RefreshTokenHash { get; set; }
        public DateTime? RefreshTokenExpiry { get; set; }

        public int FailedLoginAttempts { get; set; }
        public DateTime? LockoutEnd { get; set; }
        public DateTime? LastLoginAt { get; set; }

        // Presence: every open page reports about once a minute.
        public DateTime? LastSeenAt { get; set; }
        public bool IsSignedIn { get; set; }

        public DateTime CreatedAt { get; set; }
        public long? CreatedBy { get; set; }
        public DateTime? UpdatedAt { get; set; }
        public long? UpdatedBy { get; set; }

        public ICollection<UserRole> UserRoles { get; set; } = new List<UserRole>();
        public ICollection<UserStore> UserStores { get; set; } = new List<UserStore>();
        public ICollection<UserPermissionOverride> UserPermissionOverrides { get; set; } = new List<UserPermissionOverride>();

        public void RevokeRefreshToken()
        {
            RefreshTokenHash = null;
            RefreshTokenExpiry = null;
        }
    }
}
