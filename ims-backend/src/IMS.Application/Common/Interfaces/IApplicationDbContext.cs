using IMS.Domain.Entities;
using IMS.Domain.Entities.Approvals;
using IMS.Domain.Entities.Catalog;
using IMS.Domain.Entities.Identity;
using IMS.Domain.Entities.Inventory;
using IMS.Domain.Entities.Organization;
using IMS.Domain.Entities.Purchasing;
using IMS.Domain.Entities.Transfers;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace IMS.Application.Common.Interfaces
{
    public interface IApplicationDbContext
    {
        // Identity
        DbSet<User> Users { get; }
        DbSet<Role> Roles { get; }
        DbSet<Permission> Permissions { get; }
        DbSet<UserRole> UserRoles { get; }
        DbSet<RolePermission> RolePermissions { get; }
        DbSet<UserPermissionOverride> UserPermissionOverrides { get; }

        // Organization
        DbSet<Department> Departments { get; }
        DbSet<Store> Stores { get; }
        DbSet<UserStore> UserStores { get; }
        DbSet<ProjectMember> ProjectMembers { get; }

        // Catalog
        DbSet<Category> Categories { get; }
        DbSet<Brand> Brands { get; }
        DbSet<Unit> Units { get; }
        DbSet<Item> Items { get; }
        DbSet<ItemUnit> ItemUnits { get; }

        // Purchasing
        DbSet<Supplier> Suppliers { get; }
        DbSet<Purchase> Purchases { get; }
        DbSet<PurchaseItem> PurchaseItems { get; }
        DbSet<PurchaseDocument> PurchaseDocuments { get; }
        DbSet<PurchaseEditHistory> PurchaseEditHistories { get; }
        DbSet<ApplicationSetting> ApplicationSettings { get; }

        // Approvals
        DbSet<ApprovalStep> ApprovalSteps { get; }
        DbSet<ApprovalApprover> ApprovalApprovers { get; }
        DbSet<DocumentApprovalStep> DocumentApprovalSteps { get; }
        DbSet<ApprovalHistory> ApprovalHistories { get; }

        // Inventory
        DbSet<StockLot> StockLots { get; }
        DbSet<StockBalance> StockBalances { get; }
        DbSet<StockLedgerEntry> StockLedger { get; }
        DbSet<ItemSerial> ItemSerials { get; }

        // Transfers
        DbSet<StockTransfer> StockTransfers { get; }
        DbSet<StockTransferItem> StockTransferItems { get; }
        DbSet<Receipt> Receipts { get; }
        DbSet<ReceiptItem> ReceiptItems { get; }
        DbSet<ShortageResolution> ShortageResolutions { get; }
        DbSet<DamageResolution> DamageResolutions { get; }
        DbSet<StockReturn> StockReturns { get; }
        DbSet<StockReturnItem> StockReturnItems { get; }

        DbSet<AuditLog> AuditLogs { get; }

        Task<int> SaveChangesAsync(CancellationToken cancellationToken);

        DatabaseFacade Database { get; }

        /// <summary>Commits when the action succeeds and rolls everything back when it throws.</summary>
        Task<T> ExecuteInTransactionAsync<T>(Func<Task<T>> action, CancellationToken cancellationToken);
    }
}
