using IMS.Domain.Entities.Inventory;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace IMS.Infrastructure.Persistence.Configurations.Inventory
{
    public class StockLotConfiguration : IEntityTypeConfiguration<StockLot>
    {
        public void Configure(EntityTypeBuilder<StockLot> builder)
        {
            builder.ToTable("stock_lots");
            builder.Property(x => x.LotNo).HasMaxLength(80);
            builder.Property(x => x.BatchNo).HasMaxLength(100);
            builder.Property(x => x.UnitCost).HasPrecision(18, 6);
            builder.HasIndex(x => x.LotNo).IsUnique();
            // A purchase line can become stock only once.
            builder.HasIndex(x => x.PurchaseItemId).IsUnique();
            builder.HasOne(x => x.Item).WithMany().HasForeignKey(x => x.ItemId).OnDelete(DeleteBehavior.Restrict);
            builder.HasOne(x => x.PurchaseItem).WithMany().HasForeignKey(x => x.PurchaseItemId).OnDelete(DeleteBehavior.Restrict);
        }
    }

    public class StockBalanceConfiguration : IEntityTypeConfiguration<StockBalance>
    {
        public void Configure(EntityTypeBuilder<StockBalance> builder)
        {
            builder.ToTable("stock_balances", t => t.HasCheckConstraint("CK_stock_balances_Quantity", "\"Quantity\" >= 0"));
            builder.HasKey(x => new { x.StoreId, x.LotId, x.Condition });
            builder.Property(x => x.Quantity).HasPrecision(18, 3);
            builder.HasOne(x => x.Store).WithMany().HasForeignKey(x => x.StoreId).OnDelete(DeleteBehavior.Restrict);
            builder.HasOne(x => x.Lot).WithMany().HasForeignKey(x => x.LotId).OnDelete(DeleteBehavior.Restrict);
        }
    }

    public class StockLedgerEntryConfiguration : IEntityTypeConfiguration<StockLedgerEntry>
    {
        public void Configure(EntityTypeBuilder<StockLedgerEntry> builder)
        {
            builder.ToTable("stock_ledger");
            builder.Property(x => x.Quantity).HasPrecision(18, 3);
            builder.Property(x => x.BalanceAfter).HasPrecision(18, 3);
            builder.Property(x => x.DocumentNo).HasMaxLength(80);
            builder.Property(x => x.Remarks).HasMaxLength(1000);
            builder.HasIndex(x => new { x.MovementType, x.SourceLineId, x.StoreId, x.LotId, x.Condition }).IsUnique();
            builder.HasIndex(x => new { x.StoreId, x.PostedAt });
            builder.HasOne(x => x.Store).WithMany().HasForeignKey(x => x.StoreId).OnDelete(DeleteBehavior.Restrict);
            builder.HasOne(x => x.Lot).WithMany().HasForeignKey(x => x.LotId).OnDelete(DeleteBehavior.Restrict);
        }
    }

    public class ItemSerialConfiguration : IEntityTypeConfiguration<ItemSerial>
    {
        public void Configure(EntityTypeBuilder<ItemSerial> builder)
        {
            builder.ToTable("item_serials");
            builder.Property(x => x.SerialNo).HasMaxLength(100);
            builder.HasIndex(x => new { x.ItemId, x.SerialNo }).IsUnique();
            builder.HasOne(x => x.Item).WithMany().HasForeignKey(x => x.ItemId).OnDelete(DeleteBehavior.Restrict);
            builder.HasOne(x => x.Lot).WithMany().HasForeignKey(x => x.LotId).OnDelete(DeleteBehavior.Restrict);
            builder.HasOne(x => x.Store).WithMany().HasForeignKey(x => x.StoreId).OnDelete(DeleteBehavior.Restrict);
        }
    }
}
