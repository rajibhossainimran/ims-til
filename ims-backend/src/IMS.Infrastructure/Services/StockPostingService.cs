using IMS.Application.Common.Exceptions;
using IMS.Application.Common.Interfaces;
using IMS.Domain.Entities.Inventory;
using IMS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace IMS.Infrastructure.Services
{
    public class StockPostingService : IStockPostingService
    {
        private readonly ApplicationDbContext _context;
        private readonly ICurrentUserService _currentUser;

        public StockPostingService(ApplicationDbContext context, ICurrentUserService currentUser)
        {
            _context = context;
            _currentUser = currentUser;
        }

        public Task LockAllAsync(CancellationToken cancellationToken) =>
            _context.Database.ExecuteSqlAsync($"LOCK TABLE stock_ledger IN SHARE ROW EXCLUSIVE MODE", cancellationToken);

        public async Task PostAsync(IReadOnlyCollection<StockMovement> movements, CancellationToken cancellationToken)
        {
            if (_context.Database.CurrentTransaction == null)
                throw new InvalidOperationException("Stock must be posted inside a transaction.");

            // Fixed order, so two postings that touch the same rows wait for each other instead of deadlocking.
            foreach (var m in movements.OrderBy(m => m.StoreId).ThenBy(m => m.LotId).ThenBy(m => m.Condition).ThenBy(m => m.SourceLineId))
            {
                if (m.Quantity == 0)
                    throw new InvalidOperationException("A stock movement cannot be zero.");

                var condition = (int)m.Condition;
                if (m.Quantity > 0)
                {
                    await _context.Database.ExecuteSqlAsync($"""
                        INSERT INTO stock_balances ("StoreId", "LotId", "Condition", "Quantity")
                        VALUES ({m.StoreId}, {m.LotId}, {condition}, 0) ON CONFLICT DO NOTHING
                        """, cancellationToken);
                }

                // The update locks the row until the transaction ends and checks the quantity in the same statement.
                var after = await _context.Database.SqlQuery<decimal>($"""
                    UPDATE stock_balances SET "Quantity" = "Quantity" + {m.Quantity}
                    WHERE "StoreId" = {m.StoreId} AND "LotId" = {m.LotId} AND "Condition" = {condition}
                      AND "Quantity" + {m.Quantity} >= 0
                    RETURNING "Quantity" AS "Value"
                    """).ToListAsync(cancellationToken);
                if (after.Count == 0)
                {
                    var lot = await _context.StockLots.Where(l => l.Id == m.LotId)
                        .Select(l => l.Item.Name + " (" + l.LotNo + ")").FirstOrDefaultAsync(cancellationToken);
                    throw new BadRequestException($"Not enough stock of {lot}.");
                }

                _context.StockLedger.Add(new StockLedgerEntry
                {
                    PostedAt = DateTime.UtcNow,
                    StoreId = m.StoreId,
                    LotId = m.LotId,
                    Condition = m.Condition,
                    MovementType = m.Type,
                    Quantity = m.Quantity,
                    BalanceAfter = after[0],
                    SourceLineId = m.SourceLineId,
                    DocumentNo = m.DocumentNo,
                    PostedBy = _currentUser.UserId,
                    Remarks = m.Remarks
                });
            }

            await _context.SaveChangesAsync(cancellationToken);
        }
    }
}
