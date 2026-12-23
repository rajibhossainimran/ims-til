using FluentValidation;
using IMS.Application.Common.Exceptions;
using IMS.Application.Common.Interfaces;
using IMS.Application.Common.Models;
using IMS.Domain.Entities.Catalog;
using IMS.Domain.Enums;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IMS.Application.Features.Inventory
{
    // ============= ITEM-WISE STOCK =============
    public class GetStoreStockQuery : IRequest<PaginatedList<StockItemDto>>
    {
        public long StoreId { get; set; }
        public string? Search { get; set; }
        public long? CategoryId { get; set; }

        /// <summary>Only items with a quantity; otherwise all active items, including those at zero.</summary>
        public bool InStockOnly { get; set; }
        public bool LowOnly { get; set; }
        public int PageNumber { get; set; } = 1;
        public int PageSize { get; set; } = 20;
    }

    public class GetStoreStockQueryValidator : AbstractValidator<GetStoreStockQuery>
    {
        public GetStoreStockQueryValidator()
        {
            RuleFor(x => x.PageNumber).InclusiveBetween(1, 1_000_000);
            RuleFor(x => x.PageSize).InclusiveBetween(1, 500);
        }
    }

    public class GetStoreStockQueryHandler : IRequestHandler<GetStoreStockQuery, PaginatedList<StockItemDto>>
    {
        private readonly IApplicationDbContext _context;
        private readonly IStoreAccess _access;

        public GetStoreStockQueryHandler(IApplicationDbContext context, IStoreAccess access)
        {
            _context = context;
            _access = access;
        }

        public async Task<PaginatedList<StockItemDto>> Handle(GetStoreStockQuery request, CancellationToken cancellationToken)
        {
            await _access.EnsureCanViewAsync(request.StoreId, cancellationToken);

            var items = _context.Items.AsNoTracking();
            if (request.CategoryId != null)
                items = items.Where(i => i.CategoryId == request.CategoryId);
            if (!string.IsNullOrWhiteSpace(request.Search))
            {
                var search = request.Search.Trim().ToLower();
                items = items.Where(i => i.Name.ToLower().Contains(search) || i.Sku.ToLower().Contains(search));
            }

            var isMain = await _context.Stores.AnyAsync(
                s => s.Id == request.StoreId && s.Type == StoreType.Main, cancellationToken);
            var stock = StockProjection.Items(_context, items, request.StoreId, isMain)
                .Where(x => x.Row.Available > 0 || x.Row.Damaged > 0 || (!request.InStockOnly && x.IsActive));
            if (request.LowOnly)
                stock = stock.Where(x => isMain && x.Row.MinimumStock > 0 && x.Row.Available <= x.Row.MinimumStock);

            var total = await stock.CountAsync(cancellationToken);
            var page = await stock
                .OrderBy(x => x.Row.ItemName).ThenBy(x => x.Row.ItemId)
                .Skip((request.PageNumber - 1) * request.PageSize)
                .Take(request.PageSize)
                .Select(x => x.Row)
                .ToListAsync(cancellationToken);
            return new PaginatedList<StockItemDto>(page, total, request.PageNumber, request.PageSize);
        }
    }

    // ============= CATEGORY-WISE STOCK =============
    public class GetStoreCategoryStockQuery : IRequest<List<StockCategoryDto>>
    {
        public long StoreId { get; set; }
    }

    public class GetStoreCategoryStockQueryHandler : IRequestHandler<GetStoreCategoryStockQuery, List<StockCategoryDto>>
    {
        private readonly IApplicationDbContext _context;
        private readonly IStoreAccess _access;

        public GetStoreCategoryStockQueryHandler(IApplicationDbContext context, IStoreAccess access)
        {
            _context = context;
            _access = access;
        }

        public async Task<List<StockCategoryDto>> Handle(GetStoreCategoryStockQuery request, CancellationToken cancellationToken)
        {
            await _access.EnsureCanViewAsync(request.StoreId, cancellationToken);
            return await _context.Categories.AsNoTracking()
                .OrderBy(c => c.Name)
                .Select(c => new StockCategoryDto
                {
                    CategoryId = c.Id,
                    CategoryName = c.Name,
                    ItemCount = _context.StockBalances
                        .Where(b => b.StoreId == request.StoreId && b.Lot.Item.CategoryId == c.Id
                            && b.Condition == StockCondition.Good && b.Quantity > 0)
                        .Select(b => b.Lot.ItemId).Distinct().Count(),
                    Value = _context.StockBalances
                        .Where(b => b.StoreId == request.StoreId && b.Lot.Item.CategoryId == c.Id
                            && b.Condition != StockCondition.Damaged) // reserved stock is still here
                        .Sum(b => b.Quantity * b.Lot.UnitCost)
                })
                .ToListAsync(cancellationToken);
        }
    }

    // ============= ITEM DETAILS, BATCH BY BATCH =============
    public class GetStoreItemDetailQuery : IRequest<StockItemDetailDto>
    {
        public long StoreId { get; set; }
        public long ItemId { get; set; }

        /// <summary>Also show lots that have run out in this store.</summary>
        public bool IncludeEmpty { get; set; }
    }

    public class GetStoreItemDetailQueryHandler : IRequestHandler<GetStoreItemDetailQuery, StockItemDetailDto>
    {
        private readonly IApplicationDbContext _context;
        private readonly IStoreAccess _access;

        public GetStoreItemDetailQueryHandler(IApplicationDbContext context, IStoreAccess access)
        {
            _context = context;
            _access = access;
        }

        public async Task<StockItemDetailDto> Handle(GetStoreItemDetailQuery request, CancellationToken cancellationToken)
        {
            await _access.EnsureCanViewAsync(request.StoreId, cancellationToken);

            var isMain = await _context.Stores.AnyAsync(
                s => s.Id == request.StoreId && s.Type == StoreType.Main, cancellationToken);
            var item = await StockProjection.Items(
                    _context, _context.Items.AsNoTracking().Where(i => i.Id == request.ItemId), request.StoreId, isMain)
                .Select(x => x.Row)
                .FirstOrDefaultAsync(cancellationToken) ?? throw new NotFoundException(nameof(Item), request.ItemId);

            // Current = the item's latest purchase anywhere, so every store labels a lot the same way.
            var current = await _context.StockLots
                .Where(l => l.ItemId == request.ItemId && l.Source != StockLotSource.OpeningPrevious)
                .OrderByDescending(l => l.ReceivedDate).ThenByDescending(l => l.Id)
                .Select(l => new { l.Id, PurchaseId = l.PurchaseItem != null ? l.PurchaseItem.PurchaseId : (long?)null })
                .FirstOrDefaultAsync(cancellationToken);

            var balances = _context.StockBalances.Where(b => b.StoreId == request.StoreId);
            var lots = await _context.StockLots.AsNoTracking()
                .Where(l => l.ItemId == request.ItemId && balances.Any(b => b.LotId == l.Id && (request.IncludeEmpty || b.Quantity > 0)))
                .OrderByDescending(l => l.ReceivedDate).ThenByDescending(l => l.Id)
                .Select(l => new StockLotDto
                {
                    LotId = l.Id,
                    LotNo = l.LotNo,
                    Source = l.Source,
                    PurchaseId = l.PurchaseItem != null ? l.PurchaseItem.PurchaseId : null,
                    PurchaseReferenceNo = l.PurchaseItem != null ? l.PurchaseItem.Purchase.ReferenceNo : null,
                    SupplierName = l.PurchaseItem != null ? (l.PurchaseItem.Supplier != null ? l.PurchaseItem.Supplier.Name : l.PurchaseItem.Purchase.Supplier!.Name) : null,
                    ReceivedDate = l.ReceivedDate,
                    UnitCost = l.UnitCost,
                    BatchNo = l.BatchNo,
                    ExpiryDate = l.ExpiryDate,
                    Available = balances.Where(b => b.LotId == l.Id && b.Condition == StockCondition.Good).Sum(b => b.Quantity),
                    Damaged = balances.Where(b => b.LotId == l.Id && b.Condition == StockCondition.Damaged).Sum(b => b.Quantity),
                    Value = balances.Where(b => b.LotId == l.Id && b.Condition == StockCondition.Good).Sum(b => b.Quantity) * l.UnitCost
                })
                .ToListAsync(cancellationToken);

            bool IsCurrent(StockLotDto lot) => current != null &&
                (lot.LotId == current.Id || (lot.PurchaseId != null && lot.PurchaseId == current.PurchaseId));
            return new StockItemDetailDto
            {
                Item = item,
                CurrentPurchase = lots.Where(IsCurrent).ToList(),
                PreviousPurchases = lots.Where(l => !IsCurrent(l)).ToList()
            };
        }
    }

    // ============= LEDGER =============
    public class GetStockLedgerQuery : IRequest<PaginatedList<StockLedgerDto>>
    {
        public long StoreId { get; set; }
        public long? ItemId { get; set; }
        public long? LotId { get; set; }
        public StockMovementType? MovementType { get; set; }
        public DateTime? From { get; set; }
        public DateTime? To { get; set; }
        public int PageNumber { get; set; } = 1;
        public int PageSize { get; set; } = 50;
    }

    public class GetStockLedgerQueryValidator : AbstractValidator<GetStockLedgerQuery>
    {
        public GetStockLedgerQueryValidator()
        {
            RuleFor(x => x.PageNumber).InclusiveBetween(1, 1_000_000);
            RuleFor(x => x.PageSize).InclusiveBetween(1, 500);
        }
    }

    public class GetStockLedgerQueryHandler : IRequestHandler<GetStockLedgerQuery, PaginatedList<StockLedgerDto>>
    {
        private readonly IApplicationDbContext _context;
        private readonly IStoreAccess _access;

        public GetStockLedgerQueryHandler(IApplicationDbContext context, IStoreAccess access)
        {
            _context = context;
            _access = access;
        }

        public async Task<PaginatedList<StockLedgerDto>> Handle(GetStockLedgerQuery request, CancellationToken cancellationToken)
        {
            await _access.EnsureCanViewAsync(request.StoreId, cancellationToken);

            // A time without zone is taken as UTC, which is how the ledger is stored.
            static DateTime Utc(DateTime value) =>
                value.Kind == DateTimeKind.Unspecified ? DateTime.SpecifyKind(value, DateTimeKind.Utc) : value.ToUniversalTime();

            var query = _context.StockLedger.AsNoTracking().Where(e => e.StoreId == request.StoreId);
            if (request.ItemId != null) query = query.Where(e => e.Lot.ItemId == request.ItemId);
            if (request.LotId != null) query = query.Where(e => e.LotId == request.LotId);
            if (request.MovementType != null) query = query.Where(e => e.MovementType == request.MovementType);
            if (request.From is { } from) { var utc = Utc(from); query = query.Where(e => e.PostedAt >= utc); }
            if (request.To is { } to) { var utc = Utc(to); query = query.Where(e => e.PostedAt < utc); }

            var total = await query.CountAsync(cancellationToken);
            var entries = await query
                .OrderByDescending(e => e.PostedAt).ThenByDescending(e => e.Id)
                .Skip((request.PageNumber - 1) * request.PageSize)
                .Take(request.PageSize)
                .Select(e => new StockLedgerDto
                {
                    Id = e.Id,
                    PostedAt = e.PostedAt,
                    ItemId = e.Lot.ItemId,
                    Sku = e.Lot.Item.Sku,
                    ItemName = e.Lot.Item.Name,
                    LotNo = e.Lot.LotNo,
                    Condition = e.Condition,
                    MovementType = e.MovementType,
                    Quantity = e.Quantity,
                    LotBalanceAfter = e.BalanceAfter,
                    // Like a bank statement: the whole item in this store, all batches, after this entry.
                    // Each condition is its own account, so a damaged entry shows the damaged stock.
                    ItemBalanceAfter = _context.StockLedger
                        .Where(o => o.StoreId == e.StoreId && o.Lot.ItemId == e.Lot.ItemId && o.Condition == e.Condition
                            && (o.PostedAt < e.PostedAt || (o.PostedAt == e.PostedAt && o.Id <= e.Id)))
                        .Sum(o => o.Quantity),
                    Party =
                        e.MovementType == StockMovementType.Opening ? "Opening stock"
                        : e.MovementType == StockMovementType.PurchaseIn ? (e.Lot.PurchaseItem!.Supplier != null ? e.Lot.PurchaseItem.Supplier.Name : e.Lot.PurchaseItem.Purchase.Supplier!.Name)
                        : e.MovementType == StockMovementType.ReceiptIn || e.MovementType == StockMovementType.DamagedIn
                            ? _context.ReceiptItems.Where(r => r.Id == e.SourceLineId).Select(r => r.TransferItem.Transfer.FromStore.Name).FirstOrDefault()
                        : e.MovementType == StockMovementType.ShortageDelivered
                            ? _context.ShortageResolutions.Where(r => r.Id == e.SourceLineId).Select(r => r.ReceiptItem.TransferItem.Transfer.FromStore.Name).FirstOrDefault()
                        : e.MovementType == StockMovementType.ShortageReturned
                            ? _context.ShortageResolutions.Where(r => r.Id == e.SourceLineId).Select(r => r.ReceiptItem.TransferItem.Transfer.ToStore!.Name).FirstOrDefault()
                        : e.MovementType == StockMovementType.IssueOut || e.MovementType == StockMovementType.DistributionOut
                            || e.MovementType == StockMovementType.Reserved || e.MovementType == StockMovementType.ReservationReleased
                            ? _context.StockTransferItems.Where(i => i.Id == e.SourceLineId).Select(i => i.Transfer.ToStore != null ? i.Transfer.ToStore.Name
                                : i.Transfer.RecipientUser != null ? i.Transfer.RecipientUser.FullName ?? i.Transfer.RecipientUser.Username
                                : i.Transfer.RecipientDepartment!.Name).FirstOrDefault()
                        : e.MovementType == StockMovementType.ReturnIn
                            ? _context.StockReturnItems.Where(i => i.Id == e.SourceLineId).Select(i => i.Return.SourceStore != null ? i.Return.SourceStore.Name
                                : i.Return.SourceUser != null ? i.Return.SourceUser.FullName ?? i.Return.SourceUser.Username
                                : i.Return.SourceDepartment != null ? i.Return.SourceDepartment.Name : i.Return.SourceName).FirstOrDefault()
                        : e.MovementType == StockMovementType.ReturnOut
                            ? _context.StockReturnItems.Where(i => i.Id == e.SourceLineId).Select(i => i.Return.Store.Name).FirstOrDefault()
                        : null,
                    DocumentNo = e.DocumentNo,
                    SourceLineId = e.SourceLineId,
                    PurchaseId = e.Lot.PurchaseItem != null ? e.Lot.PurchaseItem.PurchaseId : null,
                    ForProject = e.Lot.PurchaseItem != null && e.Lot.PurchaseItem.Purchase.ProjectStoreId != null,
                    PostedByName = _context.Users.Where(u => u.Id == e.PostedBy).Select(u => u.FullName ?? u.Username).FirstOrDefault(),
                    Remarks = e.Remarks
                })
                .ToListAsync(cancellationToken);
            await LinkDocumentsAsync(entries, cancellationToken);
            return new PaginatedList<StockLedgerDto>(entries, total, request.PageNumber, request.PageSize);
        }

        private static readonly StockMovementType[] SentOut =
            [StockMovementType.IssueOut, StockMovementType.DistributionOut, StockMovementType.Reserved, StockMovementType.ReservationReleased];
        private static readonly StockMovementType[] Received = [StockMovementType.ReceiptIn, StockMovementType.DamagedIn];
        private static readonly StockMovementType[] Settled = [StockMovementType.ShortageDelivered, StockMovementType.ShortageReturned];
        private static readonly StockMovementType[] Returned = [StockMovementType.ReturnIn, StockMovementType.ReturnOut];

        /// <summary>Which page each entry's document opens on, looked up once for the whole page of entries.</summary>
        private async Task LinkDocumentsAsync(List<StockLedgerDto> entries, CancellationToken cancellationToken)
        {
            List<long> Lines(StockMovementType[] types) => entries.Where(e => types.Contains(e.MovementType)).Select(e => e.SourceLineId).Distinct().ToList();
            var sent = Lines(SentOut);
            var received = Lines(Received);
            var settled = Lines(Settled);
            var returned = Lines(Returned);

            var sentTo = await _context.StockTransferItems.AsNoTracking().Where(i => sent.Contains(i.Id))
                .Select(i => new { i.Id, i.TransferId, i.Transfer.Type, Project = i.Transfer.FromStore.Type == StoreType.Project })
                .ToDictionaryAsync(i => i.Id, cancellationToken);
            // Projected first: the dictionary is built in memory, where the related rows are not loaded.
            var receivedOn = await _context.ReceiptItems.AsNoTracking().Where(i => received.Contains(i.Id))
                .Select(i => new { i.Id, i.TransferItem.TransferId })
                .ToDictionaryAsync(i => i.Id, i => i.TransferId, cancellationToken);
            var settledOn = await _context.ShortageResolutions.AsNoTracking().Where(r => settled.Contains(r.Id))
                .Select(r => new { r.Id, r.ReceiptItem.TransferItem.TransferId, r.ReceiptItem.TransferItem.Transfer.Type,
                    Project = r.ReceiptItem.TransferItem.Transfer.FromStore.Type == StoreType.Project })
                .ToDictionaryAsync(r => r.Id, cancellationToken);
            var returnedOn = await _context.StockReturnItems.AsNoTracking().Where(i => returned.Contains(i.Id))
                .Select(i => new { i.Id, i.ReturnId })
                .ToDictionaryAsync(i => i.Id, i => i.ReturnId, cancellationToken);

            static string Voucher(DocumentType type, bool project) =>
                type == DocumentType.StockIssue ? "issue" : project ? "projectDistribution" : "distribution";

            foreach (var e in entries)
            {
                (e.DocumentKind, e.DocumentId) = e.MovementType switch
                {
                    StockMovementType.PurchaseIn when e.PurchaseId != null => (e.ForProject ? "projectPurchase" : "purchase", e.PurchaseId),
                    _ when SentOut.Contains(e.MovementType) && sentTo.TryGetValue(e.SourceLineId, out var t) => (Voucher(t.Type, t.Project), t.TransferId),
                    _ when Received.Contains(e.MovementType) && receivedOn.TryGetValue(e.SourceLineId, out var transferId) => ("receipt", transferId),
                    // Short goods delivered later arrive at the receiver; short goods sent back return to the sender.
                    StockMovementType.ShortageDelivered when settledOn.TryGetValue(e.SourceLineId, out var s) => ("receipt", s.TransferId),
                    StockMovementType.ShortageReturned when settledOn.TryGetValue(e.SourceLineId, out var s) => (Voucher(s.Type, s.Project), s.TransferId),
                    _ when Returned.Contains(e.MovementType) && returnedOn.TryGetValue(e.SourceLineId, out var returnId) => ("return", returnId),
                    _ => ((string?)null, (long?)null)
                };
            }
        }
    }

    internal static class StockProjection
    {
        internal sealed class ItemRow
        {
            public bool IsActive { get; set; }
            public StockItemDto Row { get; set; } = null!;
        }

        public static IQueryable<ItemRow> Items(IApplicationDbContext context, IQueryable<Item> items, long storeId, bool isMain) =>
            items.Select(i => new ItemRow
            {
                IsActive = i.IsActive,
                Row = new StockItemDto
                {
                    ItemId = i.Id,
                    Sku = i.Sku,
                    ItemName = i.Name,
                    CategoryName = i.Category.Name,
                    UnitName = i.BaseUnit.Name,
                    MinimumStock = i.MinimumStock,
                    Available = context.StockBalances
                        .Where(b => b.StoreId == storeId && b.Lot.ItemId == i.Id && b.Condition == StockCondition.Good)
                        .Sum(b => b.Quantity),
                    Reserved = context.StockBalances
                        .Where(b => b.StoreId == storeId && b.Lot.ItemId == i.Id && b.Condition == StockCondition.Reserved)
                        .Sum(b => b.Quantity),
                    Damaged = context.StockBalances
                        .Where(b => b.StoreId == storeId && b.Lot.ItemId == i.Id && b.Condition == StockCondition.Damaged)
                        .Sum(b => b.Quantity),
                    Value = context.StockBalances
                        .Where(b => b.StoreId == storeId && b.Lot.ItemId == i.Id && b.Condition != StockCondition.Damaged)
                        .Sum(b => b.Quantity * b.Lot.UnitCost),
                    IsLow = isMain && i.MinimumStock > 0 && context.StockBalances
                        .Where(b => b.StoreId == storeId && b.Lot.ItemId == i.Id && b.Condition == StockCondition.Good)
                        .Sum(b => b.Quantity) <= i.MinimumStock
                }
            });
    }
}
