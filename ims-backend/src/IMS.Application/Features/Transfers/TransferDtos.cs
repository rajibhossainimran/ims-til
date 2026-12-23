using IMS.Application.Features.Purchasing.Purchases;
using IMS.Domain.Enums;

namespace IMS.Application.Features.Transfers
{
    public class TransferListDto
    {
        public long Id { get; set; }
        public DocumentType Type { get; set; }
        public string VoucherNo { get; set; } = string.Empty;
        public TransferStatus Status { get; set; }
        public int Version { get; set; }
        public string FromStoreName { get; set; } = string.Empty;
        public string? ToStoreName { get; set; }
        public string? RecipientUserName { get; set; }
        public string? RecipientDepartmentName { get; set; }
        public int LineCount { get; set; }

        /// <summary>Stock issue lines waiting for their approver.</summary>
        public int PendingLines { get; set; }
        public string? ApproverName { get; set; }
        public DateTime CreatedAt { get; set; }
        public DateTime? DispatchedAt { get; set; }
        public string? Remarks { get; set; }
    }

    /// <summary>The voucher: sender, receiver, lines and their delivery state.</summary>
    public class TransferDto : TransferListDto
    {
        public long FromStoreId { get; set; }
        public long? ToStoreId { get; set; }
        public long? RecipientUserId { get; set; }
        public long? RecipientDepartmentId { get; set; }
        public string? CreatedByName { get; set; }
        public string? DispatchedByName { get; set; }
        public bool NeedsApproval { get; set; }
        public long? ApproverId { get; set; }
        public long? CreatedById { get; set; }
        public long? DispatchedById { get; set; }
        public List<TransferItemDto> Items { get; set; } = new();
        public List<PurchaseApprovalStepDto> ApprovalSteps { get; set; } = new();
        public List<ReceiptDto> Receipts { get; set; } = new();
        public List<TransferEditHistoryDto> EditHistory { get; set; } = new();
        public int EditCount { get; set; }
        public int EditLimit { get; set; }
        public int RemainingEdits { get; set; }
    }

    public class TransferEditHistoryDto
    {
        public string ItemName { get; set; } = string.Empty;
        public decimal OldQuantity { get; set; }
        public decimal NewQuantity { get; set; }
        public string? EditedByName { get; set; }
        public DateTime EditedAt { get; set; }
    }

    public class TransferItemDto
    {
        public long Id { get; set; }
        public long ItemId { get; set; }
        public string Sku { get; set; } = string.Empty;
        public string ItemName { get; set; } = string.Empty;
        public string CategoryName { get; set; } = string.Empty;
        public string UnitName { get; set; } = string.Empty;
        public long LotId { get; set; }
        public string LotNo { get; set; } = string.Empty;
        public decimal UnitCost { get; set; }
        public decimal Quantity { get; set; }
        public decimal GoodQuantity { get; set; }
        public decimal DamagedQuantity { get; set; }
        public decimal ShortQuantity { get; set; }
        public LineApproval Approval { get; set; }
        public bool RequiresApproval { get; set; }

        /// <summary>Dispatched but not yet confirmed; zero before dispatch and while waiting for approval.</summary>
        public decimal InTransit { get; set; }
        public List<string> SerialNumbers { get; set; } = new();
    }

    public class ReceiptDto
    {
        public long Id { get; set; }
        public string ReceiptNo { get; set; } = string.Empty;
        public string VoucherNo { get; set; } = string.Empty;
        public DateTime ReceivedAt { get; set; }
        public string? ReceivedByName { get; set; }
        public string? Remarks { get; set; }
        public List<ReceiptItemDto> Items { get; set; } = new();
    }

    public class ReceiptItemDto
    {
        public long Id { get; set; }
        public long TransferItemId { get; set; }
        public string ItemName { get; set; } = string.Empty;
        public decimal GoodQuantity { get; set; }
        public decimal DamagedQuantity { get; set; }
        public decimal ShortQuantity { get; set; }
        public List<string> GoodSerials { get; set; } = new();
        public List<string> DamagedSerials { get; set; } = new();
        public List<string> ShortSerials { get; set; } = new();
        public string? Remarks { get; set; }
    }

    public class ShortageDto
    {
        public long ReceiptItemId { get; set; }
        public string VoucherNo { get; set; } = string.Empty;
        public string ReceiptNo { get; set; } = string.Empty;
        public string FromStoreName { get; set; } = string.Empty;
        public string? ToStoreName { get; set; }
        public string ItemName { get; set; } = string.Empty;
        public string LotNo { get; set; } = string.Empty;
        public decimal DispatchedQuantity { get; set; }
        public decimal ShortQuantity { get; set; }
        public decimal OpenQuantity { get; set; }
        public List<string> ShortSerials { get; set; } = new();
        public string? Remarks { get; set; }
        public DateTime ReportedAt { get; set; }
        public string? ReportedByName { get; set; }
        public List<ShortageResolutionDto> Resolutions { get; set; } = new();
    }

    public class ShortageResolutionDto
    {
        public ShortageAction Action { get; set; }
        public decimal Quantity { get; set; }
        public List<string> SerialNumbers { get; set; } = new();
        public string Remarks { get; set; } = string.Empty;
        public DateTime ResolvedAt { get; set; }
        public string? ResolvedByName { get; set; }
    }

    public class DamagedStockDto
    {
        public long StoreId { get; set; }
        public string StoreName { get; set; } = string.Empty;
        public long ItemId { get; set; }
        public string Sku { get; set; } = string.Empty;
        public string ItemName { get; set; } = string.Empty;
        public string UnitName { get; set; } = string.Empty;
        public long LotId { get; set; }
        public string LotNo { get; set; } = string.Empty;
        public decimal Quantity { get; set; }
        public decimal Value { get; set; }
        public List<string> Serials { get; set; } = new();
    }
}
