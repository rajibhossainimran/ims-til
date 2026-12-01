namespace IMS.Domain.Enums
{
    public enum StockCondition
    {
        Good = 1,
        Damaged = 2
    }

    public enum StockLotSource
    {
        /// <summary>Opening stock left over from before the opening month.</summary>
        OpeningPrevious = 1,

        /// <summary>Opening stock bought in the opening month.</summary>
        OpeningPurchase = 2,
        Purchase = 3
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
        DamageWrittenOff = 10
    }
}
