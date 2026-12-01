using IMS.Domain.Common;
using IMS.Domain.Entities.Identity;
using IMS.Domain.Enums;

namespace IMS.Domain.Entities.Organization
{
    public class Department : Entity, IAuditableEntity
    {
        public string Code { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public bool IsActive { get; set; } = true;

        public DateTime CreatedAt { get; set; }
        public long? CreatedBy { get; set; }
        public DateTime? UpdatedAt { get; set; }
        public long? UpdatedBy { get; set; }
    }

    /// <summary>A place that holds stock: the single Main Store, or any number of sub-stores.</summary>
    public class Store : Entity, IAuditableEntity
    {
        public string Code { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public StoreType Type { get; set; } = StoreType.Sub;
        public bool IsActive { get; set; } = true;

        public long? DepartmentId { get; set; }
        public Department? Department { get; set; }

        public DateTime CreatedAt { get; set; }
        public long? CreatedBy { get; set; }
        public DateTime? UpdatedAt { get; set; }
        public long? UpdatedBy { get; set; }
    }

    /// <summary>Stores a user may see and act on.</summary>
    public class UserStore
    {
        public long UserId { get; set; }
        public User User { get; set; } = null!;

        public long StoreId { get; set; }
        public Store Store { get; set; } = null!;
    }
}
