using IMS.Application.Common;
using IMS.Application.Common.Interfaces;
using IMS.Application.Contracts.Identity;
using IMS.Application.Features.Purchasing.Purchases.Queries;
using IMS.Application.Features.Transfers;
using IMS.Domain.Constants;
using IMS.Domain.Enums;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IMS.Application.Features.Dashboard.Queries
{
    /// <summary>Every section is limited to what the user may see; a section without permission is null.</summary>
    public class GetDashboardQuery : IRequest<DashboardDto>
    {
        /// <summary>For the activity figures: today, 7d, month, 90d or all (the default).</summary>
        public string? Period { get; set; }
    }

    public class DashboardDto
    {
        public List<StoreStockDto> Stores { get; set; } = new();
        public List<CategoryValueDto> MainStoreCategories { get; set; } = new();
        public List<LowStockDto> LowStock { get; set; } = new();
        public int LowStockCount { get; set; }
        public PurchaseSummaryDto? Purchases { get; set; }

        /// <summary>Documents waiting for this user's decision.</summary>
        public PendingDto Pending { get; set; } = new();
        public decimal? InTransitValue { get; set; }
        public int? OpenShortages { get; set; }
        public ActivityDto Activity { get; set; } = new();
    }

    public class StoreStockDto
    {
        public long StoreId { get; set; }
        public string StoreName { get; set; } = string.Empty;
        public StoreType Type { get; set; }
        public int ItemCount { get; set; }
        public decimal Value { get; set; }
        public decimal DamagedValue { get; set; }
    }

    public class CategoryValueDto
    {
        public string CategoryName { get; set; } = string.Empty;
        public decimal Value { get; set; }
    }

    public class LowStockDto
    {
        public long ItemId { get; set; }
        public string Sku { get; set; } = string.Empty;
        public string ItemName { get; set; } = string.Empty;
        public string UnitName { get; set; } = string.Empty;
        public decimal Available { get; set; }
        public decimal MinimumStock { get; set; }
    }

    public class PurchaseSummaryDto
    {
        public int DraftCount { get; set; }
        public int SubmittedCount { get; set; }
        public int ReturnedCount { get; set; }

        /// <summary>Approved amounts by purchase month, oldest first, six months.</summary>
        public List<MonthAmountDto> Months { get; set; } = new();
    }

    public class MonthAmountDto
    {
        public string Month { get; set; } = string.Empty; // yyyy-MM
        public decimal Amount { get; set; }
    }

    public class PendingDto
    {
        public int Purchases { get; set; }
        public int StockIssues { get; set; }
        public int Distributions { get; set; }
        public int Receipts { get; set; }
    }

    public class GetDashboardQueryHandler : IRequestHandler<GetDashboardQuery, DashboardDto>
    {
        private readonly IApplicationDbContext _context;
        private readonly TransferAccess _access;
        private readonly IPermissionService _permissions;
        private readonly IMediator _mediator;

        public GetDashboardQueryHandler(
            IApplicationDbContext context, TransferAccess access, IPermissionService permissions, IMediator mediator)
        {
            _context = context;
            _access = access;
            _permissions = permissions;
            _mediator = mediator;
        }

        public async Task<DashboardDto> Handle(GetDashboardQuery request, CancellationToken cancellationToken)
        {
            await _access.EnsureAsync(PermissionModules.Dashboard, PermissionActions.View);
            var userId = _access.UserId;
            var permissions = await _permissions.GetPermissionsAsync(userId);
            bool Has(string module, string action = PermissionActions.View) => permissions.Allows(PermissionCatalog.Code(module, action));

            var seesMain = Has(PermissionModules.MainStore);
            var seesAll = Has(PermissionModules.SubStore, PermissionActions.ViewAll);
            var seesOwn = Has(PermissionModules.SubStore);
            var dto = new DashboardDto
            {
                Stores = await _context.Stores.AsNoTracking()
                    // Project stock is kept apart from the stores and is shown on the Projects page only.
                    .Where(s => s.IsActive && s.Type != StoreType.Project && (s.Type == StoreType.Main ? seesMain
                        : seesAll || (seesOwn && _context.UserStores.Any(u => u.UserId == userId && u.StoreId == s.Id))))
                    .OrderBy(s => s.Type).ThenBy(s => s.Name)
                    .Select(s => new StoreStockDto
                    {
                        StoreId = s.Id,
                        StoreName = s.Name,
                        Type = s.Type,
                        ItemCount = _context.StockBalances.Where(b => b.StoreId == s.Id && b.Quantity > 0).Select(b => b.Lot.ItemId).Distinct().Count(),
                        Value = _context.StockBalances.Where(b => b.StoreId == s.Id && b.Condition != StockCondition.Damaged).Sum(b => b.Quantity * b.Lot.UnitCost),
                        DamagedValue = _context.StockBalances.Where(b => b.StoreId == s.Id && b.Condition == StockCondition.Damaged).Sum(b => b.Quantity * b.Lot.UnitCost)
                    })
                    .ToListAsync(cancellationToken)
            };

            if (seesMain)
                await AddMainStoreAsync(dto, cancellationToken);

            if (Has(PermissionModules.Purchase))
            {
                dto.Purchases = await PurchasesAsync(cancellationToken);
                dto.Pending.Purchases = (await _mediator.Send(new GetMyPendingPurchasesQuery(), cancellationToken)).Count;
            }
            if (Has(PermissionModules.StockIssue))
            {
                dto.Pending.StockIssues = (await _mediator.Send(new GetMyPendingTransfersQuery { Type = DocumentType.StockIssue }, cancellationToken)).Count;
                dto.InTransitValue = await _context.StockTransferItems
                    .Where(i => i.Transfer.Type == DocumentType.StockIssue && (i.Approval == LineApproval.NotRequired || i.Approval == LineApproval.Approved) &&
                        (i.Transfer.Status == TransferStatus.Dispatched || i.Transfer.Status == TransferStatus.PartiallyReceived))
                    .SumAsync(i => (i.Quantity - i.GoodQuantity - i.DamagedQuantity - i.ShortQuantity) * i.Lot.UnitCost, cancellationToken);
            }
            if (Has(PermissionModules.Distribution))
                dto.Pending.Distributions = (await _mediator.Send(new GetMyPendingTransfersQuery { Type = DocumentType.Distribution }, cancellationToken)).Count;
            if (Has(PermissionModules.Receiving))
                dto.Pending.Receipts = (await _mediator.Send(new GetIncomingTransfersQuery { PageSize = 1 }, cancellationToken)).TotalCount;
            if (Has(PermissionModules.Shortage))
                dto.OpenShortages = (await _mediator.Send(new GetShortagesQuery { PageSize = 1 }, cancellationToken)).TotalCount;
            dto.Activity = await DashboardActivity.BuildAsync(_context, _access, _permissions, (m, a) => Has(m, a),
                dto.Stores.Select(s => s.StoreId).ToList(), request.Period, cancellationToken);
            return dto;
        }

        private async Task AddMainStoreAsync(DashboardDto dto, CancellationToken cancellationToken)
        {
            var main = _context.StockBalances.Where(b => b.Store.Type == StoreType.Main && b.Condition != StockCondition.Damaged);
            dto.MainStoreCategories = await _context.Categories.AsNoTracking()
                .OrderBy(c => c.Name)
                .Select(c => new CategoryValueDto
                {
                    CategoryName = c.Name,
                    Value = main.Where(b => b.Lot.Item.CategoryId == c.Id).Sum(b => b.Quantity * b.Lot.UnitCost)
                })
                .ToListAsync(cancellationToken);

            var low = _context.Items.AsNoTracking()
                .Where(i => i.IsActive && i.MinimumStock > 0)
                .Select(i => new LowStockDto
                {
                    ItemId = i.Id,
                    Sku = i.Sku,
                    ItemName = i.Name,
                    UnitName = i.BaseUnit.Name,
                    MinimumStock = i.MinimumStock,
                    Available = main.Where(b => b.Lot.ItemId == i.Id).Sum(b => b.Quantity)
                })
                .Where(i => i.Available <= i.MinimumStock);
            dto.LowStockCount = await low.CountAsync(cancellationToken);
            dto.LowStock = await low.OrderBy(i => i.Available / i.MinimumStock).ThenBy(i => i.ItemName).Take(8).ToListAsync(cancellationToken);
        }

        private async Task<PurchaseSummaryDto> PurchasesAsync(CancellationToken cancellationToken)
        {
            var today = LocalTime.Today;
            var first = new DateOnly(today.Year, today.Month, 1).AddMonths(-5);
            var amounts = await _context.PurchaseItems
                .Where(i => i.Purchase.Status == PurchaseStatus.Approved && i.Purchase.PurchaseDate >= first)
                .GroupBy(i => new { i.Purchase.PurchaseDate.Year, i.Purchase.PurchaseDate.Month })
                .Select(g => new { g.Key.Year, g.Key.Month, Amount = g.Sum(i => i.LineTotal) })
                .ToListAsync(cancellationToken);
            var counts = await _context.Purchases.GroupBy(p => p.Status)
                .Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(g => g.Key, g => g.Count, cancellationToken);

            return new PurchaseSummaryDto
            {
                DraftCount = counts.GetValueOrDefault(PurchaseStatus.Draft),
                SubmittedCount = counts.GetValueOrDefault(PurchaseStatus.Submitted),
                ReturnedCount = counts.GetValueOrDefault(PurchaseStatus.Returned),
                Months = Enumerable.Range(0, 6).Select(n => first.AddMonths(n)).Select(m => new MonthAmountDto
                {
                    Month = m.ToString("yyyy-MM"),
                    Amount = amounts.Where(a => a.Year == m.Year && a.Month == m.Month).Sum(a => a.Amount)
                }).ToList()
            };
        }
    }
}
