using IMS.Domain.Entities.Approvals;
using IMS.Domain.Entities.Purchasing;
using IMS.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace IMS.Infrastructure.Persistence.Configurations.Purchasing
{
    public class SupplierConfiguration : IEntityTypeConfiguration<Supplier>
    {
        public void Configure(EntityTypeBuilder<Supplier> builder)
        {
            builder.ToTable("suppliers");
            builder.Property(x => x.Name).HasMaxLength(200);
            builder.Property(x => x.ContactPerson).HasMaxLength(200);
            builder.Property(x => x.Phone).HasMaxLength(30);
            builder.Property(x => x.Email).HasMaxLength(200);
            builder.Property(x => x.Address).HasMaxLength(500);
            builder.HasIndex(x => x.Name).IsUnique();
        }
    }

    public class PurchaseConfiguration : IEntityTypeConfiguration<Purchase>
    {
        public void Configure(EntityTypeBuilder<Purchase> builder)
        {
            builder.ToTable("purchases");
            builder.Property(x => x.ReferenceNo).HasMaxLength(50);
            builder.Property(x => x.SupplierInvoiceNo).HasMaxLength(100);
            builder.Property(x => x.Remarks).HasMaxLength(1000);
            builder.Property(x => x.Version).IsConcurrencyToken();
            builder.HasIndex(x => x.ReferenceNo).IsUnique();
            builder.HasIndex(x => x.Status);
            // The same supplier invoice cannot add stock twice; a rejected entry may be entered again.
            builder.HasIndex(x => new { x.SupplierId, x.SupplierInvoiceNo }).IsUnique()
                .HasFilter($"\"Status\" <> {(int)PurchaseStatus.Rejected}");
            builder.HasOne(x => x.Supplier).WithMany().HasForeignKey(x => x.SupplierId).OnDelete(DeleteBehavior.Restrict);
            builder.HasOne(x => x.ProjectStore).WithMany().HasForeignKey(x => x.ProjectStoreId).OnDelete(DeleteBehavior.Restrict);
        }
    }

    public class PurchaseItemConfiguration : IEntityTypeConfiguration<PurchaseItem>
    {
        public void Configure(EntityTypeBuilder<PurchaseItem> builder)
        {
            builder.ToTable("purchase_items", t => t.HasCheckConstraint("CK_purchase_items_Quantity",
                "\"Quantity\" > 0 AND \"BaseQuantity\" > 0 AND \"UnitPrice\" >= 0"));
            builder.Property(x => x.Quantity).HasPrecision(18, 3);
            builder.Property(x => x.Factor).HasPrecision(18, 3);
            builder.Property(x => x.BaseQuantity).HasPrecision(18, 3);
            builder.Property(x => x.UnitPrice).HasPrecision(18, 8);
            builder.Property(x => x.LineTotal).HasPrecision(18, 2);
            builder.Property(x => x.BatchNo).HasMaxLength(100);
            builder.Property(x => x.Remarks).HasMaxLength(1000);
            builder.HasOne(x => x.Purchase).WithMany(x => x.Items).HasForeignKey(x => x.PurchaseId).OnDelete(DeleteBehavior.Cascade);
            builder.HasOne(x => x.Item).WithMany().HasForeignKey(x => x.ItemId).OnDelete(DeleteBehavior.Restrict);
            builder.HasOne(x => x.Unit).WithMany().HasForeignKey(x => x.UnitId).OnDelete(DeleteBehavior.Restrict);
            builder.HasOne(x => x.Supplier).WithMany().HasForeignKey(x => x.SupplierId).OnDelete(DeleteBehavior.Restrict);
        }
    }

    public class PurchaseDocumentConfiguration : IEntityTypeConfiguration<PurchaseDocument>
    {
        public void Configure(EntityTypeBuilder<PurchaseDocument> builder)
        {
            builder.ToTable("purchase_documents");
            builder.Property(x => x.FileName).HasMaxLength(255);
            builder.Property(x => x.StoredName).HasMaxLength(100);
        }
    }

    public class PurchaseEditHistoryConfiguration : IEntityTypeConfiguration<PurchaseEditHistory>
    {
        public void Configure(EntityTypeBuilder<PurchaseEditHistory> builder)
        {
            builder.ToTable("purchase_edit_histories");
            builder.Property(x => x.FieldName).HasMaxLength(200);
            builder.Property(x => x.PreviousValue).HasMaxLength(4000);
            builder.Property(x => x.UpdatedValue).HasMaxLength(4000);
            builder.Property(x => x.EditedByName).HasMaxLength(200);
            builder.HasOne(x => x.Purchase).WithMany(x => x.EditHistory).HasForeignKey(x => x.PurchaseId).OnDelete(DeleteBehavior.Cascade);
        }
    }

    public class ApplicationSettingConfiguration : IEntityTypeConfiguration<ApplicationSetting>
    {
        public void Configure(EntityTypeBuilder<ApplicationSetting> builder)
        {
            builder.ToTable("application_settings");
            builder.Property(x => x.Key).HasMaxLength(200);
            builder.Property(x => x.Value).HasMaxLength(4000);
            builder.HasIndex(x => x.Key).IsUnique();
        }
    }

    public class NumberSequenceConfiguration : IEntityTypeConfiguration<NumberSequence>
    {
        public void Configure(EntityTypeBuilder<NumberSequence> builder)
        {
            builder.ToTable("number_sequences");
            builder.HasKey(x => new { x.Prefix, x.Year });
            builder.Property(x => x.Prefix).HasMaxLength(10);
        }
    }

    public class ApprovalStepConfiguration : IEntityTypeConfiguration<ApprovalStep>
    {
        public void Configure(EntityTypeBuilder<ApprovalStep> builder)
        {
            builder.ToTable("approval_steps");
            builder.HasIndex(x => new { x.DocumentType, x.StepNumber }).IsUnique();
            builder.HasOne(x => x.Role).WithMany().HasForeignKey(x => x.RoleId).OnDelete(DeleteBehavior.Restrict);
        }
    }

    public class ApprovalApproverConfiguration : IEntityTypeConfiguration<ApprovalApprover>
    {
        public void Configure(EntityTypeBuilder<ApprovalApprover> builder)
        {
            builder.ToTable("approval_approvers");
            builder.HasIndex(x => new { x.DocumentType, x.UserId }).IsUnique();
            builder.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        }
    }

    public class DocumentApprovalStepConfiguration : IEntityTypeConfiguration<DocumentApprovalStep>
    {
        public void Configure(EntityTypeBuilder<DocumentApprovalStep> builder)
        {
            builder.ToTable("document_approval_steps");
            builder.HasIndex(x => new { x.DocumentType, x.DocumentId, x.Round, x.StepNumber }).IsUnique();
            builder.HasOne(x => x.Role).WithMany().HasForeignKey(x => x.RoleId).OnDelete(DeleteBehavior.Restrict);
        }
    }

    public class ApprovalHistoryConfiguration : IEntityTypeConfiguration<ApprovalHistory>
    {
        public void Configure(EntityTypeBuilder<ApprovalHistory> builder)
        {
            builder.ToTable("approval_history");
            builder.Property(x => x.Remarks).HasMaxLength(1000);
            builder.HasIndex(x => new { x.DocumentType, x.DocumentId });
        }
    }
}
