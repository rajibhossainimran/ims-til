using System.Linq.Expressions;
using FluentValidation;
using IMS.Application.Common.Exceptions;
using IMS.Application.Common.Interfaces;
using IMS.Application.Common.Models;
using IMS.Domain.Entities.Catalog;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IMS.Application.Features.Catalog.Items.Queries
{
    // ============= LIST =============
    public class GetItemsQuery : IRequest<PaginatedList<ItemDto>>
    {
        public string? Search { get; set; }
        public long? CategoryId { get; set; }
        public bool? IsActive { get; set; }
        public int PageNumber { get; set; } = 1;
        public int PageSize { get; set; } = 20;
    }

    public class GetItemsQueryValidator : AbstractValidator<GetItemsQuery>
    {
        public GetItemsQueryValidator()
        {
            RuleFor(x => x.PageNumber).InclusiveBetween(1, 1_000_000);
            RuleFor(x => x.PageSize).InclusiveBetween(1, 200);
        }
    }

    public class GetItemsQueryHandler : IRequestHandler<GetItemsQuery, PaginatedList<ItemDto>>
    {
        private readonly IApplicationDbContext _context;

        public GetItemsQueryHandler(IApplicationDbContext context)
        {
            _context = context;
        }

        public async Task<PaginatedList<ItemDto>> Handle(GetItemsQuery request, CancellationToken cancellationToken)
        {
            var query = _context.Items.AsNoTracking();
            if (request.CategoryId != null)
                query = query.Where(i => i.CategoryId == request.CategoryId);
            if (request.IsActive != null)
                query = query.Where(i => i.IsActive == request.IsActive);
            if (!string.IsNullOrWhiteSpace(request.Search))
            {
                var search = request.Search.Trim().ToLower();
                query = query.Where(i => i.Name.ToLower().Contains(search) || i.Sku.ToLower().Contains(search));
            }

            var total = await query.CountAsync(cancellationToken);
            var items = await query
                .OrderBy(i => i.Name).ThenBy(i => i.Id)
                .Skip((request.PageNumber - 1) * request.PageSize)
                .Take(request.PageSize)
                .Select(ItemProjection.ToDto)
                .ToListAsync(cancellationToken);
            return new PaginatedList<ItemDto>(items, total, request.PageNumber, request.PageSize);
        }
    }

    // ============= BY ID =============
    public class GetItemByIdQuery : IRequest<ItemDto>
    {
        public long Id { get; set; }
    }

    public class GetItemByIdQueryHandler : IRequestHandler<GetItemByIdQuery, ItemDto>
    {
        private readonly IApplicationDbContext _context;

        public GetItemByIdQueryHandler(IApplicationDbContext context)
        {
            _context = context;
        }

        public async Task<ItemDto> Handle(GetItemByIdQuery request, CancellationToken cancellationToken) =>
            await _context.Items.AsNoTracking()
                .Where(i => i.Id == request.Id)
                .Select(ItemProjection.ToDto)
                .FirstOrDefaultAsync(cancellationToken) ?? throw new NotFoundException(nameof(Item), request.Id);
    }

    internal static class ItemProjection
    {
        public static readonly Expression<Func<Item, ItemDto>> ToDto = i => new ItemDto
        {
            Id = i.Id,
            Sku = i.Sku,
            Name = i.Name,
            Description = i.Description,
            CategoryId = i.CategoryId,
            CategoryName = i.Category.Name,
            RequiresDistributionApproval = i.Category.RequiresDistributionApproval,
            BaseUnitId = i.BaseUnitId,
            BaseUnitName = i.BaseUnit.Name,
            MinimumStock = i.MinimumStock,
            TrackingMode = i.TrackingMode,
            HasExpiry = i.HasExpiry,
            IsActive = i.IsActive,
            AlternateUnits = i.AlternateUnits
                .Select(u => new ItemUnitDto { UnitId = u.UnitId, UnitName = u.Unit.Name, Factor = u.Factor }).ToList()
        };
    }
}
