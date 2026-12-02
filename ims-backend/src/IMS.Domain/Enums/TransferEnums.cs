namespace IMS.Domain.Enums
{
    public enum TransferStatus
    {
        Draft = 1,
        Submitted = 2,
        Returned = 3,
        Approved = 4,
        Rejected = 5,
        Cancelled = 6,
        Dispatched = 7,
        PartiallyReceived = 8,
        Received = 9
    }

    /// <summary>Approval of one stock issue line. Only lines of a category that needs approval wait for it.</summary>
    public enum LineApproval
    {
        NotRequired = 0,
        Pending = 1,
        Approved = 2,
        Rejected = 3
    }

    /// <summary>Where the goods of a stock return came from.</summary>
    public enum ReturnSource
    {
        /// <summary>A sub-store, into the Main Store; its stock goes down.</summary>
        SubStore = 1,
        User = 2,
        Department = 3,

        /// <summary>Anyone outside the system, named on the return; into a sub-store.</summary>
        External = 4
    }

    public enum ShortageAction
    {
        /// <summary>Found or sent back: returns to the sending store's good stock.</summary>
        ReturnedToSender = 1,

        /// <summary>Reached the receiver after all.</summary>
        DeliveredLater = 2,
        WrittenOff = 3
    }

    public enum DamageAction
    {
        /// <summary>Back to good stock in the same store.</summary>
        Repaired = 1,
        WrittenOff = 2
    }
}
