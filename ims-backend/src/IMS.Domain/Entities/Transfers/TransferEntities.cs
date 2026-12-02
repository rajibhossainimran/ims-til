using IMS.Domain.Common;
using IMS.Domain.Entities.Catalog;
using IMS.Domain.Entities.Identity;
using IMS.Domain.Entities.Inventory;
using IMS.Domain.Entities.Organization;
using IMS.Domain.Enums;

namespace IMS.Domain.Entities.Transfers
{
    /// <summary>
    /// A voucher that moves stock out of a store: a stock issue (Main Store to sub-store) or a distribution
    /// (sub-store to a user or department, whose stock is not kept).
    /// </summary>
    public class StockTransfer : Entity, IAuditableEntity
    {
        public DocumentType Type { get; set; }
        public string VoucherNo { get; set; } = string.Empty;
        public long FromStoreId { get; set; }
        public Store FromStore { get; set; } = null!;

        /// <summary>Set for a stock issue.</summary>
        public long? ToStoreId { get; set; }
        public Store? ToStore { get; set; }

        /// <summary>One of these two is set for a distribution.</summary>
        public long? RecipientUserId { get; set; }
        public User? RecipientUser { get; set; }
        public long? RecipientDepartmentId { get; set; }
        public Department? RecipientDepartment { get; set; }

        public TransferStatus Status { get; set; } = TransferStatus.Draft;

        /// <summary>Stock issue only: the one person, chosen by the issuer, who approves the Active lines.</summary>
        public long? ApproverId { get; set; }
        public User? Approver { get; set; }
        public string? Remarks { get; set; }
        public int Round { get; set; }
        public long? SubmittedBy { get; set; }
        public long? LastEditedBy { get; set; }
        public long? DispatchedBy { get; set; }
        public DateTime? DispatchedAt { get; set; }

        /// <summary>Concurrency token, raised on every change.</summary>
        public int Version { get; set; }

        public DateTime CreatedAt { get; set; }
        public long? CreatedBy { get; set; }
        public DateTime? UpdatedAt { get; set; }
        public long? UpdatedBy { get; set; }

        public ICollection<StockTransferItem> Items { get; set; } = new List<StockTransferItem>();

        public bool IsEditable => Status is TransferStatus.Draft or TransferStatus.Returned;
        public bool IsReceivable => Status is TransferStatus.Dispatched or TransferStatus.PartiallyReceived;

        /// <summary>After dispatch, a receipt or an approval decision: received when nothing is on the way or waiting.</summary>
        public void RefreshDeliveryStatus()
        {
            if (Items.All(i => i.InTransit == 0 && i.Approval != LineApproval.Pending))
                Status = TransferStatus.Received;
            else
                Status = Items.Any(i => i.GoodQuantity + i.DamagedQuantity + i.ShortQuantity > 0) ? TransferStatus.PartiallyReceived : TransferStatus.Dispatched;
        }
    }

    /// <summary>A quantity of one lot, in base units. Dispatched = good + damaged + short + in transit.</summary>
    public class StockTransferItem : Entity
    {
        public long TransferId { get; set; }
        public StockTransfer Transfer { get; set; } = null!;
        public long ItemId { get; set; }
        public Item Item { get; set; } = null!;
        public long LotId { get; set; }
        public StockLot Lot { get; set; } = null!;
        public decimal Quantity { get; set; }
        public List<string> SerialNumbers { get; set; } = new();

        public decimal GoodQuantity { get; set; }
        public decimal DamagedQuantity { get; set; }
        public decimal ShortQuantity { get; set; }
        public LineApproval Approval { get; set; }

        /// <summary>Has left the sending store: not waiting for approval and not rejected.</summary>
        public bool IsReleased => Approval is LineApproval.NotRequired or LineApproval.Approved;

        public decimal InTransit => IsReleased ? Quantity - GoodQuantity - DamagedQuantity - ShortQuantity : 0;
        public ICollection<ReceiptItem> Receipts { get; set; } = new List<ReceiptItem>();
    }

    public class Receipt : Entity
    {
        public string ReceiptNo { get; set; } = string.Empty;
        public long TransferId { get; set; }
        public StockTransfer Transfer { get; set; } = null!;
        public long ReceivedBy { get; set; }
        public DateTime ReceivedAt { get; set; }
        public string? Remarks { get; set; }
        public ICollection<ReceiptItem> Items { get; set; } = new List<ReceiptItem>();
    }

    public class ReceiptItem : Entity
    {
        public long ReceiptId { get; set; }
        public Receipt Receipt { get; set; } = null!;
        public long TransferItemId { get; set; }
        public StockTransferItem TransferItem { get; set; } = null!;
        public decimal GoodQuantity { get; set; }
        public decimal DamagedQuantity { get; set; }
        public decimal ShortQuantity { get; set; }
        public List<string> GoodSerials { get; set; } = new();
        public List<string> DamagedSerials { get; set; } = new();
        public List<string> ShortSerials { get; set; } = new();
        public string? Remarks { get; set; }

        /// <summary>How much of the shortage has been settled.</summary>
        public decimal ResolvedShortQuantity { get; set; }
        public ICollection<ShortageResolution> Resolutions { get; set; } = new List<ShortageResolution>();
    }

    public class ShortageResolution : Entity
    {
        public long ReceiptItemId { get; set; }
        public ReceiptItem ReceiptItem { get; set; } = null!;
        public ShortageAction Action { get; set; }
        public decimal Quantity { get; set; }
        public List<string> SerialNumbers { get; set; } = new();
        public string Remarks { get; set; } = string.Empty;
        public long ResolvedBy { get; set; }
        public DateTime ResolvedAt { get; set; }
    }

    /// <summary>A decision that takes a quantity out of a store's damaged stock.</summary>
    public class DamageResolution : Entity
    {
        public long StoreId { get; set; }
        public Store Store { get; set; } = null!;
        public long LotId { get; set; }
        public StockLot Lot { get; set; } = null!;
        public DamageAction Action { get; set; }
        public decimal Quantity { get; set; }
        public List<string> SerialNumbers { get; set; } = new();
        public string Remarks { get; set; } = string.Empty;
        public long ResolvedBy { get; set; }
        public DateTime ResolvedAt { get; set; }
    }
}
