using System.Linq.Expressions;
using FluentValidation;
using IMS.Application.Common;
using IMS.Application.Common.Exceptions;
using IMS.Application.Common.Interfaces;
using IMS.Application.Common.Models;
using IMS.Application.Features.Purchasing.Purchases;
using IMS.Domain.Constants;
using IMS.Domain.Entities.Identity;
using IMS.Domain.Entities.Transfers;
using IMS.Domain.Enums;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IMS.Application.Features.Transfers
{
    public abstract class PagedQuery
    {
        public int PageNumber { get; set; } = 1;
        public int PageSize { get; set; } = 20;
    }

    public abstract class PagedQueryValidator<T> : AbstractValidator<T> where T : PagedQuery
    {
        protected PagedQueryValidator()
        {
            RuleFor(x => x.PageNumber).InclusiveBetween(1, 1_000_000);
            RuleFor(x => x.PageSize).InclusiveBetween(1, 200);
        }
    }

    internal static class Paging
    {
        public static async Task<PaginatedList<T>> ToPageAsync<T>(this IQueryable<T> query, PagedQuery page, CancellationToken cancellationToken)
        {
            var total = await query.CountAsync(cancellationToken);
            var items = await query.Skip((page.PageNumber - 1) * page.PageSize).Take(page.PageSize).ToListAsync(cancellationToken);
            return new PaginatedList<T>(items, total, page.PageNumber, page.PageSize);
        }
    }

    // ============= VOUCHER LIST =============
    public class GetTransfersQuery : PagedQuery, IRequest<PaginatedList<TransferListDto>>
    {
        public DocumentType Type { get; set; }
        public TransferStatus? Status { get; set; }
        public long? FromStoreId { get; set; }
        public long? ToStoreId { get; set; }
        public string? Search { get; set; }

        /// <summary>true: only vouchers from a project store; false: none of them. Empty: all.</summary>
        public bool? Project { get; set; }

        /// <summary>Created on or after this day (local time).</summary>
        public DateOnly? From { get; set; }

        /// <summary>Created on or before this day (local time).</summary>
        public DateOnly? To { get; set; }
    }

    public class GetTransfersQueryValidator : PagedQueryValidator<GetTransfersQuery>
    {
        public GetTransfersQueryValidator()
        {
            RuleFor(x => x.To).GreaterThanOrEqualTo(x => x.From).When(x => x.From != null && x.To != null)
                .WithMessage("The end date is before the start date.");
        }
    }

    public class GetTransfersQueryHandler : IRequestHandler<GetTransfersQuery, PaginatedList<TransferListDto>>
    {
        private readonly TransferAccess _access;

        public GetTransfersQueryHandler(TransferAccess access)
        {
            _access = access;
        }

        public async Task<PaginatedList<TransferListDto>> Handle(GetTransfersQuery request, CancellationToken cancellationToken)
        {
            var query = (await _access.VisibleAsync(request.Type)).AsNoTracking();
            if (request.Status != null) query = query.Where(t => t.Status == request.Status);
            if (request.FromStoreId != null) query = query.Where(t => t.FromStoreId == request.FromStoreId);
            if (request.ToStoreId != null) query = query.Where(t => t.ToStoreId == request.ToStoreId);
            if (request.Project != null) query = query.Where(t => (t.FromStore.Type == StoreType.Project) == request.Project);
            if (request.From != null)
            {
                var from = LocalTime.StartOfDayUtc(request.From.Value);
                query = query.Where(t => t.CreatedAt >= from);
            }
            if (request.To != null)
            {
                var to = LocalTime.StartOfDayUtc(request.To.Value.AddDays(1));
                query = query.Where(t => t.CreatedAt < to);
            }
            if (!string.IsNullOrWhiteSpace(request.Search))
            {
                var search = request.Search.Trim().ToLower();
                query = query.Where(t => t.VoucherNo.ToLower().Contains(search));
            }
            return await query.OrderByDescending(t => t.Id).Select(TransferProjection.ToListDto).ToPageAsync(request, cancellationToken);
        }
    }

    // ============= WAITING FOR MY APPROVAL =============
    public class GetMyPendingTransfersQuery : IRequest<List<TransferListDto>>
    {
        public DocumentType Type { get; set; }
    }

    public class GetMyPendingTransfersQueryHandler : IRequestHandler<GetMyPendingTransfersQuery, List<TransferListDto>>
    {
        private readonly IApplicationDbContext _context;
        private readonly TransferAccess _access;

        public GetMyPendingTransfersQueryHandler(IApplicationDbContext context, TransferAccess access)
        {
            _context = context;
            _access = access;
        }

        public async Task<List<TransferListDto>> Handle(GetMyPendingTransfersQuery request, CancellationToken cancellationToken)
        {
            var userId = _access.UserId;
            var myRoles = _context.UserRoles.Where(r => r.UserId == userId && r.User.IsActive);
            var steps = _context.DocumentApprovalSteps.Where(s => s.DocumentType == request.Type);
            // Stock issues: the lines waiting for this person. Older vouchers may still wait at a role-wise step.
            var visible = (await _access.VisibleAsync(request.Type)).AsNoTracking();
            var mine = request.Type == DocumentType.StockIssue
                ? await visible.Where(t => t.ApproverId == userId && t.Items.Any(i => i.Approval == LineApproval.Pending))
                    .OrderBy(t => t.Id).Select(TransferProjection.ToListDto).ToListAsync(cancellationToken)
                : [];
            var legacy = await visible
                .Where(t => t.Status == TransferStatus.Submitted
                    && t.CreatedBy != userId && t.LastEditedBy != userId && t.SubmittedBy != userId)
                .Where(t => !steps.Any(s => s.DocumentId == t.Id && s.Round == t.Round && s.ActedBy == userId))
                .Where(t => steps.Any(s => s.DocumentId == t.Id && s.Round == t.Round && s.Action == null
                    && myRoles.Any(r => r.RoleId == s.RoleId || r.Role.Name == Role.WellKnown.SuperAdmin)
                    && !steps.Any(e => e.DocumentId == t.Id && e.Round == t.Round && e.Action == null && e.StepNumber < s.StepNumber)))
                .OrderBy(t => t.Id)
                .Select(TransferProjection.ToListDto)
                .ToListAsync(cancellationToken);
            return [.. mine, .. legacy];
        }
    }

    // ============= VOUCHER =============
    public class GetTransferQuery : IRequest<TransferDto>
    {
        public DocumentType Type { get; set; }
        public long Id { get; set; }

        /// <summary>Read as receiver instead of through the voucher permission.</summary>
        public bool AsReceiver { get; set; }
    }

    public class GetTransferQueryHandler : IRequestHandler<GetTransferQuery, TransferDto>
    {
        private readonly IApplicationDbContext _context;
        private readonly TransferAccess _access;

        public GetTransferQueryHandler(IApplicationDbContext context, TransferAccess access)
        {
            _context = context;
            _access = access;
        }

        public async Task<TransferDto> Handle(GetTransferQuery request, CancellationToken cancellationToken)
        {
            IQueryable<StockTransfer> query;
            if (request.AsReceiver)
            {
                await _access.EnsureAsync(PermissionModules.Receiving, PermissionActions.View);
                query = await _access.ReceivableAsync();
            }
            else
            {
                query = await _access.VisibleAsync(request.Type);
            }

            var transfer = await query.AsNoTracking()
                .Where(t => t.Id == request.Id)
                .Select(t => new TransferDto
                {
                    Id = t.Id,
                    Type = t.Type,
                    VoucherNo = t.VoucherNo,
                    Status = t.Status,
                    Version = t.Version,
                    FromStoreId = t.FromStoreId,
                    FromStoreName = t.FromStore.Name,
                    ToStoreId = t.ToStoreId,
                    ToStoreName = t.ToStore != null ? t.ToStore.Name : null,
                    RecipientUserId = t.RecipientUserId,
                    RecipientUserName = t.RecipientUser != null ? t.RecipientUser.FullName ?? t.RecipientUser.Username : null,
                    RecipientDepartmentId = t.RecipientDepartmentId,
                    RecipientDepartmentName = t.RecipientDepartment != null ? t.RecipientDepartment.Name : null,
                    LineCount = t.Items.Count,
                    PendingLines = t.Items.Count(i => i.Approval == LineApproval.Pending),
                    ApproverId = t.ApproverId,
                    CreatedById = t.CreatedBy,
                    DispatchedById = t.DispatchedBy,
                    ApproverName = t.Approver != null ? t.Approver.FullName ?? t.Approver.Username : null,
                    Remarks = t.Remarks,
                    CreatedAt = t.CreatedAt,
                    CreatedByName = _context.Users.Where(u => u.Id == t.CreatedBy).Select(u => u.FullName ?? u.Username).FirstOrDefault(),
                    DispatchedAt = t.DispatchedAt,
                    DispatchedByName = _context.Users.Where(u => u.Id == t.DispatchedBy).Select(u => u.FullName ?? u.Username).FirstOrDefault(),
                    NeedsApproval = t.Type == DocumentType.StockIssue && t.Items.Any(i => i.Item.Category.RequiresDistributionApproval),
                    Items = t.Items.OrderBy(i => i.Id).Select(i => new TransferItemDto
                    {
                        Id = i.Id,
                        ItemId = i.ItemId,
                        Sku = i.Item.Sku,
                        ItemName = i.Item.Name,
                        CategoryName = i.Item.Category.Name,
                        UnitName = i.Item.BaseUnit.Name,
                        LotId = i.LotId,
                        LotNo = i.Lot.LotNo,
                        UnitCost = i.Lot.UnitCost,
                        Quantity = i.Quantity,
                        GoodQuantity = i.GoodQuantity,
                        DamagedQuantity = i.DamagedQuantity,
                        ShortQuantity = i.ShortQuantity,
                        Approval = i.Approval,
                        RequiresApproval = i.Item.Category.RequiresDistributionApproval,
                        InTransit = t.DispatchedAt == null || i.Approval == LineApproval.Pending || i.Approval == LineApproval.Rejected
                            ? 0 : i.Quantity - i.GoodQuantity - i.DamagedQuantity - i.ShortQuantity,
                        SerialNumbers = i.SerialNumbers
                    }).ToList(),
                    ApprovalSteps = _context.DocumentApprovalSteps
                        .Where(s => s.DocumentType == t.Type && s.DocumentId == t.Id && s.Round == t.Round)
                        .OrderBy(s => s.StepNumber)
                        .Select(s => new PurchaseApprovalStepDto { StepNumber = s.StepNumber, RoleName = s.Role.Name, Action = s.Action })
                        .ToList(),
                    Receipts = _context.Receipts.Where(r => r.TransferId == t.Id).OrderBy(r => r.Id).Select(r => new ReceiptDto
                    {
                        Id = r.Id,
                        ReceiptNo = r.ReceiptNo,
                        VoucherNo = t.VoucherNo,
                        ReceivedAt = r.ReceivedAt,
                        ReceivedByName = _context.Users.Where(u => u.Id == r.ReceivedBy).Select(u => u.FullName ?? u.Username).FirstOrDefault(),
                        Remarks = r.Remarks,
                        Items = r.Items.OrderBy(i => i.Id).Select(i => new ReceiptItemDto
                        {
                            Id = i.Id,
                            TransferItemId = i.TransferItemId,
                            ItemName = i.TransferItem.Item.Name,
                            GoodQuantity = i.GoodQuantity,
                            DamagedQuantity = i.DamagedQuantity,
                            ShortQuantity = i.ShortQuantity,
                            GoodSerials = i.GoodSerials,
                            DamagedSerials = i.DamagedSerials,
                            ShortSerials = i.ShortSerials,
                            Remarks = i.Remarks
                        }).ToList()
                    }).ToList()
                })
                .FirstOrDefaultAsync(cancellationToken) ?? throw new NotFoundException("Voucher", request.Id);

            var itemNames = transfer.Items.ToDictionary(i => i.Id, i => i.ItemName);
            var itemKeys = itemNames.Keys.Select(id => id.ToString()).ToList();
            var edits = await _context.AuditLogs.AsNoTracking()
                .Where(a => a.Timestamp >= transfer.DispatchedAt && a.Action == "Modified" &&
                    ((a.EntityType == nameof(StockTransfer) && a.EntityKey == transfer.Id.ToString()) ||
                     (a.EntityType == nameof(StockTransferItem) && itemKeys.Contains(a.EntityKey))))
                .OrderBy(a => a.Timestamp)
                .Select(a => new { a.EntityType, a.EntityKey, a.Timestamp, a.ActorName, a.ChangesJson })
                .ToListAsync(cancellationToken);
            foreach (var edit in edits.Where(e => e.EntityType == nameof(StockTransferItem)))
            {
                using var json = System.Text.Json.JsonDocument.Parse(edit.ChangesJson);
                if (!json.RootElement.TryGetProperty(nameof(StockTransferItem.Quantity), out var quantity) ||
                    !quantity.TryGetProperty("old", out var oldValue) || !quantity.TryGetProperty("new", out var newValue) ||
                    oldValue.ValueKind != System.Text.Json.JsonValueKind.Number || newValue.ValueKind != System.Text.Json.JsonValueKind.Number)
                    continue;
                if (long.TryParse(edit.EntityKey, out var itemId) && itemNames.TryGetValue(itemId, out var itemName))
                    transfer.EditHistory.Add(new TransferEditHistoryDto
                    {
                        ItemName = itemName,
                        OldQuantity = oldValue.GetDecimal(),
                        NewQuantity = newValue.GetDecimal(),
                        EditedByName = edit.ActorName,
                        EditedAt = edit.Timestamp
                    });
            }
            transfer.EditCount = edits.Select(e => e.Timestamp).Distinct().Count();
            var limitValue = await _context.ApplicationSettings.AsNoTracking()
                .Where(s => s.Key == "TransferEditLimit").Select(s => s.Value).FirstOrDefaultAsync(cancellationToken);
            transfer.EditLimit = int.TryParse(limitValue, out var configuredLimit) ? configuredLimit : 3;
            transfer.RemainingEdits = Math.Max(0, transfer.EditLimit - transfer.EditCount);
            return transfer;
        }
    }

    // ============= APPROVAL HISTORY =============
    public class GetTransferHistoryQuery : IRequest<List<ApprovalHistoryDto>>
    {
        public DocumentType Type { get; set; }
        public long Id { get; set; }
    }

    public class GetTransferHistoryQueryHandler : IRequestHandler<GetTransferHistoryQuery, List<ApprovalHistoryDto>>
    {
        private readonly IApplicationDbContext _context;
        private readonly TransferAccess _access;

        public GetTransferHistoryQueryHandler(IApplicationDbContext context, TransferAccess access)
        {
            _context = context;
            _access = access;
        }

        public async Task<List<ApprovalHistoryDto>> Handle(GetTransferHistoryQuery request, CancellationToken cancellationToken)
        {
            if (!await (await _access.VisibleAsync(request.Type)).AnyAsync(t => t.Id == request.Id, cancellationToken))
                throw new NotFoundException("Voucher", request.Id);
            return await _context.ApprovalHistories.AsNoTracking()
                .Where(h => h.DocumentType == request.Type && h.DocumentId == request.Id)
                .OrderBy(h => h.ActedAt).ThenBy(h => h.Id)
                .Select(h => new ApprovalHistoryDto
                {
                    Round = h.Round,
                    StepNumber = h.StepNumber,
                    RoleName = h.RoleName,
                    Action = h.Action,
                    UserName = h.UserName,
                    Remarks = h.Remarks,
                    ActedAt = h.ActedAt
                })
                .ToListAsync(cancellationToken);
        }
    }

    // ============= RECEIVER: PENDING AND COMPLETED =============
    public class GetIncomingTransfersQuery : PagedQuery, IRequest<PaginatedList<TransferListDto>>
    {
        /// <summary>True: still something to receive. False: fully received.</summary>
        public bool Pending { get; set; } = true;
    }

    public class GetIncomingTransfersQueryValidator : PagedQueryValidator<GetIncomingTransfersQuery>
    {
    }

    public class GetIncomingTransfersQueryHandler : IRequestHandler<GetIncomingTransfersQuery, PaginatedList<TransferListDto>>
    {
        private readonly TransferAccess _access;

        public GetIncomingTransfersQueryHandler(TransferAccess access)
        {
            _access = access;
        }

        public async Task<PaginatedList<TransferListDto>> Handle(GetIncomingTransfersQuery request, CancellationToken cancellationToken)
        {
            await _access.EnsureAsync(PermissionModules.Receiving, PermissionActions.View);
            return await (await _access.ReceivableAsync()).AsNoTracking()
                // A voucher whose remaining lines all wait for approval has nothing to receive yet.
                .Where(t => request.Pending
                    ? t.Status != TransferStatus.Received && t.Items.Any(i => (i.Approval == LineApproval.NotRequired || i.Approval == LineApproval.Approved)
                        && i.Quantity > i.GoodQuantity + i.DamagedQuantity + i.ShortQuantity)
                    : t.Status == TransferStatus.Received || t.Status == TransferStatus.PartiallyReceived)
                .OrderByDescending(t => t.DispatchedAt).ThenByDescending(t => t.Id)
                .Select(TransferProjection.ToListDto)
                .ToPageAsync(request, cancellationToken);
        }
    }

    // ============= SHORTAGES =============
    public class GetShortagesQuery : PagedQuery, IRequest<PaginatedList<ShortageDto>>
    {
        public bool OpenOnly { get; set; } = true;
    }

    public class GetShortagesQueryValidator : PagedQueryValidator<GetShortagesQuery>
    {
    }

    public class GetShortagesQueryHandler : IRequestHandler<GetShortagesQuery, PaginatedList<ShortageDto>>
    {
        private readonly IApplicationDbContext _context;
        private readonly TransferAccess _access;

        public GetShortagesQueryHandler(IApplicationDbContext context, TransferAccess access)
        {
            _context = context;
            _access = access;
        }

        public async Task<PaginatedList<ShortageDto>> Handle(GetShortagesQuery request, CancellationToken cancellationToken)
        {
            await _access.EnsureAsync(PermissionModules.Shortage, PermissionActions.View);
            var viewAll = await _access.HasAsync(PermissionModules.SubStore, PermissionActions.ViewAll);
            var seesProjects = await _access.HasAsync(PermissionModules.Project, PermissionActions.View);
            var userId = _access.UserId;

            return await _context.ReceiptItems.AsNoTracking()
                .Where(r => r.ShortQuantity > 0 && (!request.OpenOnly || r.ResolvedShortQuantity < r.ShortQuantity))
                .Where(r => (r.Receipt.Transfer.FromStore.Type == StoreType.Project ? seesProjects : viewAll) || r.Receipt.Transfer.FromStore.Type == StoreType.Main ||
                    _context.UserStores.Any(u => u.UserId == userId && u.StoreId == r.Receipt.Transfer.FromStoreId))
                .OrderByDescending(r => r.Id)
                .Select(r => new ShortageDto
                {
                    ReceiptItemId = r.Id,
                    VoucherNo = r.Receipt.Transfer.VoucherNo,
                    ReceiptNo = r.Receipt.ReceiptNo,
                    FromStoreName = r.Receipt.Transfer.FromStore.Name,
                    ToStoreName = r.Receipt.Transfer.ToStore != null ? r.Receipt.Transfer.ToStore.Name : null,
                    ItemName = r.TransferItem.Item.Name,
                    LotNo = r.TransferItem.Lot.LotNo,
                    DispatchedQuantity = r.TransferItem.Quantity,
                    ShortQuantity = r.ShortQuantity,
                    OpenQuantity = r.ShortQuantity - r.ResolvedShortQuantity,
                    ShortSerials = r.ShortSerials,
                    Remarks = r.Remarks,
                    ReportedAt = r.Receipt.ReceivedAt,
                    ReportedByName = _context.Users.Where(u => u.Id == r.Receipt.ReceivedBy).Select(u => u.FullName ?? u.Username).FirstOrDefault(),
                    Resolutions = r.Resolutions.OrderBy(x => x.Id).Select(x => new ShortageResolutionDto
                    {
                        Action = x.Action,
                        Quantity = x.Quantity,
                        SerialNumbers = x.SerialNumbers,
                        Remarks = x.Remarks,
                        ResolvedAt = x.ResolvedAt,
                        ResolvedByName = _context.Users.Where(u => u.Id == x.ResolvedBy).Select(u => u.FullName ?? u.Username).FirstOrDefault()
                    }).ToList()
                })
                .ToPageAsync(request, cancellationToken);
        }
    }

    // ============= DAMAGED STOCK =============
    public class GetDamagedStockQuery : PagedQuery, IRequest<PaginatedList<DamagedStockDto>>
    {
        public long? StoreId { get; set; }
    }

    public class GetDamagedStockQueryValidator : PagedQueryValidator<GetDamagedStockQuery>
    {
    }

    public class GetDamagedStockQueryHandler : IRequestHandler<GetDamagedStockQuery, PaginatedList<DamagedStockDto>>
    {
        private readonly IApplicationDbContext _context;
        private readonly TransferAccess _access;

        public GetDamagedStockQueryHandler(IApplicationDbContext context, TransferAccess access)
        {
            _context = context;
            _access = access;
        }

        public async Task<PaginatedList<DamagedStockDto>> Handle(GetDamagedStockQuery request, CancellationToken cancellationToken)
        {
            await _access.EnsureAsync(PermissionModules.DamagedStock, PermissionActions.View);
            var viewAll = await _access.HasAsync(PermissionModules.SubStore, PermissionActions.ViewAll);
            var seesProjects = await _access.HasAsync(PermissionModules.Project, PermissionActions.View);
            var userId = _access.UserId;

            return await _context.StockBalances.AsNoTracking()
                .Where(b => b.Condition == StockCondition.Damaged && b.Quantity > 0)
                .Where(b => request.StoreId == null || b.StoreId == request.StoreId)
                .Where(b => (b.Store.Type == StoreType.Project ? seesProjects : viewAll) || b.Store.Type == StoreType.Main ||
                    _context.UserStores.Any(u => u.UserId == userId && u.StoreId == b.StoreId))
                .OrderBy(b => b.Store.Name).ThenBy(b => b.Lot.Item.Name).ThenBy(b => b.LotId)
                .Select(b => new DamagedStockDto
                {
                    StoreId = b.StoreId,
                    StoreName = b.Store.Name,
                    ItemId = b.Lot.ItemId,
                    Sku = b.Lot.Item.Sku,
                    ItemName = b.Lot.Item.Name,
                    UnitName = b.Lot.Item.BaseUnit.Name,
                    LotId = b.LotId,
                    LotNo = b.Lot.LotNo,
                    Quantity = b.Quantity,
                    Value = b.Quantity * b.Lot.UnitCost,
                    Serials = _context.ItemSerials
                        .Where(s => s.LotId == b.LotId && s.StoreId == b.StoreId && s.Condition == StockCondition.Damaged)
                        .OrderBy(s => s.SerialNo).Select(s => s.SerialNo).ToList()
                })
                .ToPageAsync(request, cancellationToken);
        }
    }

    internal static class TransferProjection
    {
        public static readonly Expression<Func<StockTransfer, TransferListDto>> ToListDto = t => new TransferListDto
        {
            Id = t.Id,
            Type = t.Type,
            VoucherNo = t.VoucherNo,
            Status = t.Status,
            Version = t.Version,
            FromStoreName = t.FromStore.Name,
            ToStoreName = t.ToStore != null ? t.ToStore.Name : null,
            RecipientUserName = t.RecipientUser != null ? t.RecipientUser.FullName ?? t.RecipientUser.Username : null,
            RecipientDepartmentName = t.RecipientDepartment != null ? t.RecipientDepartment.Name : null,
            LineCount = t.Items.Count,
            PendingLines = t.Items.Count(i => i.Approval == LineApproval.Pending),
            ApproverName = t.Approver != null ? t.Approver.FullName ?? t.Approver.Username : null,
            CreatedAt = t.CreatedAt,
            DispatchedAt = t.DispatchedAt,
            Remarks = t.Remarks
        };
    }
}
