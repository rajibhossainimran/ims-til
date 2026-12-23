using IMS.Domain.Common;
using IMS.Domain.Entities.Catalog;
using IMS.Domain.Enums;

namespace IMS.Domain.Entities.Purchasing
{
    public class Supplier : CatalogEntity
    {
        public string? ContactPerson { get; set; }
        public string? Phone { get; set; }
        public string? Email { get; set; }
        public string? Address { get; set; }
    }

    public class Purchase : Entity, IAuditableEntity
    {
        public string ReferenceNo { get; set; } = string.Empty;
        /// <summary>Empty when every line names its own supplier.</summary>
        public long? SupplierId { get; set; }
        public Supplier? Supplier { get; set; }
        public string? SupplierInvoiceNo { get; set; }

        /// <summary>Bought for a project: the stock goes to that project's store instead of the Main Store.</summary>
        public long? ProjectStoreId { get; set; }
        public Organization.Store? ProjectStore { get; set; }
        public DateOnly PurchaseDate { get; set; }
        public string? Remarks { get; set; }
        public PurchaseStatus Status { get; set; } = PurchaseStatus.Draft;

        /// <summary>Number of times submitted; each submission has its own approval steps.</summary>
        public int Round { get; set; }
        public long? SubmittedBy { get; set; }
        public long? LastEditedBy { get; set; }
        public DateTime? ApprovedAt { get; set; }
        public int EditCount { get; set; }
        public DateTime? DispatchedAt { get; set; }
        public long? DispatchedBy { get; set; }
        public DateTime? ReceivedAt { get; set; }
        public long? ReceivedBy { get; set; }

        /// <summary>Concurrency token: raised on every change so parallel edits and decisions cannot both win.</summary>
        public int Version { get; set; }

        public DateTime CreatedAt { get; set; }
        public long? CreatedBy { get; set; }
        public DateTime? UpdatedAt { get; set; }
        public long? UpdatedBy { get; set; }

        public ICollection<PurchaseItem> Items { get; set; } = new List<PurchaseItem>();
        public ICollection<PurchaseDocument> Documents { get; set; } = new List<PurchaseDocument>();
        public ICollection<PurchaseEditHistory> EditHistory { get; set; } = new List<PurchaseEditHistory>();

        public bool IsEditable => Status is PurchaseStatus.Draft or PurchaseStatus.Returned;
    }

    public class PurchaseEditHistory : Entity
    {
        public long PurchaseId { get; set; }
        public Purchase Purchase { get; set; } = null!;
        public string FieldName { get; set; } = string.Empty;
        public string? PreviousValue { get; set; }
        public string? UpdatedValue { get; set; }
        public long EditedBy { get; set; }
        public string EditedByName { get; set; } = string.Empty;
        public DateTime EditedAt { get; set; }
    }

    public class ApplicationSetting : Entity
    {
        public string Key { get; set; } = string.Empty;
        public string Value { get; set; } = string.Empty;
    }

    public class PurchaseItem : Entity
    {
        public long PurchaseId { get; set; }
        public Purchase Purchase { get; set; } = null!;
        public long ItemId { get; set; }
        public Item Item { get; set; } = null!;
        public long UnitId { get; set; }
        public Unit Unit { get; set; } = null!;

        /// <summary>Who this line was bought from; empty means the purchase's supplier.</summary>
        public long? SupplierId { get; set; }
        public Supplier? Supplier { get; set; }

        public decimal Quantity { get; set; }

        /// <summary>Base units per purchase unit at the time of entry.</summary>
        public decimal Factor { get; set; }
        public decimal BaseQuantity { get; set; }

        /// <summary>Price of one purchase unit.</summary>
        public decimal UnitPrice { get; set; }
        public decimal LineTotal { get; set; }

        public string? BatchNo { get; set; }
        public DateOnly? ExpiryDate { get; set; }
        public string? Remarks { get; set; }
        public List<string> SerialNumbers { get; set; } = new();
    }

    public class PurchaseDocument : Entity
    {
        public long PurchaseId { get; set; }
        public Purchase Purchase { get; set; } = null!;
        public string FileName { get; set; } = string.Empty;
        public string StoredName { get; set; } = string.Empty;
        public long Size { get; set; }
        public DateTime UploadedAt { get; set; }
        public long? UploadedBy { get; set; }
    }

    /// <summary>Last used number per prefix and year.</summary>
    public class NumberSequence
    {
        public string Prefix { get; set; } = string.Empty;
        public int Year { get; set; }
        public long LastValue { get; set; }
    }
}
