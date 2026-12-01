namespace IMS.Application.Contracts.Identity
{
    public sealed record PermissionSnapshot(bool IsSuperAdmin, IReadOnlySet<string> Codes)
    {
        public bool Allows(string code) => IsSuperAdmin || Codes.Contains(code);
    }

    public interface IPermissionService
    {
        Task<PermissionSnapshot> GetPermissionsAsync(long userId);
        Task<bool> HasPermissionAsync(long userId, string module, string action);

        /// <summary>Call after saving changes to a role's permissions.</summary>
        Task InvalidateCacheForRoleAsync(long roleId);

        /// <summary>Call after saving changes to a user's roles or active state.</summary>
        void InvalidateCacheForUser(long userId);
    }

    /// <summary>Stops privilege escalation: nobody can hand out, or take over, more access than they hold.</summary>
    public interface IAccessGuard
    {
        Task EnsureCanGrantPermissionsAsync(IEnumerable<long> permissionIds);
        Task EnsureCanGrantRolesAsync(IEnumerable<long> roleIds);
        Task EnsureCanManageUserAsync(long userId);
    }
}
