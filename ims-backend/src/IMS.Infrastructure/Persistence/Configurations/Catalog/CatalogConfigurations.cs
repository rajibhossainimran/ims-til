using IMS.Domain.Entities.Catalog;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace IMS.Infrastructure.Persistence.Configurations.Catalog
{
    public class BrandConfiguration : IEntityTypeConfiguration<Brand>
    {
        public void Configure(EntityTypeBuilder<Brand> builder)
        {
            builder.ToTable("brands");
            builder.Property(x => x.Name).HasMaxLength(200);
            builder.HasIndex(x => x.Name).IsUnique();
        }
    }

    public class CategoryConfiguration : IEntityTypeConfiguration<Category>
    {
        public void Configure(EntityTypeBuilder<Category> builder)
        {
            builder.ToTable("categories");
            builder.Property(x => x.Code).HasMaxLength(30);
            builder.Property(x => x.Name).HasMaxLength(200);
            builder.HasIndex(x => x.Code).IsUnique();
        }
    }

    public class UnitConfiguration : IEntityTypeConfiguration<Unit>
    {
        public void Configure(EntityTypeBuilder<Unit> builder)
        {
            builder.ToTable("units");
            builder.Property(x => x.Code).HasMaxLength(30);
            builder.Property(x => x.Name).HasMaxLength(200);
            builder.HasIndex(x => x.Code).IsUnique();
        }
    }

    public class ItemConfiguration : IEntityTypeConfiguration<Item>
    {
        public void Configure(EntityTypeBuilder<Item> builder)
        {
            builder.ToTable("items", t => t.HasCheckConstraint("CK_items_MinimumStock", "\"MinimumStock\" >= 0"));
            builder.Property(x => x.Sku).HasMaxLength(50);
            builder.Property(x => x.Name).HasMaxLength(200);
            builder.Property(x => x.Description).HasMaxLength(1000);
            builder.Property(x => x.MinimumStock).HasPrecision(18, 3);
            builder.HasIndex(x => x.Sku).IsUnique();
            builder.HasIndex(x => x.Name);
            builder.HasOne(x => x.Category).WithMany(x => x.Items).HasForeignKey(x => x.CategoryId).OnDelete(DeleteBehavior.Restrict);
            builder.HasOne(x => x.BaseUnit).WithMany().HasForeignKey(x => x.BaseUnitId).OnDelete(DeleteBehavior.Restrict);
        }
    }

    public class ItemUnitConfiguration : IEntityTypeConfiguration<ItemUnit>
    {
        public void Configure(EntityTypeBuilder<ItemUnit> builder)
        {
            builder.ToTable("item_units", t => t.HasCheckConstraint("CK_item_units_Factor", "\"Factor\" > 0"));
            builder.HasKey(x => new { x.ItemId, x.UnitId });
            builder.Property(x => x.Factor).HasPrecision(18, 3);
            builder.HasOne(x => x.Item).WithMany(x => x.AlternateUnits).HasForeignKey(x => x.ItemId).OnDelete(DeleteBehavior.Cascade);
            builder.HasOne(x => x.Unit).WithMany().HasForeignKey(x => x.UnitId).OnDelete(DeleteBehavior.Restrict);
        }
    }
}
