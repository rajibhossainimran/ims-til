using IMS.Domain.Entities;
using IMS.Domain.Entities.Organization;
using IMS.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace IMS.Infrastructure.Persistence.Configurations.Organization
{
    public class DepartmentConfiguration : IEntityTypeConfiguration<Department>
    {
        public void Configure(EntityTypeBuilder<Department> builder)
        {
            builder.ToTable("departments");
            builder.Property(x => x.Code).HasMaxLength(30);
            builder.Property(x => x.Name).HasMaxLength(200);
            builder.HasIndex(x => x.Code).IsUnique();
        }
    }

    public class StoreConfiguration : IEntityTypeConfiguration<Store>
    {
        public void Configure(EntityTypeBuilder<Store> builder)
        {
            builder.ToTable("stores");
            builder.Property(x => x.Code).HasMaxLength(30);
            builder.Property(x => x.Name).HasMaxLength(200);
            builder.HasIndex(x => x.Code).IsUnique();
            // Only one Main Store can exist.
            builder.HasIndex(x => x.Type).IsUnique().HasFilter($"\"Type\" = {(int)StoreType.Main}");
            builder.HasOne(x => x.Department).WithMany().HasForeignKey(x => x.DepartmentId).OnDelete(DeleteBehavior.Restrict);
        }
    }

    public class UserStoreConfiguration : IEntityTypeConfiguration<UserStore>
    {
        public void Configure(EntityTypeBuilder<UserStore> builder)
        {
            builder.ToTable("user_stores");
            builder.HasKey(x => new { x.UserId, x.StoreId });
        }
    }

    public class AuditLogConfiguration : IEntityTypeConfiguration<AuditLog>
    {
        public void Configure(EntityTypeBuilder<AuditLog> builder)
        {
            builder.ToTable("audit_logs");
            builder.Property(x => x.ChangesJson).HasColumnType("jsonb");
            builder.HasIndex(x => new { x.EntityType, x.EntityKey });
            builder.HasIndex(x => x.Timestamp);
        }
    }
}
