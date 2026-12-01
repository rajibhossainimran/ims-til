using System;
using System.Collections.Generic;
using IMS.Domain.Common;

namespace IMS.Domain.Entities.Identity
{
    public class Permission : Entity
    {
        public string Module { get; set; } = string.Empty;
        public string Resource { get; set; } = string.Empty;
        public string Action { get; set; } = string.Empty;
        public string Code { get; set; } = string.Empty; // Unique code e.g. "HR.Employee.View"
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

        public ICollection<RolePermission> RolePermissions { get; set; } = new List<RolePermission>();
    }
}
