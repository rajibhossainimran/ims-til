using IMS.Application.Common.Interfaces;
using IMS.Application.Contracts.Identity;
using IMS.Domain.Constants;
using IMS.Domain.Entities.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace IMS.Infrastructure.Identity
{
    public class PermissionService : IPermissionService
    {
        private static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(10);

        private readonly IApplicationDbContext _context;
        private readonly IMemoryCache _cache;

        public PermissionService(IApplicationDbContext context, IMemoryCache cache)
        {
            _context = context;
            _cache = cache;
        }

        private static string CacheKey(long userId) => $"permissions:{userId}";

        public async Task<bool> HasPermissionAsync(long userId, string module, string action) =>
            (await GetPermissionsAsync(userId)).Allows(PermissionCatalog.Code(module, action));

        public async Task<PermissionSnapshot> GetPermissionsAsync(long userId)
        {
            if (_cache.TryGetValue(CacheKey(userId), out PermissionSnapshot? cached))
                return cached!;

            var snapshot = await LoadAsync(userId);
            _cache.Set(CacheKey(userId), snapshot, CacheDuration);
            return snapshot;
        }

        private async Task<PermissionSnapshot> LoadAsync(long userId)
        {
            // A deactivated user may still hold an unexpired access token.
            if (!await _context.Users.AnyAsync(u => u.Id == userId && u.IsActive))
                return new PermissionSnapshot(false, new HashSet<string>());

            if (await _context.UserRoles.AnyAsync(ur => ur.UserId == userId && ur.Role.Name == Role.WellKnown.SuperAdmin))
                return new PermissionSnapshot(true, new HashSet<string>());

            var codes = (await _context.UserRoles
                .Where(ur => ur.UserId == userId)
                .SelectMany(ur => ur.Role.RolePermissions)
                .Select(rp => rp.Permission.Code)
                .ToListAsync()).ToHashSet();

            var overrides = await _context.UserPermissionOverrides
                .Where(o => o.UserId == userId)
                .Select(o => new { o.IsGranted, o.Permission.Code })
                .ToListAsync();
            codes.UnionWith(overrides.Where(o => o.IsGranted).Select(o => o.Code));
            codes.ExceptWith(overrides.Where(o => !o.IsGranted).Select(o => o.Code));

            return new PermissionSnapshot(false, codes);
        }

        public async Task InvalidateCacheForRoleAsync(long roleId)
        {
            var userIds = await _context.UserRoles.Where(ur => ur.RoleId == roleId).Select(ur => ur.UserId).ToListAsync();
            userIds.ForEach(InvalidateCacheForUser);
        }

        public void InvalidateCacheForUser(long userId) => _cache.Remove(CacheKey(userId));
    }
}
