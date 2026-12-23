namespace IMS.Application.Features.Identity.Roles
{
    public class RoleDto
    {
        public long Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public string? Description { get; set; }
        public bool IsSystemRole { get; set; }
        public int? PurchaseEditLimit { get; set; }
        public int UserCount { get; set; }
        public List<long> PermissionIds { get; set; } = new();
    }

    public class PermissionDto
    {
        public long Id { get; set; }
        public string Module { get; set; } = string.Empty;
        public string Action { get; set; } = string.Empty;
        public string Code { get; set; } = string.Empty;
    }
}
