using IMS.Application.Common.Exceptions;
using IMS.Application.Common.Interfaces;
using IMS.Application.Contracts.Identity;
using IMS.Domain.Entities.Identity;
using Microsoft.EntityFrameworkCore;

namespace IMS.Infrastructure.Identity
{
    public class AccessGuard : IAccessGuard
    {
        private readonly IApplicationDbContext _context;
        private readonly IPermissionService _permissions;
        private readonly ICurrentUserService _currentUser;

        public AccessGuard(IApplicationDbContext context, IPermissionService permissions, ICurrentUserService currentUser)
        {
            _context = context;
            _permissions = permissions;
            _currentUser = currentUser;
        }

        private async Task<PermissionSnapshot> ActorAsync() =>
            await _permissions.GetPermissionsAsync(_currentUser.UserId ?? throw new UnauthorizedAccessException());

        private static void EnsureCovers(PermissionSnapshot actor, IEnumerable<string> codes)
        {
            if (!codes.All(actor.Allows))
                throw new ForbiddenAccessException("You cannot manage access that is higher than your own.");
        }

        public async Task EnsureCanGrantPermissionsAsync(IEnumerable<long> permissionIds)
        {
            var ids = permissionIds.Distinct().ToList();
            EnsureCovers(await ActorAsync(),
                await _context.Permissions.Where(p => ids.Contains(p.Id)).Select(p => p.Code).ToListAsync());
        }

        public async Task EnsureCanGrantRolesAsync(IEnumerable<long> roleIds)
        {
            var actor = await ActorAsync();
            if (actor.IsSuperAdmin) return;

            var ids = roleIds.Distinct().ToList();
            if (await _context.Roles.AnyAsync(r => ids.Contains(r.Id) && r.Name == Role.WellKnown.SuperAdmin))
                throw new ForbiddenAccessException("Only a super admin can manage the super admin role.");

            // Approval authority comes from the role itself, so it is not visible in the permission codes below.
            // Steps already waiting count too, even if the configuration has changed since.
            var approverRoles = await _context.ApprovalSteps.Select(s => s.RoleId)
                .Union(_context.DocumentApprovalSteps.Where(s => s.Action == null).Select(s => s.RoleId))
                .Where(id => ids.Contains(id))
                .ToListAsync();
            if (approverRoles.Count > 0 && await _context.UserRoles.CountAsync(r =>
                    r.UserId == _currentUser.UserId && approverRoles.Contains(r.RoleId)) < approverRoles.Count)
                throw new ForbiddenAccessException("Only a super admin or a holder of an approver role can manage it.");

            EnsureCovers(actor, await _context.RolePermissions
                .Where(rp => ids.Contains(rp.RoleId)).Select(rp => rp.Permission.Code).ToListAsync());
        }

        public async Task EnsureCanManageUserAsync(long userId)
        {
            // Read roles directly: an inactive user's effective permissions are empty, yet reactivation restores them.
            await EnsureCanGrantRolesAsync(await _context.UserRoles
                .Where(ur => ur.UserId == userId).Select(ur => ur.RoleId).ToListAsync());
            await EnsureCanGrantPermissionsAsync(await _context.UserPermissionOverrides
                .Where(o => o.UserId == userId && o.IsGranted).Select(o => o.PermissionId).ToListAsync());
        }
    }
}
