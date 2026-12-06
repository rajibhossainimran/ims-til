using IMS.Application.Common.Exceptions;
using IMS.Application.Common.Interfaces;
using IMS.Application.Contracts.Identity;
using IMS.Domain.Constants;
using IMS.Domain.Entities.Organization;
using IMS.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace IMS.Infrastructure.Identity
{
    public class StoreAccess : IStoreAccess
    {
        private readonly IApplicationDbContext _context;
        private readonly IPermissionService _permissions;
        private readonly ICurrentUserService _currentUser;

        public StoreAccess(IApplicationDbContext context, IPermissionService permissions, ICurrentUserService currentUser)
        {
            _context = context;
            _permissions = permissions;
            _currentUser = currentUser;
        }

        public async Task EnsureCanViewAsync(long storeId, CancellationToken cancellationToken)
        {
            var userId = _currentUser.UserId ?? throw new UnauthorizedAccessException();
            var permissions = await _permissions.GetPermissionsAsync(userId);
            bool Has(string module, string action) => permissions.Allows(PermissionCatalog.Code(module, action));

            var store = await _context.Stores.AsNoTracking().FirstOrDefaultAsync(s => s.Id == storeId, cancellationToken);
            var allowed = store switch
            {
                null => false,
                { Type: StoreType.Main } => Has(PermissionModules.MainStore, PermissionActions.View),
                { Type: StoreType.Project } => Has(PermissionModules.Project, PermissionActions.View),
                _ => Has(PermissionModules.SubStore, PermissionActions.ViewAll) ||
                     (Has(PermissionModules.SubStore, PermissionActions.View) &&
                      await _context.UserStores.AnyAsync(u => u.UserId == userId && u.StoreId == storeId, cancellationToken))
            };
            if (allowed) return;

            // Super admins learn that a store is missing; for everyone else missing and forbidden look the same.
            if (store == null && permissions.IsSuperAdmin)
                throw new NotFoundException(nameof(Store), storeId);
            throw new ForbiddenAccessException("You do not have access to this store.");
        }
    }
}
