namespace IMS.Domain.Enums
{
    public enum StoreType
    {
        Main = 1,
        Sub = 2,

        /// <summary>Stock of one project, bought for it and given only to its members; not part of the Main Store.</summary>
        Project = 3
    }
}
