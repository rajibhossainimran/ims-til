using FluentValidation;
using IMS.Application.Common;
using IMS.Application.Common.Exceptions;
using IMS.Application.Common.Interfaces;
using IMS.Application.Common.Models;
using IMS.Application.Contracts.Identity;
using IMS.Application.Features.Transfers;
using IMS.Domain.Constants;
using IMS.Domain.Entities.Inventory;
using IMS.Domain.Entities.Transfers;
using IMS.Domain.Enums;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IMS.Application.Features.Returns
{
    // ============= CREATE =============
    /// <summary>Takes goods back into a store and posts them at once. A return cannot be changed afterwards.</summary>
    public class CreateStockReturnCommand : IRequest<long>
    {
        /// <summary>The store that takes the goods.</summary>
        public long StoreId { get; set; }
        public ReturnSource Source { get; set; }
        public long? SourceStoreId { get; set; }
        public long? SourceUserId { get; set; }
        public long? SourceDepartmentId { get; set; }
        public string? SourceName { get; set; }
        public string Remarks { get; set; } = string.Empty;
        public List<ReturnLineInput> Items { get; set; } = new();
    }

    public class ReturnLineInput
    {
        /// <summary>The batch the goods belong to. Not used for an external return, which makes a new batch.</summary>
        public long? LotId { get; set; }

        /// <summary>External only.</summary>
        public long? ItemId { get; set; }

        /// <summary>External only: price of one base unit of the new batch.</summary>
        public decimal? UnitCost { get; set; }

        /// <summary>In base units.</summary>
        public decimal Quantity { get; set; }
        public StockCondition Condition { get; set; } = StockCondition.Good;
        public List<string> SerialNumbers { get; set; } = new();
        public string? Remarks { get; set; }
    }

    public class CreateStockReturnCommandValidator : AbstractValidator<CreateStockReturnCommand>
    {
        public CreateStockReturnCommandValidator()
        {
            RuleFor(x => x.Source).IsInEnum();
            RuleFor(x => x.Remarks).NotEmpty().WithMessage("Write why the goods came back.").MaximumLength(1000);
            RuleFor(x => x.SourceName).NotEmpty().When(x => x.Source == ReturnSource.External)
                .WithMessage("Write who brought the goods.").MaximumLength(200);
            RuleFor(x => x.Items).NotEmpty().WithMessage("Add at least one item.").Must(i => i.Count <= 200);
            RuleForEach(x => x.Items).ChildRules(line =>
            {
                line.RuleFor(l => l.Quantity).GreaterThan(0).PrecisionScale(18, 3, true);
                line.RuleFor(l => l.Condition).Must(c => c is StockCondition.Good or StockCondition.Damaged)
                    .WithMessage("Condition must be good or damaged.");
                line.RuleFor(l => l.SerialNumbers).NotNull();
                line.RuleFor(l => l.Remarks).MaximumLength(1000);
                line.RuleFor(l => l.UnitCost).GreaterThanOrEqualTo(0).PrecisionScale(18, 6, true);
            });
            RuleForEach(x => x.Items).Must(l => l.ItemId != null && l.UnitCost != null)
                .When(x => x.Source == ReturnSource.External).WithMessage("Choose the item and its price.");
            RuleForEach(x => x.Items).Must(l => l.LotId != null)
                .When(x => x.Source != ReturnSource.External).WithMessage("Choose the batch.");
        }
    }

    public class CreateStockReturnCommandHandler : IRequestHandler<CreateStockReturnCommand, long>
    {
        private readonly IApplicationDbContext _context;
        private readonly TransferAccess _access;
        private readonly IStockPostingService _posting;
        private readonly IDocumentNumberService _numbers;

        public CreateStockReturnCommandHandler(IApplicationDbContext context, TransferAccess access, IStockPostingService posting,
            IDocumentNumberService numbers)
        {
            _context = context;
            _access = access;
            _posting = posting;
            _numbers = numbers;
        }

        /// <summary>The Main Store takes back from sub-stores and people; a sub-store from people and from outside.</summary>
        public static readonly IReadOnlyDictionary<StoreType, ReturnSource[]> Allowed = new Dictionary<StoreType, ReturnSource[]>
        {
            [StoreType.Main] = [ReturnSource.SubStore, ReturnSource.User, ReturnSource.Department],
            [StoreType.Sub] = [ReturnSource.User, ReturnSource.Department, ReturnSource.External],
            [StoreType.Project] = [ReturnSource.User]
        };

        public Task<long> Handle(CreateStockReturnCommand request, CancellationToken cancellationToken) =>
            _context.ExecuteInTransactionAsync(() => CreateAsync(request, cancellationToken), cancellationToken);

        private async Task<long> CreateAsync(CreateStockReturnCommand request, CancellationToken cancellationToken)
        {
            await _access.EnsureAsync(PermissionModules.StockReturn, PermissionActions.Create);
            var store = await _context.Stores.AsNoTracking().FirstOrDefaultAsync(s => s.Id == request.StoreId, cancellationToken)
                ?? throw new NotFoundException("Store", request.StoreId);
            if (!store.IsActive) throw new BadRequestException($"{store.Name} is inactive.");
            // The Main Store is open to its own people only; a sub-store to the users assigned to it.
            if (store.Type == StoreType.Main) await _access.EnsureAsync(PermissionModules.MainStore, PermissionActions.View);
            await _access.EnsureCanActOnStoreAsync(store.Id, cancellationToken);
            if (!Allowed[store.Type].Contains(request.Source))
                throw new BadRequestException(store.Type switch
                {
                    StoreType.Main => "The Main Store takes returns from a sub-store, a user or a department.",
                    StoreType.Project => "A project takes returns from its members only.",
                    _ => "A sub-store takes returns from a user, a department or someone outside."
                });
            if (store.Type == StoreType.Project &&
                !await _context.ProjectMembers.AnyAsync(m => m.StoreId == store.Id && m.UserId == request.SourceUserId, cancellationToken))
                throw new BadRequestException("Choose a member of the project.");

            var stockReturn = new StockReturn
            {
                StoreId = store.Id,
                Source = request.Source,
                Remarks = request.Remarks.Trim(),
                ReturnNo = await _numbers.NextAsync("RET", DateTime.UtcNow.Year, cancellationToken)
            };
            switch (request.Source)
            {
                case ReturnSource.SubStore:
                    if (request.SourceStoreId == store.Id ||
                        !await _context.Stores.AnyAsync(s => s.Id == request.SourceStoreId && s.Type == StoreType.Sub, cancellationToken))
                        throw new BadRequestException("Choose the sub-store the goods came from.");
                    stockReturn.SourceStoreId = request.SourceStoreId;
                    break;
                case ReturnSource.User:
                    if (!await _context.Users.AnyAsync(u => u.Id == request.SourceUserId, cancellationToken))
                        throw new BadRequestException("Choose the user who returned the goods.");
                    stockReturn.SourceUserId = request.SourceUserId;
                    break;
                case ReturnSource.Department:
                    if (!await _context.Departments.AnyAsync(d => d.Id == request.SourceDepartmentId, cancellationToken))
                        throw new BadRequestException("Choose the department that returned the goods.");
                    stockReturn.SourceDepartmentId = request.SourceDepartmentId;
                    break;
                default:
                    stockReturn.SourceName = request.SourceName!.Trim();
                    break;
            }

            var external = request.Source == ReturnSource.External;
            var lines = new List<(StockReturnItem Line, StockLot Lot)>();
            foreach (var input in request.Items)
            {
                StockLot lot;
                if (external)
                {
                    var item = await _context.Items.Include(i => i.BaseUnit)
                        .FirstOrDefaultAsync(i => i.Id == input.ItemId && i.IsActive, cancellationToken)
                        ?? throw new BadRequestException("An item is not found or inactive.");
                    lot = new StockLot
                    {
                        LotNo = $"{stockReturn.ReturnNo}-{lines.Count + 1}",
                        Item = item,
                        Source = StockLotSource.Returned,
                        ReceivedDate = LocalTime.Today,
                        UnitCost = input.UnitCost!.Value
                    };
                    _context.StockLots.Add(lot);
                }
                else
                {
                    lot = await _context.StockLots.Include(l => l.Item).ThenInclude(i => i.BaseUnit)
                        .FirstOrDefaultAsync(l => l.Id == input.LotId, cancellationToken)
                        ?? throw new NotFoundException("Batch", input.LotId!);
                    if (lines.Any(l => l.Lot.Id == lot.Id && l.Line.Condition == input.Condition))
                        throw new BadRequestException($"{lot.Item.Name}, batch {lot.LotNo} is repeated.");
                }

                var serials = TransferAccess.NormalizeSerials(input.SerialNumbers);
                TransferAccess.EnsureQuantity(input.Quantity, lot, serials.Count);
                var line = new StockReturnItem
                {
                    Item = lot.Item,
                    Lot = lot,
                    Quantity = input.Quantity,
                    Condition = input.Condition,
                    SerialNumbers = serials,
                    Remarks = string.IsNullOrWhiteSpace(input.Remarks) ? null : input.Remarks.Trim()
                };
                stockReturn.Items.Add(line);
                lines.Add((line, lot));
            }
            if (lines.SelectMany(l => l.Line.SerialNumbers.Select(s => (l.Lot.ItemId, s))).GroupBy(x => x).Any(g => g.Count() > 1))
                throw new BadRequestException("A serial number is repeated.");

            _context.StockReturns.Add(stockReturn);
            await _context.SaveChangesAsync(cancellationToken);

            var movements = new List<StockMovement>();
            foreach (var (line, lot) in lines)
            {
                if (stockReturn.SourceStoreId is long from)
                    movements.Add(new StockMovement(from, lot.Id, StockCondition.Good, StockMovementType.ReturnOut, -line.Quantity,
                        line.Id, stockReturn.ReturnNo, stockReturn.Remarks));
                movements.Add(new StockMovement(store.Id, lot.Id, line.Condition, StockMovementType.ReturnIn, line.Quantity,
                    line.Id, stockReturn.ReturnNo, line.Remarks ?? stockReturn.Remarks));
            }
            await _posting.PostAsync(movements, cancellationToken);

            foreach (var (line, lot) in lines.OrderBy(l => l.Lot.Id))
            {
                if (stockReturn.SourceStoreId != null)
                    await _access.MoveSerialsAsync(lot.Id, line.SerialNumbers, stockReturn.SourceStoreId, StockCondition.Good,
                        store.Id, line.Condition, cancellationToken);
                else
                    await TakeBackSerialsAsync(lot, line, store.Id, cancellationToken);
            }
            await _context.SaveChangesAsync(cancellationToken);
            return stockReturn.Id;
        }

        /// <summary>
        /// Pieces from a person or from outside: a piece that left the stores comes back to its own batch, and a piece
        /// the system has never seen joins the chosen batch. A piece that is in a store cannot be returned.
        /// </summary>
        private async Task TakeBackSerialsAsync(StockLot lot, StockReturnItem line, long storeId, CancellationToken cancellationToken)
        {
            if (line.SerialNumbers.Count == 0) return;
            var known = await _context.ItemSerials.Include(s => s.Lot)
                .Where(s => s.ItemId == lot.ItemId && line.SerialNumbers.Contains(s.SerialNo))
                .ToDictionaryAsync(s => s.SerialNo, cancellationToken);
            foreach (var serial in line.SerialNumbers)
            {
                if (!known.TryGetValue(serial, out var piece))
                {
                    _context.ItemSerials.Add(new ItemSerial { ItemId = lot.ItemId, SerialNo = serial, LotId = lot.Id, StoreId = storeId, Condition = line.Condition });
                    continue;
                }
                if (piece.StoreId != null)
                    throw new BadRequestException($"Serial {serial} is already in a store.");
                if (piece.LotId != lot.Id)
                    throw new BadRequestException($"Serial {serial} belongs to batch {piece.Lot.LotNo}; choose that batch.");
                piece.StoreId = storeId;
                piece.Condition = line.Condition;
            }
        }
    }

    // ============= LIST =============
    public class GetStockReturnsQuery : PagedQuery, IRequest<PaginatedList<StockReturnListDto>>
    {
        public long? StoreId { get; set; }
        public ReturnSource? Source { get; set; }
        public string? Search { get; set; }
    }

    public class GetStockReturnsQueryValidator : PagedQueryValidator<GetStockReturnsQuery>
    {
    }

    public class StockReturnListDto
    {
        public long Id { get; set; }
        public string ReturnNo { get; set; } = string.Empty;
        public long StoreId { get; set; }
        public string StoreName { get; set; } = string.Empty;
        public ReturnSource Source { get; set; }

        /// <summary>The sub-store, user, department or outside party the goods came from.</summary>
        public string SourceText { get; set; } = string.Empty;
        public int LineCount { get; set; }
        public decimal Value { get; set; }
        public string Remarks { get; set; } = string.Empty;
        public DateTime CreatedAt { get; set; }
        public string? CreatedByName { get; set; }
    }

    public class StockReturnDto : StockReturnListDto
    {
        public long? SourceStoreId { get; set; }
        public long? SourceUserId { get; set; }
        public long? SourceDepartmentId { get; set; }
        public List<StockReturnItemDto> Items { get; set; } = new();
    }

    public class StockReturnItemDto
    {
        public long Id { get; set; }
        public long ItemId { get; set; }
        public string Sku { get; set; } = string.Empty;
        public string ItemName { get; set; } = string.Empty;
        public string CategoryName { get; set; } = string.Empty;
        public long LotId { get; set; }
        public string LotNo { get; set; } = string.Empty;
        public string UnitName { get; set; } = string.Empty;
        public decimal UnitCost { get; set; }
        public decimal Quantity { get; set; }
        public StockCondition Condition { get; set; }
        public List<string> SerialNumbers { get; set; } = new();
        public string? Remarks { get; set; }
    }

    internal static class ReturnVisibility
    {
        /// <summary>
        /// Returns into the Main Store are open to everyone with the permission. Returns into a sub-store, or out of one,
        /// are limited to its assigned users, unless they may view all sub-stores.
        /// </summary>
        public static async Task<IQueryable<StockReturn>> VisibleAsync(IApplicationDbContext context, TransferAccess access,
            IPermissionService permissions)
        {
            await access.EnsureAsync(PermissionModules.StockReturn, PermissionActions.View);
            var query = context.StockReturns.AsNoTracking();
            var granted = await permissions.GetPermissionsAsync(access.UserId);
            var seesProjects = granted.Allows(PermissionCatalog.Code(PermissionModules.Project, PermissionActions.View));
            if (granted.Allows(PermissionCatalog.Code(PermissionModules.SubStore, PermissionActions.ViewAll)))
                return seesProjects ? query : query.Where(r => r.Store.Type != StoreType.Project);
            var userId = access.UserId;
            return query.Where(r => r.Store.Type == StoreType.Main || (seesProjects && r.Store.Type == StoreType.Project) ||
                context.UserStores.Any(u => u.UserId == userId && (u.StoreId == r.StoreId || u.StoreId == r.SourceStoreId)));
        }
    }

    public class GetStockReturnsQueryHandler : IRequestHandler<GetStockReturnsQuery, PaginatedList<StockReturnListDto>>
    {
        private readonly IApplicationDbContext _context;
        private readonly TransferAccess _access;
        private readonly IPermissionService _permissions;

        public GetStockReturnsQueryHandler(IApplicationDbContext context, TransferAccess access, IPermissionService permissions)
        {
            _context = context;
            _access = access;
            _permissions = permissions;
        }

        public async Task<PaginatedList<StockReturnListDto>> Handle(GetStockReturnsQuery request, CancellationToken cancellationToken)
        {
            var query = await ReturnVisibility.VisibleAsync(_context, _access, _permissions);
            if (request.StoreId != null) query = query.Where(r => r.StoreId == request.StoreId || r.SourceStoreId == request.StoreId);
            if (request.Source != null) query = query.Where(r => r.Source == request.Source);
            if (!string.IsNullOrWhiteSpace(request.Search))
            {
                var search = request.Search.Trim().ToLower();
                query = query.Where(r => r.ReturnNo.ToLower().Contains(search) || r.Remarks.ToLower().Contains(search) ||
                    (r.SourceName != null && r.SourceName.ToLower().Contains(search)) ||
                    (r.SourceUser != null && (r.SourceUser.FullName ?? r.SourceUser.Username).ToLower().Contains(search)) ||
                    (r.SourceDepartment != null && r.SourceDepartment.Name.ToLower().Contains(search)));
            }
            return await query.OrderByDescending(r => r.Id)
                .Select(r => new StockReturnListDto
                {
                    Id = r.Id,
                    ReturnNo = r.ReturnNo,
                    StoreId = r.StoreId,
                    StoreName = r.Store.Name,
                    Source = r.Source,
                    SourceText = r.SourceStore != null ? r.SourceStore.Name
                        : r.SourceUser != null ? r.SourceUser.FullName ?? r.SourceUser.Username
                        : r.SourceDepartment != null ? r.SourceDepartment.Name
                        : r.SourceName ?? "",
                    LineCount = r.Items.Count,
                    Value = r.Items.Sum(i => i.Quantity * i.Lot.UnitCost),
                    Remarks = r.Remarks,
                    CreatedAt = r.CreatedAt,
                    CreatedByName = _context.Users.Where(u => u.Id == r.CreatedBy).Select(u => u.FullName ?? u.Username).FirstOrDefault()
                })
                .ToPageAsync(request, cancellationToken);
        }
    }

    // ============= ONE RETURN =============
    public record GetStockReturnQuery(long Id) : IRequest<StockReturnDto>;

    public class GetStockReturnQueryHandler : IRequestHandler<GetStockReturnQuery, StockReturnDto>
    {
        private readonly IApplicationDbContext _context;
        private readonly TransferAccess _access;
        private readonly IPermissionService _permissions;

        public GetStockReturnQueryHandler(IApplicationDbContext context, TransferAccess access, IPermissionService permissions)
        {
            _context = context;
            _access = access;
            _permissions = permissions;
        }

        public async Task<StockReturnDto> Handle(GetStockReturnQuery request, CancellationToken cancellationToken)
        {
            var query = await ReturnVisibility.VisibleAsync(_context, _access, _permissions);
            return await query.Where(r => r.Id == request.Id)
                .Select(r => new StockReturnDto
                {
                    Id = r.Id,
                    ReturnNo = r.ReturnNo,
                    StoreId = r.StoreId,
                    StoreName = r.Store.Name,
                    Source = r.Source,
                    SourceStoreId = r.SourceStoreId,
                    SourceUserId = r.SourceUserId,
                    SourceDepartmentId = r.SourceDepartmentId,
                    SourceText = r.SourceStore != null ? r.SourceStore.Name
                        : r.SourceUser != null ? r.SourceUser.FullName ?? r.SourceUser.Username
                        : r.SourceDepartment != null ? r.SourceDepartment.Name
                        : r.SourceName ?? "",
                    LineCount = r.Items.Count,
                    Value = r.Items.Sum(i => i.Quantity * i.Lot.UnitCost),
                    Remarks = r.Remarks,
                    CreatedAt = r.CreatedAt,
                    CreatedByName = _context.Users.Where(u => u.Id == r.CreatedBy).Select(u => u.FullName ?? u.Username).FirstOrDefault(),
                    Items = r.Items.OrderBy(i => i.Id).Select(i => new StockReturnItemDto
                    {
                        Id = i.Id,
                        ItemId = i.ItemId,
                        Sku = i.Item.Sku,
                        ItemName = i.Item.Name,
                        CategoryName = i.Item.Category.Name,
                        LotId = i.LotId,
                        LotNo = i.Lot.LotNo,
                        UnitName = i.Item.BaseUnit.Name,
                        UnitCost = i.Lot.UnitCost,
                        Quantity = i.Quantity,
                        Condition = i.Condition,
                        SerialNumbers = i.SerialNumbers,
                        Remarks = i.Remarks
                    }).ToList()
                })
                .FirstOrDefaultAsync(cancellationToken) ?? throw new NotFoundException("Return", request.Id);
        }
    }

    // ============= WHAT CAN COME BACK =============
    /// <summary>
    /// With a sub-store: its good stock, which is what can go back to the Main Store. Without: every batch of every
    /// active item, for goods coming back from people; the serials listed are the pieces that have left the stores.
    /// </summary>
    public class GetReturnLotsQuery : IRequest<List<AvailableLotDto>>
    {
        public long? SourceStoreId { get; set; }
    }

    public class GetReturnLotsQueryHandler : IRequestHandler<GetReturnLotsQuery, List<AvailableLotDto>>
    {
        private readonly IApplicationDbContext _context;
        private readonly TransferAccess _access;

        public GetReturnLotsQueryHandler(IApplicationDbContext context, TransferAccess access)
        {
            _context = context;
            _access = access;
        }

        public async Task<List<AvailableLotDto>> Handle(GetReturnLotsQuery request, CancellationToken cancellationToken)
        {
            await _access.EnsureAsync(PermissionModules.StockReturn, PermissionActions.Create);
            if (request.SourceStoreId is long storeId)
            {
                if (!await _context.Stores.AnyAsync(s => s.Id == storeId && s.Type == StoreType.Sub, cancellationToken))
                    throw new BadRequestException("Choose a sub-store.");
                return await _context.StockBalances.AsNoTracking()
                    .Where(b => b.StoreId == storeId && b.Condition == StockCondition.Good && b.Quantity > 0)
                    .OrderBy(b => b.Lot.Item.Name).ThenBy(b => b.Lot.ReceivedDate).ThenBy(b => b.LotId)
                    .Select(b => new AvailableLotDto
                    {
                        LotId = b.LotId,
                        LotNo = b.Lot.LotNo,
                        ItemId = b.Lot.ItemId,
                        Sku = b.Lot.Item.Sku,
                        ItemName = b.Lot.Item.Name,
                        CategoryName = b.Lot.Item.Category.Name,
                        UnitName = b.Lot.Item.BaseUnit.Name,
                        AllowsDecimal = b.Lot.Item.BaseUnit.AllowsDecimal,
                        IsSerialTracked = b.Lot.Item.TrackingMode == TrackingMode.Serial,
                        UnitCost = b.Lot.UnitCost,
                        ReceivedDate = b.Lot.ReceivedDate,
                        PurchaseReferenceNo = b.Lot.PurchaseItem != null ? b.Lot.PurchaseItem.Purchase.ReferenceNo : null,
                        BatchNo = b.Lot.BatchNo,
                        ExpiryDate = b.Lot.ExpiryDate,
                        Available = b.Quantity,
                        Serials = _context.ItemSerials
                            .Where(s => s.LotId == b.LotId && s.StoreId == storeId && s.Condition == StockCondition.Good)
                            .OrderBy(s => s.SerialNo).Select(s => s.SerialNo).ToList()
                    })
                    .ToListAsync(cancellationToken);
            }

            return await _context.StockLots.AsNoTracking()
                .Where(l => l.Item.IsActive)
                .OrderBy(l => l.Item.Name).ThenByDescending(l => l.ReceivedDate).ThenByDescending(l => l.Id)
                .Select(l => new AvailableLotDto
                {
                    LotId = l.Id,
                    LotNo = l.LotNo,
                    ItemId = l.ItemId,
                    Sku = l.Item.Sku,
                    ItemName = l.Item.Name,
                    CategoryName = l.Item.Category.Name,
                    UnitName = l.Item.BaseUnit.Name,
                    AllowsDecimal = l.Item.BaseUnit.AllowsDecimal,
                    IsSerialTracked = l.Item.TrackingMode == TrackingMode.Serial,
                    UnitCost = l.UnitCost,
                    ReceivedDate = l.ReceivedDate,
                    PurchaseReferenceNo = l.PurchaseItem != null ? l.PurchaseItem.Purchase.ReferenceNo : null,
                    BatchNo = l.BatchNo,
                    ExpiryDate = l.ExpiryDate,
                    Serials = _context.ItemSerials.Where(s => s.LotId == l.Id && s.StoreId == null)
                        .OrderBy(s => s.SerialNo).Select(s => s.SerialNo).ToList()
                })
                .ToListAsync(cancellationToken);
        }
    }
}
