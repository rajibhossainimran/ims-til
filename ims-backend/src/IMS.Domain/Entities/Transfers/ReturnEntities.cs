using IMS.Domain.Common;
using IMS.Domain.Entities.Catalog;
using IMS.Domain.Entities.Identity;
using IMS.Domain.Entities.Inventory;
using IMS.Domain.Entities.Organization;
using IMS.Domain.Enums;

namespace IMS.Domain.Entities.Transfers
{
    /// <summary>
    /// Goods taken back into a store, recorded in one step by that store: into the Main Store from a sub-store, a user or
    /// a department; into a sub-store from a user, a department or someone outside. Posted when saved; never changed.
    /// </summary>
    public class StockReturn : Entity, IAuditableEntity
    {
        public string ReturnNo { get; set; } = string.Empty;

        /// <summary>The store that takes the goods.</summary>
        public long StoreId { get; set; }
        public Store Store { get; set; } = null!;

        public ReturnSource Source { get; set; }
        public long? SourceStoreId { get; set; }
        public Store? SourceStore { get; set; }
        public long? SourceUserId { get; set; }
        public User? SourceUser { get; set; }
        public long? SourceDepartmentId { get; set; }
        public Department? SourceDepartment { get; set; }

        /// <summary>External only: who brought the goods.</summary>
        public string? SourceName { get; set; }
        public string Remarks { get; set; } = string.Empty;

        public DateTime CreatedAt { get; set; }
        public long? CreatedBy { get; set; }
        public DateTime? UpdatedAt { get; set; }
        public long? UpdatedBy { get; set; }

        public ICollection<StockReturnItem> Items { get; set; } = new List<StockReturnItem>();
    }

    /// <summary>A quantity of one batch, in base units, taken in as good or damaged.</summary>
    public class StockReturnItem : Entity
    {
        public long ReturnId { get; set; }
        public StockReturn Return { get; set; } = null!;
        public long ItemId { get; set; }
        public Item Item { get; set; } = null!;
        public long LotId { get; set; }
        public StockLot Lot { get; set; } = null!;
        public decimal Quantity { get; set; }
        public StockCondition Condition { get; set; }
        public List<string> SerialNumbers { get; set; } = new();
        public string? Remarks { get; set; }
    }
}
