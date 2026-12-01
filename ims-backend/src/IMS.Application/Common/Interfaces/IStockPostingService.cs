using IMS.Domain.Enums;

namespace IMS.Application.Common.Interfaces
{
    /// <param name="Quantity">Positive in, negative out, in base units.</param>
    public sealed record StockMovement(
        long StoreId,
        long LotId,
        StockCondition Condition,
        StockMovementType Type,
        decimal Quantity,
        long SourceLineId,
        string DocumentNo,
        string? Remarks = null);

    public interface IStockPostingService
    {
        /// <summary>
        /// The only way stock changes: updates balances and writes the ledger. Must run inside a transaction,
        /// and fails without partial changes when a lot does not hold enough.
        /// </summary>
        Task PostAsync(IReadOnlyCollection<StockMovement> movements, CancellationToken cancellationToken);

        /// <summary>Holds back every other posting until the transaction ends.</summary>
        Task LockAllAsync(CancellationToken cancellationToken);
    }

    public interface IStoreAccess
    {
        /// <summary>
        /// Main Store needs MAIN_STORE.VIEW. A sub-store needs SUB_STORE.VIEW_ALL, or SUB_STORE.VIEW and assignment to it.
        /// </summary>
        Task EnsureCanViewAsync(long storeId, CancellationToken cancellationToken);
    }
}
