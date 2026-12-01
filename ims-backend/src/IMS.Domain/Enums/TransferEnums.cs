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
