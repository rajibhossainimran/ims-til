using IMS.Domain.Enums;

namespace IMS.Application.Features.Inventory
{
    public class StockItemDto
    {
        public long ItemId { get; set; }
        public string Sku { get; set; } = string.Empty;
        public string ItemName { get; set; } = string.Empty;
        public string CategoryName { get; set; } = string.Empty;
        public string UnitName { get; set; } = string.Empty;
        public decimal Available { get; set; }
        public decimal Damaged { get; set; }

        /// <summary>Held for stock issue lines waiting for approval.</summary>
        public decimal Reserved { get; set; }

        /// <summary>Value of the available quantity, each lot at its own price.</summary>
        public decimal Value { get; set; }
        public decimal MinimumStock { get; set; }

        /// <summary>Set for the Main Store only, because the minimum is a Main Store threshold.</summary>
        public bool IsLow { get; set; }
    }

    public class StockCategoryDto
    {
        public long CategoryId { get; set; }
        public string CategoryName { get; set; } = string.Empty;
        public int ItemCount { get; set; }
        public decimal Value { get; set; }
    }

    /// <summary>The details view of one item in one store.</summary>
    public class StockItemDetailDto
    {
        public StockItemDto Item { get; set; } = new();

        /// <summary>Lots of the latest purchase of the item.</summary>
        public List<StockLotDto> CurrentPurchase { get; set; } = new();

        /// <summary>All older lots, newest first.</summary>
        public List<StockLotDto> PreviousPurchases { get; set; } = new();
    }

    public class StockLotDto
    {
        public long LotId { get; set; }
        public string LotNo { get; set; } = string.Empty;
        public StockLotSource Source { get; set; }
        public long? PurchaseId { get; set; }
        public string? PurchaseReferenceNo { get; set; }
        public string? SupplierName { get; set; }
        public DateOnly ReceivedDate { get; set; }
        public decimal UnitCost { get; set; }
        public string? BatchNo { get; set; }
        public DateOnly? ExpiryDate { get; set; }
        public decimal Available { get; set; }
        public decimal Damaged { get; set; }
        public decimal Value { get; set; }
    }

    public class StockLedgerDto
    {
        public long Id { get; set; }
        public DateTime PostedAt { get; set; }
        public long ItemId { get; set; }
        public string Sku { get; set; } = string.Empty;
        public string ItemName { get; set; } = string.Empty;
        public string LotNo { get; set; } = string.Empty;
        public StockCondition Condition { get; set; }
        public StockMovementType MovementType { get; set; }
        public decimal Quantity { get; set; }
        public decimal LotBalanceAfter { get; set; }

        /// <summary>The item in this store, all batches of the same condition, after this entry.</summary>
        public decimal ItemBalanceAfter { get; set; }

        /// <summary>Where the stock came from (an entry in) or went to (an entry out): supplier, store, person or reason.</summary>
        public string? Party { get; set; }
        public string DocumentNo { get; set; } = string.Empty;

        /// <summary>
        /// The page that opens the document: purchase, projectPurchase, issue, distribution, projectDistribution,
        /// receipt (the receiver's view of a voucher) or return. Empty when it has no page, like opening stock.
        /// </summary>
        public string? DocumentKind { get; set; }
        public long? DocumentId { get; set; }
        public string? PostedByName { get; set; }
        public string? Remarks { get; set; }

        internal long SourceLineId { get; set; }
        internal long? PurchaseId { get; set; }
        internal bool ForProject { get; set; }
    }
}
