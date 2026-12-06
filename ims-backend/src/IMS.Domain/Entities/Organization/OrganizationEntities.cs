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

        /// <summary>
        /// Set for a zone: a sub-store grouped under another sub-store (for example the zones of Dhaka Cantonment).
        /// A sub-store that has zones is only a group; stock is issued to its zones.
        /// </summary>
        public long? ParentStoreId { get; set; }
        public Store? ParentStore { get; set; }
        public ICollection<Store> Zones { get; set; } = new List<Store>();

        /// <summary>Project stores only: the users the project's stock may be given to.</summary>
        public ICollection<ProjectMember> Members { get; set; } = new List<ProjectMember>();

        public DateTime CreatedAt { get; set; }
        public long? CreatedBy { get; set; }
        public DateTime? UpdatedAt { get; set; }
        public long? UpdatedBy { get; set; }
    }

    /// <summary>A user assigned to a project, who may receive the project's stock.</summary>
    public class ProjectMember
    {
        public long StoreId { get; set; }
        public Store Store { get; set; } = null!;

        public long UserId { get; set; }
        public User User { get; set; } = null!;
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
