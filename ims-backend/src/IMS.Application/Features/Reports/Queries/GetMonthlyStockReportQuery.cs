using FluentValidation;
using IMS.Application.Common;
using IMS.Application.Common.Interfaces;
using IMS.Application.Features.Transfers;
using IMS.Domain.Constants;
using IMS.Domain.Enums;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IMS.Application.Features.Reports.Queries
{
    /// <summary>
    /// The monthly stock sheet of the Main Store, read from the ledger. Closing = previous + purchased - issued
    /// + other (shortages returned and repairs), so the columns always add up.
    /// </summary>
    public class GetMonthlyStockReportQuery : IRequest<MonthlyStockReportDto>
    {
        public int Year { get; set; }
        public int Month { get; set; }
    }

    public class GetMonthlyStockReportQueryValidator : AbstractValidator<GetMonthlyStockReportQuery>
    {
        public GetMonthlyStockReportQueryValidator()
        {
            RuleFor(x => x.Year).InclusiveBetween(2000, 2100);
            RuleFor(x => x.Month).InclusiveBetween(1, 12);
        }
    }

    public class MonthlyStockReportDto
    {
        public int Year { get; set; }
        public int Month { get; set; }
        public List<ReportStoreDto> Stores { get; set; } = new();
        public List<MonthlyStockRowDto> Rows { get; set; } = new();
    }

    public class ReportStoreDto
    {
        public long Id { get; set; }
        public string Name { get; set; } = string.Empty;
    }

    public class MonthlyStockRowDto
    {
        public long ItemId { get; set; }
        public string Sku { get; set; } = string.Empty;
        public string ItemName { get; set; } = string.Empty;
        public string CategoryName { get; set; } = string.Empty;
        public string UnitName { get; set; } = string.Empty;
        public decimal Previous { get; set; }
        public decimal PreviousValue { get; set; }
        public decimal Purchased { get; set; }
        public decimal PurchasedValue { get; set; }

        /// <summary>Issued in the month, by sub-store id.</summary>
        public Dictionary<long, decimal> Issued { get; set; } = new();
        public decimal IssuedTotal { get; set; }
        public decimal IssuedValue { get; set; }
        public decimal Other { get; set; }
        public decimal Closing { get; set; }
        public decimal ClosingValue { get; set; }
    }

    public class GetMonthlyStockReportQueryHandler : IRequestHandler<GetMonthlyStockReportQuery, MonthlyStockReportDto>
    {
        private readonly IApplicationDbContext _context;
        private readonly TransferAccess _access;

        public GetMonthlyStockReportQueryHandler(IApplicationDbContext context, TransferAccess access)
        {
            _context = context;
            _access = access;
        }

        public async Task<MonthlyStockReportDto> Handle(GetMonthlyStockReportQuery request, CancellationToken cancellationToken)
        {
            await _access.EnsureAsync(PermissionModules.Reports, PermissionActions.View);
            await _access.EnsureAsync(PermissionModules.MainStore, PermissionActions.View);

            var first = new DateOnly(request.Year, request.Month, 1);
            var start = LocalTime.StartOfDayUtc(first);
            var end = LocalTime.StartOfDayUtc(first.AddMonths(1));
            var ledger = _context.StockLedger.AsNoTracking()
                .Where(e => e.Store.Type == StoreType.Main && e.Condition != StockCondition.Damaged && e.PostedAt < end); // reserved stock is still here

            var previous = await ledger.Where(e => e.PostedAt < start)
                .GroupBy(e => e.Lot.ItemId)
                .Select(g => new { ItemId = g.Key, Quantity = g.Sum(e => e.Quantity), Value = g.Sum(e => e.Quantity * e.Lot.UnitCost) })
                .ToDictionaryAsync(g => g.ItemId, cancellationToken);
            var moves = await ledger.Where(e => e.PostedAt >= start)
                .GroupBy(e => new { e.Lot.ItemId, e.MovementType })
                .Select(g => new { g.Key.ItemId, g.Key.MovementType, Quantity = g.Sum(e => e.Quantity), Value = g.Sum(e => e.Quantity * e.Lot.UnitCost) })
                .ToListAsync(cancellationToken);
            // A zone is counted in the column of the sub-store it belongs to (the zones of Dhaka Cantonment under Dhaka Cantonment).
            var issued = await ledger.Where(e => e.PostedAt >= start && e.MovementType == StockMovementType.IssueOut)
                .Join(_context.StockTransferItems, e => e.SourceLineId, i => i.Id,
                    (e, i) => new { e.Lot.ItemId, StoreId = i.Transfer.ToStore!.ParentStoreId ?? i.Transfer.ToStoreId!.Value, e.Quantity })
                .GroupBy(x => new { x.ItemId, x.StoreId })
                .Select(g => new { g.Key.ItemId, g.Key.StoreId, Quantity = -g.Sum(x => x.Quantity) })
                .ToListAsync(cancellationToken);

            var items = await _context.Items.AsNoTracking()
                .OrderBy(i => i.Category.Name).ThenBy(i => i.Name)
                .Select(i => new { i.Id, i.Sku, i.Name, i.IsActive, Category = i.Category.Name, Unit = i.BaseUnit.Name })
                .ToListAsync(cancellationToken);
            var storeIds = issued.Select(i => i.StoreId).Distinct().ToList();
            var stores = await _context.Stores.AsNoTracking()
                .Where(s => s.Type == StoreType.Sub && s.ParentStoreId == null && (s.IsActive || storeIds.Contains(s.Id)))
                .OrderBy(s => s.Name)
                .Select(s => new ReportStoreDto { Id = s.Id, Name = s.Name })
                .ToListAsync(cancellationToken);

            var rows = items.Select(item =>
            {
                var own = moves.Where(m => m.ItemId == item.Id).ToList();
                // Opening stock was there before the system; it is not a purchase of the month it was entered in.
                var opening = own.Where(m => m.MovementType == StockMovementType.Opening).ToList();
                var bought = own.Where(m => m.MovementType == StockMovementType.PurchaseIn).ToList();
                var outs = own.Where(m => m.MovementType == StockMovementType.IssueOut).ToList();
                var before = previous.GetValueOrDefault(item.Id);
                var row = new MonthlyStockRowDto
                {
                    ItemId = item.Id,
                    Sku = item.Sku,
                    ItemName = item.Name,
                    CategoryName = item.Category,
                    UnitName = item.Unit,
                    Previous = (before?.Quantity ?? 0) + opening.Sum(m => m.Quantity),
                    PreviousValue = (before?.Value ?? 0) + opening.Sum(m => m.Value),
                    Purchased = bought.Sum(m => m.Quantity),
                    PurchasedValue = bought.Sum(m => m.Value),
                    Issued = issued.Where(i => i.ItemId == item.Id).ToDictionary(i => i.StoreId, i => i.Quantity),
                    IssuedTotal = -outs.Sum(m => m.Quantity),
                    IssuedValue = -outs.Sum(m => m.Value),
                    Other = own.Except(opening).Except(bought).Except(outs).Sum(m => m.Quantity)
                };
                row.Closing = (before?.Quantity ?? 0) + own.Sum(m => m.Quantity);
                row.ClosingValue = (before?.Value ?? 0) + own.Sum(m => m.Value);
                return (Row: row, item.IsActive, Used: own.Count > 0 || row.Previous != 0);
            });

            return new MonthlyStockReportDto
            {
                Year = request.Year,
                Month = request.Month,
                Stores = stores,
                Rows = rows.Where(r => r.IsActive || r.Used).Select(r => r.Row).ToList()
            };
        }
    }
}
