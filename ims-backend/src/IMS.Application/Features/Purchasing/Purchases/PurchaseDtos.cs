using IMS.Domain.Enums;

namespace IMS.Application.Features.Purchasing.Purchases
{
    public class PurchaseListDto
    {
        public long Id { get; set; }
        public string ReferenceNo { get; set; } = string.Empty;
        public long? SupplierId { get; set; }
        public string SupplierName { get; set; } = string.Empty;
        public string? SupplierInvoiceNo { get; set; }

        /// <summary>Set when bought for a project: the stock goes to the project instead of the Main Store.</summary>
        public long? ProjectStoreId { get; set; }
        public string? ProjectName { get; set; }
        public DateOnly PurchaseDate { get; set; }
        public PurchaseStatus Status { get; set; }
        public int ItemCount { get; set; }
        public decimal TotalAmount { get; set; }
        public DateTime CreatedAt { get; set; }
    }

    public class PurchaseDto : PurchaseListDto
    {
        public int Version { get; set; }
        public int EditCount { get; set; }
        public int EditLimit { get; set; }
        public int RemainingEdits { get; set; }
        public string? Remarks { get; set; }
        public DateTime? ApprovedAt { get; set; }
        public List<PurchaseItemDto> Items { get; set; } = new();
        public List<PurchaseDocumentDto> Documents { get; set; } = new();

        /// <summary>Steps of the latest submission.</summary>
        public List<PurchaseApprovalStepDto> ApprovalSteps { get; set; } = new();
    }

    public class PurchaseItemDto
    {
        public long Id { get; set; }
        public long ItemId { get; set; }
        public string Sku { get; set; } = string.Empty;
        public string ItemName { get; set; } = string.Empty;
        public string CategoryName { get; set; } = string.Empty;
        public long UnitId { get; set; }
        public string UnitName { get; set; } = string.Empty;

        /// <summary>The line's own supplier; empty when it is the purchase's.</summary>
        public long? SupplierId { get; set; }

        /// <summary>Who the line was bought from: its own supplier, or the purchase's.</summary>
        public string SupplierName { get; set; } = string.Empty;
        public decimal Quantity { get; set; }
        public decimal BaseQuantity { get; set; }
        public string BaseUnitName { get; set; } = string.Empty;
        public decimal UnitPrice { get; set; }
        public decimal LineTotal { get; set; }
        public string? BatchNo { get; set; }
        public DateOnly? ExpiryDate { get; set; }
        public string? Remarks { get; set; }
        public List<string> SerialNumbers { get; set; } = new();
    }

    public class PurchaseDocumentDto
    {
        public long Id { get; set; }
        public string FileName { get; set; } = string.Empty;
        public long Size { get; set; }
        public DateTime UploadedAt { get; set; }
    }

    public class PurchaseApprovalStepDto
    {
        public int StepNumber { get; set; }
        public string RoleName { get; set; } = string.Empty;
        public ApprovalAction? Action { get; set; }
    }

    public class ApprovalHistoryDto
    {
        public int Round { get; set; }
        public int? StepNumber { get; set; }
        public string? RoleName { get; set; }
        public ApprovalAction Action { get; set; }
        public string UserName { get; set; } = string.Empty;
        public string? Remarks { get; set; }
        public DateTime ActedAt { get; set; }
    }

    public class PurchaseEditHistoryDto
    {
        public string FieldName { get; set; } = string.Empty;
        public string? PreviousValue { get; set; }
        public string? UpdatedValue { get; set; }
        public string EditedByName { get; set; } = string.Empty;
        public DateTime EditedAt { get; set; }
    }

    public class FileDto
    {
        public string FileName { get; set; } = string.Empty;
        public byte[] Content { get; set; } = [];
        public string ContentType { get; set; } = string.Empty;
    }
}
