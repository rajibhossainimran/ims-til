using System.Linq.Expressions;
using FluentValidation;
using IMS.Application.Common.Exceptions;
using IMS.Application.Common.Interfaces;
using IMS.Application.Common.Models;
using IMS.Domain.Entities.Identity;
using IMS.Domain.Entities.Purchasing;
using IMS.Domain.Enums;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IMS.Application.Features.Purchasing.Purchases.Queries
{
    // ============= LIST =============
    public class GetPurchasesQuery : IRequest<PaginatedList<PurchaseListDto>>
    {
        public string? Search { get; set; }
        public PurchaseStatus? Status { get; set; }
        public long? SupplierId { get; set; }
        public long? ProjectStoreId { get; set; }

        /// <summary>true: only purchases for a project; false: only purchases for the main store. Empty: all.</summary>
        public bool? Project { get; set; }
        public DateOnly? From { get; set; }
        public DateOnly? To { get; set; }
        public int PageNumber { get; set; } = 1;
        public int PageSize { get; set; } = 20;
    }

    public class GetPurchasesQueryValidator : AbstractValidator<GetPurchasesQuery>
    {
        public GetPurchasesQueryValidator()
        {
            RuleFor(x => x.PageNumber).InclusiveBetween(1, 1_000_000);
            RuleFor(x => x.PageSize).InclusiveBetween(1, 200);
        }
    }

    public class GetPurchasesQueryHandler : IRequestHandler<GetPurchasesQuery, PaginatedList<PurchaseListDto>>
    {
        private readonly IApplicationDbContext _context;

        public GetPurchasesQueryHandler(IApplicationDbContext context)
        {
            _context = context;
        }

        public async Task<PaginatedList<PurchaseListDto>> Handle(GetPurchasesQuery request, CancellationToken cancellationToken)
        {
            var query = _context.Purchases.AsNoTracking();
            if (request.Status != null) query = query.Where(p => p.Status == request.Status);
            if (request.SupplierId != null) query = query.Where(p => p.SupplierId == request.SupplierId || p.Items.Any(i => i.SupplierId == request.SupplierId));
            if (request.ProjectStoreId != null) query = query.Where(p => p.ProjectStoreId == request.ProjectStoreId);
            if (request.Project != null) query = query.Where(p => (p.ProjectStoreId != null) == request.Project);
            if (request.From != null) query = query.Where(p => p.PurchaseDate >= request.From);
            if (request.To != null) query = query.Where(p => p.PurchaseDate <= request.To);
            if (!string.IsNullOrWhiteSpace(request.Search))
            {
                var search = request.Search.Trim().ToLower();
                query = query.Where(p => p.ReferenceNo.ToLower().Contains(search)
                    || (p.Supplier != null && p.Supplier.Name.ToLower().Contains(search))
                    || p.Items.Any(i => i.Supplier != null && i.Supplier.Name.ToLower().Contains(search))
                    || (p.SupplierInvoiceNo != null && p.SupplierInvoiceNo.ToLower().Contains(search)));
            }

            var total = await query.CountAsync(cancellationToken);
            var items = await query
                .OrderByDescending(p => p.PurchaseDate).ThenByDescending(p => p.Id)
                .Skip((request.PageNumber - 1) * request.PageSize)
                .Take(request.PageSize)
                .Select(PurchaseProjection.ToListDto)
                .ToListAsync(cancellationToken);
            return new PaginatedList<PurchaseListDto>(items, total, request.PageNumber, request.PageSize);
        }
    }

    // ============= WAITING FOR ME =============
    /// <summary>Submitted purchases whose current step belongs to one of the user's roles.</summary>
    public class GetMyPendingPurchasesQuery : IRequest<List<PurchaseListDto>>
    {
    }

    public class GetMyPendingPurchasesQueryHandler : IRequestHandler<GetMyPendingPurchasesQuery, List<PurchaseListDto>>
    {
        private readonly IApplicationDbContext _context;
        private readonly ICurrentUserService _currentUser;

        public GetMyPendingPurchasesQueryHandler(IApplicationDbContext context, ICurrentUserService currentUser)
        {
            _context = context;
            _currentUser = currentUser;
        }

        public Task<List<PurchaseListDto>> Handle(GetMyPendingPurchasesQuery request, CancellationToken cancellationToken)
        {
            var userId = _currentUser.UserId ?? throw new UnauthorizedAccessException();
            var myRoles = _context.UserRoles.Where(r => r.UserId == userId && r.User.IsActive);

            return _context.Purchases.AsNoTracking()
                .Where(p => p.Status == PurchaseStatus.Submitted
                    && p.CreatedBy != userId && p.LastEditedBy != userId && p.SubmittedBy != userId)
                .Where(p => !_context.DocumentApprovalSteps.Any(s => s.DocumentType == DocumentType.Purchase
                    && s.DocumentId == p.Id && s.Round == p.Round && s.ActedBy == userId))
                .Where(p => _context.DocumentApprovalSteps.Any(s => s.DocumentType == DocumentType.Purchase
                    && s.DocumentId == p.Id && s.Round == p.Round && s.Action == null
                    && myRoles.Any(r => r.RoleId == s.RoleId || r.Role.Name == Role.WellKnown.SuperAdmin)
                    && !_context.DocumentApprovalSteps.Any(e => e.DocumentType == DocumentType.Purchase
                        && e.DocumentId == p.Id && e.Round == p.Round && e.Action == null && e.StepNumber < s.StepNumber)))
                .OrderBy(p => p.Id)
                .Select(PurchaseProjection.ToListDto)
                .ToListAsync(cancellationToken);
        }
    }

    // ============= BY ID =============
    public class GetPurchaseByIdQuery : IRequest<PurchaseDto>
    {
        public long Id { get; set; }
    }

    public class GetPurchaseByIdQueryHandler : IRequestHandler<GetPurchaseByIdQuery, PurchaseDto>
    {
        private readonly IApplicationDbContext _context;
        private readonly ICurrentUserService _currentUser;

        public GetPurchaseByIdQueryHandler(IApplicationDbContext context, ICurrentUserService currentUser)
        {
            _context = context;
            _currentUser = currentUser;
        }

        public async Task<PurchaseDto> Handle(GetPurchaseByIdQuery request, CancellationToken cancellationToken)
        {
            var dto = await _context.Purchases.AsNoTracking()
                .Where(p => p.Id == request.Id)
                .Select(p => new PurchaseDto
                {
                    Id = p.Id,
                    Version = p.Version,
                    EditCount = p.EditCount,
                    ReferenceNo = p.ReferenceNo,
                    SupplierId = p.SupplierId,
                    SupplierName = p.Supplier != null ? p.Supplier.Name
                        : p.Items.Select(i => i.SupplierId).Distinct().Count() > 1 ? "Several suppliers" : p.Items.Select(i => i.Supplier!.Name).FirstOrDefault() ?? "",
                    SupplierInvoiceNo = p.SupplierInvoiceNo,
                    ProjectStoreId = p.ProjectStoreId,
                    ProjectName = p.ProjectStore != null ? p.ProjectStore.Name : null,
                    PurchaseDate = p.PurchaseDate,
                    Status = p.Status,
                    Remarks = p.Remarks,
                    ItemCount = p.Items.Count,
                    TotalAmount = p.Items.Sum(i => i.LineTotal),
                    CreatedAt = p.CreatedAt,
                    ApprovedAt = p.ApprovedAt,
                    Items = p.Items.OrderBy(i => i.Id).Select(i => new PurchaseItemDto
                    {
                        Id = i.Id,
                        ItemId = i.ItemId,
                        Sku = i.Item.Sku,
                        ItemName = i.Item.Name,
                        CategoryName = i.Item.Category.Name,
                        UnitId = i.UnitId,
                        UnitName = i.Unit.Name,
                        SupplierId = i.SupplierId,
                        SupplierName = i.Supplier != null ? i.Supplier.Name : p.Supplier!.Name,
                        Quantity = i.Quantity,
                        BaseQuantity = i.BaseQuantity,
                        BaseUnitName = i.Item.BaseUnit.Name,
                        UnitPrice = i.UnitPrice,
                        LineTotal = i.LineTotal,
                        BatchNo = i.BatchNo,
                        ExpiryDate = i.ExpiryDate,
                        Remarks = i.Remarks,
                        SerialNumbers = i.SerialNumbers
                    }).ToList(),
                    Documents = p.Documents.OrderBy(d => d.Id).Select(d => new PurchaseDocumentDto
                    {
                        Id = d.Id,
                        FileName = d.FileName,
                        Size = d.Size,
                        UploadedAt = d.UploadedAt
                    }).ToList(),
                    ApprovalSteps = _context.DocumentApprovalSteps
                        .Where(s => s.DocumentType == DocumentType.Purchase && s.DocumentId == p.Id && s.Round == p.Round)
                        .OrderBy(s => s.StepNumber)
                        .Select(s => new PurchaseApprovalStepDto
                        {
                            StepNumber = s.StepNumber,
                            RoleName = s.Role.Name,
                            Action = s.Action
                        }).ToList()
                })
                .FirstOrDefaultAsync(cancellationToken) ?? throw new NotFoundException(nameof(Purchase), request.Id);
            var limitValue = await _context.ApplicationSettings.AsNoTracking()
                .Where(s => s.Key == "PurchaseEditLimit")
                .Select(s => s.Value)
                .FirstOrDefaultAsync(cancellationToken);
            var globalLimit = int.TryParse(limitValue, out var limit) ? limit : 3;
            dto.EditLimit = globalLimit;
            var currentUserId = _currentUser.UserId;
            if (currentUserId.HasValue && !_currentUser.IsSuperAdmin)
            {
                var roleLimits = await _context.UserRoles.AsNoTracking()
                    .Where(ur => ur.UserId == currentUserId)
                    .Select(ur => ur.Role.PurchaseEditLimit)
                    .ToListAsync(cancellationToken);
                dto.EditLimit = roleLimits.Any(x => x.HasValue)
                    ? roleLimits.Where(x => x.HasValue).Max(x => x!.Value)
                    : 3;
            }
            dto.RemainingEdits = Math.Max(0, dto.EditLimit - dto.EditCount);
            return dto;
        }
    }

    // ============= HISTORY =============
    public class GetPurchaseHistoryQuery : IRequest<List<ApprovalHistoryDto>>
    {
        public long Id { get; set; }
    }

    public class GetPurchaseHistoryQueryHandler : IRequestHandler<GetPurchaseHistoryQuery, List<ApprovalHistoryDto>>
    {
        private readonly IApplicationDbContext _context;

        public GetPurchaseHistoryQueryHandler(IApplicationDbContext context)
        {
            _context = context;
        }

        public Task<List<ApprovalHistoryDto>> Handle(GetPurchaseHistoryQuery request, CancellationToken cancellationToken) =>
            _context.ApprovalHistories.AsNoTracking()
                .Where(h => h.DocumentType == DocumentType.Purchase && h.DocumentId == request.Id)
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

    // ============= FIELD EDIT HISTORY =============
    public class GetPurchaseEditHistoryQuery : IRequest<List<PurchaseEditHistoryDto>>
    {
        public long Id { get; set; }
    }

    public class GetPurchaseEditHistoryQueryHandler : IRequestHandler<GetPurchaseEditHistoryQuery, List<PurchaseEditHistoryDto>>
    {
        private readonly IApplicationDbContext _context;

        public GetPurchaseEditHistoryQueryHandler(IApplicationDbContext context)
        {
            _context = context;
        }

        public Task<List<PurchaseEditHistoryDto>> Handle(GetPurchaseEditHistoryQuery request, CancellationToken cancellationToken) =>
            _context.PurchaseEditHistories.AsNoTracking()
                .Where(h => h.PurchaseId == request.Id)
                .OrderBy(h => h.EditedAt).ThenBy(h => h.Id)
                .Select(h => new PurchaseEditHistoryDto
                {
                    FieldName = h.FieldName,
                    PreviousValue = h.PreviousValue,
                    UpdatedValue = h.UpdatedValue,
                    EditedByName = h.EditedByName,
                    EditedAt = h.EditedAt
                })
                .ToListAsync(cancellationToken);
    }

    // ============= DOWNLOAD INVOICE =============
    public class GetPurchaseInvoiceQuery : IRequest<FileDto>
    {
        public long PurchaseId { get; set; }
        public long DocumentId { get; set; }
    }

    public class GetPurchaseInvoiceQueryHandler : IRequestHandler<GetPurchaseInvoiceQuery, FileDto>
    {
        private readonly IApplicationDbContext _context;
        private readonly IFileStorage _storage;

        public GetPurchaseInvoiceQueryHandler(IApplicationDbContext context, IFileStorage storage)
        {
            _context = context;
            _storage = storage;
        }

        public async Task<FileDto> Handle(GetPurchaseInvoiceQuery request, CancellationToken cancellationToken)
        {
            var document = await _context.PurchaseDocuments.AsNoTracking()
                .FirstOrDefaultAsync(d => d.Id == request.DocumentId && d.PurchaseId == request.PurchaseId, cancellationToken)
                ?? throw new NotFoundException(nameof(PurchaseDocument), request.DocumentId);
            var content = await _storage.ReadAsync(document.StoredName, cancellationToken)
                ?? throw new NotFoundException("The file is missing from storage.");
            return new FileDto { FileName = document.FileName, Content = content, ContentType = Commands.AttachmentFormat.ContentTypeOf(document.StoredName) };
        }
    }

    internal static class PurchaseProjection
    {
        public static readonly Expression<Func<Purchase, PurchaseListDto>> ToListDto = p => new PurchaseListDto
        {
            Id = p.Id,
            ReferenceNo = p.ReferenceNo,
            SupplierId = p.SupplierId,
            SupplierName = p.Supplier != null ? p.Supplier.Name
                : p.Items.Select(i => i.SupplierId).Distinct().Count() > 1 ? "Several suppliers" : p.Items.Select(i => i.Supplier!.Name).FirstOrDefault() ?? "",
            SupplierInvoiceNo = p.SupplierInvoiceNo,
            ProjectStoreId = p.ProjectStoreId,
            ProjectName = p.ProjectStore != null ? p.ProjectStore.Name : null,
            PurchaseDate = p.PurchaseDate,
            Status = p.Status,
            ItemCount = p.Items.Count,
            TotalAmount = p.Items.Sum(i => i.LineTotal),
            CreatedAt = p.CreatedAt
        };
    }
}
