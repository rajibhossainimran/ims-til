using IMS.Domain.Entities.Transfers;
using IMS.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace IMS.Infrastructure.Persistence.Configurations.Transfers
{
    public class StockTransferConfiguration : IEntityTypeConfiguration<StockTransfer>
    {
        public void Configure(EntityTypeBuilder<StockTransfer> builder)
        {
            builder.ToTable("stock_transfers", t => t.HasCheckConstraint("CK_stock_transfers_Recipient",
                $"(\"Type\" = {(int)DocumentType.StockIssue} AND num_nonnulls(\"ToStoreId\") = 1 AND num_nonnulls(\"RecipientUserId\", \"RecipientDepartmentId\") = 0)" +
                $" OR (\"Type\" = {(int)DocumentType.Distribution} AND num_nonnulls(\"ToStoreId\") = 0 AND num_nonnulls(\"RecipientUserId\", \"RecipientDepartmentId\") = 1)"));
            builder.Property(x => x.VoucherNo).HasMaxLength(50);
            builder.Property(x => x.Remarks).HasMaxLength(1000);
            builder.Property(x => x.Version).IsConcurrencyToken();
            builder.HasIndex(x => x.VoucherNo).IsUnique();
            builder.HasIndex(x => new { x.Type, x.Status });
            builder.HasOne(x => x.FromStore).WithMany().HasForeignKey(x => x.FromStoreId).OnDelete(DeleteBehavior.Restrict);
            builder.HasOne(x => x.ToStore).WithMany().HasForeignKey(x => x.ToStoreId).OnDelete(DeleteBehavior.Restrict);
            builder.HasOne(x => x.Approver).WithMany().HasForeignKey(x => x.ApproverId).OnDelete(DeleteBehavior.Restrict);
            builder.HasOne(x => x.RecipientUser).WithMany().HasForeignKey(x => x.RecipientUserId).OnDelete(DeleteBehavior.Restrict);
            builder.HasOne(x => x.RecipientDepartment).WithMany().HasForeignKey(x => x.RecipientDepartmentId).OnDelete(DeleteBehavior.Restrict);
        }
    }

    public class StockTransferItemConfiguration : IEntityTypeConfiguration<StockTransferItem>
    {
        public void Configure(EntityTypeBuilder<StockTransferItem> builder)
        {
            builder.ToTable("stock_transfer_items", t => t.HasCheckConstraint("CK_stock_transfer_items_Quantity",
                "\"Quantity\" > 0 AND \"GoodQuantity\" >= 0 AND \"DamagedQuantity\" >= 0 AND \"ShortQuantity\" >= 0" +
                " AND \"GoodQuantity\" + \"DamagedQuantity\" + \"ShortQuantity\" <= \"Quantity\""));
            builder.Ignore(x => x.InTransit);
            builder.Ignore(x => x.IsReleased);
            builder.Property(x => x.Quantity).HasPrecision(18, 3);
            builder.Property(x => x.GoodQuantity).HasPrecision(18, 3);
            builder.Property(x => x.DamagedQuantity).HasPrecision(18, 3);
            builder.Property(x => x.ShortQuantity).HasPrecision(18, 3);
            builder.HasIndex(x => new { x.TransferId, x.LotId }).IsUnique();
            builder.HasOne(x => x.Transfer).WithMany(x => x.Items).HasForeignKey(x => x.TransferId).OnDelete(DeleteBehavior.Cascade);
            builder.HasOne(x => x.Item).WithMany().HasForeignKey(x => x.ItemId).OnDelete(DeleteBehavior.Restrict);
            builder.HasOne(x => x.Lot).WithMany().HasForeignKey(x => x.LotId).OnDelete(DeleteBehavior.Restrict);
        }
    }

    public class ReceiptConfiguration : IEntityTypeConfiguration<Receipt>
    {
        public void Configure(EntityTypeBuilder<Receipt> builder)
        {
            builder.ToTable("receipts");
            builder.Property(x => x.ReceiptNo).HasMaxLength(50);
            builder.Property(x => x.Remarks).HasMaxLength(1000);
            builder.HasIndex(x => x.ReceiptNo).IsUnique();
            builder.HasOne(x => x.Transfer).WithMany().HasForeignKey(x => x.TransferId).OnDelete(DeleteBehavior.Restrict);
        }
    }

    public class ReceiptItemConfiguration : IEntityTypeConfiguration<ReceiptItem>
    {
        public void Configure(EntityTypeBuilder<ReceiptItem> builder)
        {
            builder.ToTable("receipt_items", t => t.HasCheckConstraint("CK_receipt_items_Resolved",
                "\"ResolvedShortQuantity\" >= 0 AND \"ResolvedShortQuantity\" <= \"ShortQuantity\""));
            builder.Property(x => x.GoodQuantity).HasPrecision(18, 3);
            builder.Property(x => x.DamagedQuantity).HasPrecision(18, 3);
            builder.Property(x => x.ShortQuantity).HasPrecision(18, 3);
            // Concurrency token: two people cannot settle the same shortage.
            builder.Property(x => x.ResolvedShortQuantity).HasPrecision(18, 3).IsConcurrencyToken();
            builder.Property(x => x.Remarks).HasMaxLength(1000);
            builder.HasOne(x => x.Receipt).WithMany(x => x.Items).HasForeignKey(x => x.ReceiptId).OnDelete(DeleteBehavior.Cascade);
            builder.HasOne(x => x.TransferItem).WithMany(x => x.Receipts).HasForeignKey(x => x.TransferItemId).OnDelete(DeleteBehavior.Restrict);
        }
    }

    public class ShortageResolutionConfiguration : IEntityTypeConfiguration<ShortageResolution>
    {
        public void Configure(EntityTypeBuilder<ShortageResolution> builder)
        {
            builder.ToTable("shortage_resolutions");
            builder.Property(x => x.Quantity).HasPrecision(18, 3);
            builder.Property(x => x.Remarks).HasMaxLength(1000);
            builder.HasOne(x => x.ReceiptItem).WithMany(x => x.Resolutions).HasForeignKey(x => x.ReceiptItemId).OnDelete(DeleteBehavior.Restrict);
        }
    }

    public class DamageResolutionConfiguration : IEntityTypeConfiguration<DamageResolution>
    {
        public void Configure(EntityTypeBuilder<DamageResolution> builder)
        {
            builder.ToTable("damage_resolutions");
            builder.Property(x => x.Quantity).HasPrecision(18, 3);
            builder.Property(x => x.Remarks).HasMaxLength(1000);
            builder.HasOne(x => x.Store).WithMany().HasForeignKey(x => x.StoreId).OnDelete(DeleteBehavior.Restrict);
            builder.HasOne(x => x.Lot).WithMany().HasForeignKey(x => x.LotId).OnDelete(DeleteBehavior.Restrict);
        }
    }

    public class StockReturnConfiguration : IEntityTypeConfiguration<StockReturn>
    {
        public void Configure(EntityTypeBuilder<StockReturn> builder)
        {
            builder.ToTable("stock_returns", t => t.HasCheckConstraint("CK_stock_returns_Source",
                $"(\"Source\" = {(int)ReturnSource.SubStore} AND num_nonnulls(\"SourceStoreId\") = 1 AND num_nonnulls(\"SourceUserId\", \"SourceDepartmentId\", \"SourceName\") = 0)" +
                $" OR (\"Source\" = {(int)ReturnSource.User} AND num_nonnulls(\"SourceUserId\") = 1 AND num_nonnulls(\"SourceStoreId\", \"SourceDepartmentId\", \"SourceName\") = 0)" +
                $" OR (\"Source\" = {(int)ReturnSource.Department} AND num_nonnulls(\"SourceDepartmentId\") = 1 AND num_nonnulls(\"SourceStoreId\", \"SourceUserId\", \"SourceName\") = 0)" +
                $" OR (\"Source\" = {(int)ReturnSource.External} AND num_nonnulls(\"SourceName\") = 1 AND num_nonnulls(\"SourceStoreId\", \"SourceUserId\", \"SourceDepartmentId\") = 0)"));
            builder.Property(x => x.ReturnNo).HasMaxLength(50);
            builder.Property(x => x.SourceName).HasMaxLength(200);
            builder.Property(x => x.Remarks).HasMaxLength(1000);
            builder.HasIndex(x => x.ReturnNo).IsUnique();
            builder.HasIndex(x => new { x.StoreId, x.CreatedAt });
            builder.HasOne(x => x.Store).WithMany().HasForeignKey(x => x.StoreId).OnDelete(DeleteBehavior.Restrict);
            builder.HasOne(x => x.SourceStore).WithMany().HasForeignKey(x => x.SourceStoreId).OnDelete(DeleteBehavior.Restrict);
            builder.HasOne(x => x.SourceUser).WithMany().HasForeignKey(x => x.SourceUserId).OnDelete(DeleteBehavior.Restrict);
            builder.HasOne(x => x.SourceDepartment).WithMany().HasForeignKey(x => x.SourceDepartmentId).OnDelete(DeleteBehavior.Restrict);
        }
    }

    public class StockReturnItemConfiguration : IEntityTypeConfiguration<StockReturnItem>
    {
        public void Configure(EntityTypeBuilder<StockReturnItem> builder)
        {
            builder.ToTable("stock_return_items", t => t.HasCheckConstraint("CK_stock_return_items_Quantity", "\"Quantity\" > 0"));
            builder.Property(x => x.Quantity).HasPrecision(18, 3);
            builder.Property(x => x.Remarks).HasMaxLength(1000);
            builder.HasIndex(x => new { x.ReturnId, x.LotId, x.Condition }).IsUnique();
            builder.HasOne(x => x.Return).WithMany(x => x.Items).HasForeignKey(x => x.ReturnId).OnDelete(DeleteBehavior.Cascade);
            builder.HasOne(x => x.Item).WithMany().HasForeignKey(x => x.ItemId).OnDelete(DeleteBehavior.Restrict);
            builder.HasOne(x => x.Lot).WithMany().HasForeignKey(x => x.LotId).OnDelete(DeleteBehavior.Restrict);
        }
    }
}
