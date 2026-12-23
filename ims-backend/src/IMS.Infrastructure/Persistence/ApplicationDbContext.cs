using System.Reflection;
using IMS.Application.Common.Interfaces;
using IMS.Domain.Entities;
using IMS.Domain.Entities.Approvals;
using IMS.Domain.Entities.Catalog;
using IMS.Domain.Entities.Identity;
using IMS.Domain.Entities.Inventory;
using IMS.Domain.Entities.Organization;
using IMS.Domain.Entities.Purchasing;
using IMS.Domain.Entities.Transfers;
using Microsoft.EntityFrameworkCore;

namespace IMS.Infrastructure.Persistence
{
    public class ApplicationDbContext : DbContext, IApplicationDbContext
    {
        public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options) : base(options)
        {
        }

        // Identity
        public DbSet<User> Users => Set<User>();
        public DbSet<Role> Roles => Set<Role>();
        public DbSet<Permission> Permissions => Set<Permission>();
        public DbSet<UserRole> UserRoles => Set<UserRole>();
        public DbSet<RolePermission> RolePermissions => Set<RolePermission>();
        public DbSet<UserPermissionOverride> UserPermissionOverrides => Set<UserPermissionOverride>();

        // Organization
        public DbSet<Department> Departments => Set<Department>();
        public DbSet<Store> Stores => Set<Store>();
        public DbSet<UserStore> UserStores => Set<UserStore>();
        public DbSet<ProjectMember> ProjectMembers => Set<ProjectMember>();

        // Catalog
        public DbSet<Category> Categories => Set<Category>();
        public DbSet<Brand> Brands => Set<Brand>();
        public DbSet<Unit> Units => Set<Unit>();
        public DbSet<Item> Items => Set<Item>();
        public DbSet<ItemUnit> ItemUnits => Set<ItemUnit>();

        // Purchasing
        public DbSet<Supplier> Suppliers => Set<Supplier>();
        public DbSet<Purchase> Purchases => Set<Purchase>();
        public DbSet<PurchaseItem> PurchaseItems => Set<PurchaseItem>();
        public DbSet<PurchaseDocument> PurchaseDocuments => Set<PurchaseDocument>();
        public DbSet<PurchaseEditHistory> PurchaseEditHistories => Set<PurchaseEditHistory>();
        public DbSet<ApplicationSetting> ApplicationSettings => Set<ApplicationSetting>();

        // Approvals
        public DbSet<ApprovalStep> ApprovalSteps => Set<ApprovalStep>();
        public DbSet<ApprovalApprover> ApprovalApprovers => Set<ApprovalApprover>();
        public DbSet<DocumentApprovalStep> DocumentApprovalSteps => Set<DocumentApprovalStep>();
        public DbSet<ApprovalHistory> ApprovalHistories => Set<ApprovalHistory>();

        // Inventory
        public DbSet<StockLot> StockLots => Set<StockLot>();
        public DbSet<StockBalance> StockBalances => Set<StockBalance>();
        public DbSet<StockLedgerEntry> StockLedger => Set<StockLedgerEntry>();
        public DbSet<ItemSerial> ItemSerials => Set<ItemSerial>();

        // Transfers
        public DbSet<StockTransfer> StockTransfers => Set<StockTransfer>();
        public DbSet<StockTransferItem> StockTransferItems => Set<StockTransferItem>();
        public DbSet<Receipt> Receipts => Set<Receipt>();
        public DbSet<ReceiptItem> ReceiptItems => Set<ReceiptItem>();
        public DbSet<ShortageResolution> ShortageResolutions => Set<ShortageResolution>();
        public DbSet<DamageResolution> DamageResolutions => Set<DamageResolution>();
        public DbSet<StockReturn> StockReturns => Set<StockReturn>();
        public DbSet<StockReturnItem> StockReturnItems => Set<StockReturnItem>();

        public DbSet<AuditLog> AuditLogs => Set<AuditLog>();

        public async Task<T> ExecuteInTransactionAsync<T>(Func<Task<T>> action, CancellationToken cancellationToken)
        {
            if (!Database.IsRelational()) // the in-memory provider used by unit tests
                return await action();

            await using var transaction = await Database.BeginTransactionAsync(cancellationToken);
            var result = await action();
            await transaction.CommitAsync(cancellationToken);
            return result;
        }

        protected override void OnModelCreating(ModelBuilder builder)
        {
            base.OnModelCreating(builder);

            // HiLo gives new rows their id before saving, so the audit row is written in the same transaction.
            builder.UseHiLo();

            // One IEntityTypeConfiguration per entity, in Persistence/Configurations/<Area>.
            builder.ApplyConfigurationsFromAssembly(Assembly.GetExecutingAssembly());
        }
    }
}
