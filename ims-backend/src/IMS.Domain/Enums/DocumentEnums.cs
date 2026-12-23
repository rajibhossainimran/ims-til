namespace IMS.Domain.Enums
{
    public enum DocumentType
    {
        Purchase = 1,
        StockIssue = 2,
        Distribution = 3
    }

    public enum PurchaseStatus
    {
        Draft = 1,
        Submitted = 2,
        Returned = 3,
        Approved = 4,
        Rejected = 5,
        Dispatched = 6,
        Received = 7
    }

    public enum ApprovalAction
    {
        Submitted = 1,
        Approved = 2,
        Returned = 3,
        Rejected = 4
    }
}
