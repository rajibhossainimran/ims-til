namespace IMS.Domain.Enums
{
    public enum StockCondition
    {
        Good = 1,
        Damaged = 2,

        /// <summary>Held for a stock issue line that waits for approval; cannot be given out.</summary>
        Reserved = 3
    }

    public enum StockLotSource
    {
        /// <summary>Opening stock left over from before the opening month.</summary>
        OpeningPrevious = 1,

        /// <summary>Opening stock bought in the opening month.</summary>
        OpeningPurchase = 2,
        Purchase = 3,

        /// <summary>Came back from outside, at a price entered on the return.</summary>
        Returned = 4
    }

    public enum StockMovementType
    {
        Opening = 1,
        PurchaseIn = 2,
        IssueOut = 3,
        DistributionOut = 4,
        ReceiptIn = 5,
        DamagedIn = 6,
        ShortageReturned = 7,
        ShortageDelivered = 8,
        DamageRepaired = 9,
        DamageWrittenOff = 10,

        /// <summary>Good to Reserved, while an Active line of a stock issue waits for approval.</summary>
        Reserved = 11,

        /// <summary>Reserved back to Good, when that line is rejected.</summary>
        ReservationReleased = 12,

        /// <summary>Taken back into a store by a stock return.</summary>
        ReturnIn = 13,

        /// <summary>Out of the sub-store a stock return took the goods from.</summary>
        ReturnOut = 14
    }
}
