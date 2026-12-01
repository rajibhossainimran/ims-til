using IMS.Domain.Common;
using IMS.Domain.Entities.Catalog;
using IMS.Domain.Entities.Organization;
using IMS.Domain.Entities.Purchasing;
using IMS.Domain.Enums;

namespace IMS.Domain.Entities.Inventory
{
    /// <summary>A quantity of one item that came in together at one price. Prices are never averaged.</summary>
    public class StockLot : Entity
    {
        public string LotNo { get; set; } = string.Empty;
        public long ItemId { get; set; }
        public Item Item { get; set; } = null!;
        public StockLotSource Source { get; set; }
        public long? PurchaseItemId { get; set; }
        public PurchaseItem? PurchaseItem { get; set; }
        public DateOnly ReceivedDate { get; set; }

        /// <summary>Price of one base unit.</summary>
        public decimal UnitCost { get; set; }
        public string? BatchNo { get; set; }
        public DateOnly? ExpiryDate { get; set; }
    }

    /// <summary>Current quantity of a lot in a store. Changed only by IStockPostingService.</summary>
    public class StockBalance
    {
        public long StoreId { get; set; }
        public Store Store { get; set; } = null!;
        public long LotId { get; set; }
        public StockLot Lot { get; set; } = null!;
        public StockCondition Condition { get; set; }
        public decimal Quantity { get; set; }
    }

    /// <summary>Append-only; the database refuses updates and deletes.</summary>
    public class StockLedgerEntry : Entity
    {
        public DateTime PostedAt { get; set; }
        public long StoreId { get; set; }
        public Store Store { get; set; } = null!;
        public long LotId { get; set; }
        public StockLot Lot { get; set; } = null!;
        public StockCondition Condition { get; set; }
        public StockMovementType MovementType { get; set; }

        /// <summary>Positive in, negative out, in base units.</summary>
        public decimal Quantity { get; set; }

        /// <summary>Quantity of this lot and condition in this store after the movement.</summary>
        public decimal BalanceAfter { get; set; }

        /// <summary>The document line that caused the movement; one line posts once per store, lot and condition.</summary>
        public long SourceLineId { get; set; }
        public string DocumentNo { get; set; } = string.Empty;
        public long? PostedBy { get; set; }
        public string? Remarks { get; set; }
    }

    /// <summary>One physical piece of a serial tracked item.</summary>
    public class ItemSerial : Entity
    {
        public long ItemId { get; set; }
        public Item Item { get; set; } = null!;
        public string SerialNo { get; set; } = string.Empty;
        public long LotId { get; set; }
        public StockLot Lot { get; set; } = null!;

        /// <summary>Null when the piece is in transit or has left the stores.</summary>
        public long? StoreId { get; set; }
        public Store? Store { get; set; }
        public StockCondition Condition { get; set; } = StockCondition.Good;
    }
}
