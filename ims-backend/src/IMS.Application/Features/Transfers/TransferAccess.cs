using IMS.Application.Common.Exceptions;
using IMS.Application.Common.Interfaces;
using IMS.Application.Contracts.Identity;
using IMS.Domain.Constants;
using IMS.Domain.Entities.Inventory;
using IMS.Domain.Entities.Transfers;
using IMS.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace IMS.Application.Features.Transfers
{
    /// <summary>Who may see, prepare and receive vouchers. Read from the database, so changes apply at once.</summary>
    public class TransferAccess
    {
        private readonly IApplicationDbContext _context;
        private readonly IPermissionService _permissions;
        private readonly ICurrentUserService _currentUser;

        public TransferAccess(IApplicationDbContext context, IPermissionService permissions, ICurrentUserService currentUser)
        {
            _context = context;
            _permissions = permissions;
            _currentUser = currentUser;
        }

        public long UserId => _currentUser.UserId ?? throw new UnauthorizedAccessException();

        public async Task<bool> HasAsync(string module, string action) =>
            await _permissions.HasPermissionAsync(UserId, module, action);

        public async Task EnsureAsync(string module, string action)
        {
            if (!await HasAsync(module, action))
                throw new ForbiddenAccessException();
        }

        public Task EnsureAsync(DocumentType type, string action) => EnsureAsync(Module(type), action);

        public static string Module(DocumentType type) => type switch
        {
            DocumentType.StockIssue => PermissionModules.StockIssue,
            DocumentType.Distribution => PermissionModules.Distribution,
            _ => throw new ArgumentOutOfRangeException(nameof(type))
        };

        /// <summary>
        /// The Main Store is guarded by the module permission alone, a project by the project permission;
        /// a sub-store also needs assignment.
        /// </summary>
        public async Task EnsureCanActOnStoreAsync(long storeId, CancellationToken cancellationToken)
        {
            if ((await _permissions.GetPermissionsAsync(UserId)).IsSuperAdmin) return;
            var type = await _context.Stores.Where(s => s.Id == storeId).Select(s => (StoreType?)s.Type).FirstOrDefaultAsync(cancellationToken);
            if (type == StoreType.Main) return;
            if (type == StoreType.Project)
            {
                if (!await HasAsync(PermissionModules.Project, PermissionActions.View))
                    throw new ForbiddenAccessException("You do not have access to projects.");
                return;
            }
            if (!await _context.UserStores.AnyAsync(u => u.UserId == UserId && u.StoreId == storeId, cancellationToken))
                throw new ForbiddenAccessException("You are not assigned to this store.");
        }

        /// <summary>
        /// Stock issues are visible to everyone with the permission. Distributions are limited to the user's own
        /// stores, unless they may view all stores or have an approval step on the voucher.
        /// </summary>
        public async Task<IQueryable<StockTransfer>> VisibleAsync(DocumentType type)
        {
            await EnsureAsync(type, PermissionActions.View);
            var query = _context.StockTransfers.Where(t => t.Type == type);
            if (type == DocumentType.StockIssue || await HasAsync(PermissionModules.SubStore, PermissionActions.ViewAll))
                return query;

            var userId = UserId;
            var seesProjects = await HasAsync(PermissionModules.Project, PermissionActions.View);
            return query.Where(t =>
                (seesProjects && t.FromStore.Type == StoreType.Project) ||
                _context.UserStores.Any(u => u.UserId == userId && u.StoreId == t.FromStoreId) ||
                _context.DocumentApprovalSteps.Any(s => s.DocumentType == type && s.DocumentId == t.Id && s.Round == t.Round &&
                    _context.UserRoles.Any(r => r.UserId == userId && r.RoleId == s.RoleId)));
        }

        /// <summary>Vouchers the user may receive: for an assigned store, for the user, or for the user's department.</summary>
        public async Task<IQueryable<StockTransfer>> ReceivableAsync()
        {
            var query = _context.StockTransfers.Where(t => t.DispatchedAt != null);
            if ((await _permissions.GetPermissionsAsync(UserId)).IsSuperAdmin) return query;

            var userId = UserId;
            return query.Where(t =>
                (t.ToStoreId != null && _context.UserStores.Any(u => u.UserId == userId && u.StoreId == t.ToStoreId)) ||
                t.RecipientUserId == userId ||
                (t.RecipientDepartmentId != null &&
                 _context.Users.Any(u => u.Id == userId && u.DepartmentId == t.RecipientDepartmentId)));
        }

        public async Task<StockTransfer> LoadAsync(DocumentType type, long id, CancellationToken cancellationToken) =>
            await _context.StockTransfers.Include(t => t.Items)
                .FirstOrDefaultAsync(t => t.Id == id && t.Type == type, cancellationToken)
            ?? throw new NotFoundException("Voucher", id);

        public static void EnsureVersion(StockTransfer transfer, int version)
        {
            if (transfer.Version != version)
                throw new BadRequestException("The voucher was changed by someone else. Please reload and try again.");
        }

        /// <summary>Moves pieces that are exactly where they are expected to be; anything else fails the whole operation.</summary>
        public async Task MoveSerialsAsync(long lotId, IReadOnlyCollection<string> serials, long? fromStoreId,
            StockCondition fromCondition, long? toStoreId, StockCondition toCondition, CancellationToken cancellationToken)
        {
            if (serials.Count == 0) return;
            var moved = await _context.ItemSerials
                .Where(s => s.LotId == lotId && s.StoreId == fromStoreId && s.Condition == fromCondition && serials.Contains(s.SerialNo))
                .ExecuteUpdateAsync(s => s
                    .SetProperty(x => x.StoreId, toStoreId)
                    .SetProperty(x => x.Condition, toCondition), cancellationToken);
            if (moved != serials.Count)
                throw new BadRequestException("One or more serial numbers are not available.");
        }

        public static List<string> NormalizeSerials(IEnumerable<string> serials)
        {
            var list = serials.Select(s => s.Trim().ToUpperInvariant()).ToList();
            if (list.Distinct().Count() != list.Count)
                throw new BadRequestException("A serial number is repeated.");
            return list;
        }

        public static void EnsureQuantity(decimal quantity, StockLot lot, int serialCount)
        {
            if (quantity != Math.Round(quantity, lot.Item.BaseUnit.AllowsDecimal ? 3 : 0))
                throw new BadRequestException($"{lot.Item.Name}: invalid quantity for {lot.Item.BaseUnit.Name}.");
            if (serialCount != (lot.Item.TrackingMode == TrackingMode.Serial ? quantity : 0))
                throw new BadRequestException(lot.Item.TrackingMode == TrackingMode.Serial
                    ? $"{lot.Item.Name}: select exactly {quantity:0} serial numbers."
                    : $"{lot.Item.Name} is not serial tracked.");
        }
    }
}
