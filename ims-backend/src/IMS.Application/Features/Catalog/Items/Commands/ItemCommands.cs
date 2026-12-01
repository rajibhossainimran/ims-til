using FluentValidation;
using IMS.Application.Common.Exceptions;
using IMS.Application.Common.Interfaces;
using IMS.Application.Contracts.Identity;
using IMS.Domain.Constants;
using IMS.Domain.Entities.Catalog;
using IMS.Domain.Enums;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Unit = IMS.Domain.Entities.Catalog.Unit;

namespace IMS.Application.Features.Catalog.Items.Commands
{
    // ============= SAVE (create when Id is 0; SKU is fixed afterwards) =============
    public class SaveItemCommand : IRequest<long>
    {
        public long Id { get; set; }

        /// <summary>Generated when left empty.</summary>
        public string? Sku { get; set; }
        public string Name { get; set; } = string.Empty;
        public string? Description { get; set; }
        public long CategoryId { get; set; }
        public long BaseUnitId { get; set; }
        public decimal MinimumStock { get; set; }
        public TrackingMode TrackingMode { get; set; }
        public bool HasExpiry { get; set; }
        public bool IsActive { get; set; } = true;
        public List<ItemUnitInput> AlternateUnits { get; set; } = new();
    }

    public class SaveItemCommandValidator : AbstractValidator<SaveItemCommand>
    {
        public SaveItemCommandValidator()
        {
            RuleFor(x => x.Sku).MaximumLength(50);
            RuleFor(x => x.Name).NotEmpty().MaximumLength(200);
            RuleFor(x => x.Description).MaximumLength(1000);
            RuleFor(x => x.MinimumStock).GreaterThanOrEqualTo(0).PrecisionScale(18, 3, true);
            RuleFor(x => x.TrackingMode).IsInEnum();
            RuleFor(x => x.HasExpiry).Equal(false).When(x => x.TrackingMode != TrackingMode.Batch)
                .WithMessage("Expiry needs batch tracking.");
            RuleFor(x => x.AlternateUnits).NotNull()
                .Must(units => units == null || units.Select(u => u.UnitId).Distinct().Count() == units.Count)
                .WithMessage("Each alternate unit can be listed only once.");
            RuleForEach(x => x.AlternateUnits).ChildRules(unit =>
                unit.RuleFor(u => u.Factor).GreaterThan(0).PrecisionScale(18, 3, true));
            RuleFor(x => x).Must(x => x.AlternateUnits == null || x.AlternateUnits.All(u => u.UnitId != x.BaseUnitId))
                .WithMessage("The base unit cannot also be an alternate unit.");
        }
    }

    public class SaveItemCommandHandler : IRequestHandler<SaveItemCommand, long>
    {
        private readonly IApplicationDbContext _context;
        private readonly ICurrentUserService _currentUser;
        private readonly IPermissionService _permissions;

        public SaveItemCommandHandler(
            IApplicationDbContext context, ICurrentUserService currentUser, IPermissionService permissions)
        {
            _context = context;
            _currentUser = currentUser;
            _permissions = permissions;
        }

        public async Task<long> Handle(SaveItemCommand request, CancellationToken cancellationToken)
        {
            var item = request.Id == 0
                ? new Item()
                : await _context.Items.Include(i => i.AlternateUnits)
                    .FirstOrDefaultAsync(i => i.Id == request.Id, cancellationToken)
                  ?? throw new NotFoundException(nameof(Item), request.Id);

            // Inactive masters stay valid for items that already use them.
            if (item.CategoryId != request.CategoryId &&
                !await _context.Categories.AnyAsync(c => c.Id == request.CategoryId && c.IsActive, cancellationToken))
                throw new BadRequestException("Category does not exist or is inactive.");

            // Moving an item to another category can remove its distribution approval.
            if (item.Id != 0 && item.CategoryId != request.CategoryId &&
                !await _permissions.HasPermissionAsync(_currentUser.UserId ?? 0, PermissionModules.Item, PermissionActions.ChangeCategory))
                throw new ForbiddenAccessException("You do not have permission to change the category of an item.");

            // Existing documents hold quantities in the base unit and follow the tracking mode.
            if (item.Id != 0 &&
                (item.BaseUnitId != request.BaseUnitId || item.TrackingMode != request.TrackingMode || item.HasExpiry != request.HasExpiry) &&
                (await _context.PurchaseItems.AnyAsync(p => p.ItemId == item.Id, cancellationToken) ||
                 await _context.StockLots.AnyAsync(l => l.ItemId == item.Id, cancellationToken)))
                throw new BadRequestException("Base unit and tracking cannot change once the item has purchases or stock.");

            var baseUnit = await ValidateUnitsAsync(request, item, cancellationToken);

            var wholeOnly = request.TrackingMode == TrackingMode.Serial || !baseUnit.AllowsDecimal;
            if (request.TrackingMode == TrackingMode.Serial && baseUnit.AllowsDecimal)
                throw new BadRequestException("Serial tracking needs a base unit without decimals.");
            if (wholeOnly && (request.MinimumStock % 1 != 0 || request.AlternateUnits.Any(u => u.Factor % 1 != 0)))
                throw new BadRequestException($"Quantities in {baseUnit.Name} must be whole numbers.");

            if (request.Id == 0)
            {
                _context.Items.Add(item); // assigns the id used for a generated SKU
                var sku = string.IsNullOrWhiteSpace(request.Sku) ? $"ITM-{item.Id:D6}" : request.Sku.Trim().ToUpperInvariant();
                if (await _context.Items.AnyAsync(i => i.Sku == sku, cancellationToken))
                    throw new BadRequestException("SKU is already in use.");
                item.Sku = sku;
            }

            item.Name = request.Name.Trim();
            item.Description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim();
            item.CategoryId = request.CategoryId;
            item.BaseUnitId = request.BaseUnitId;
            item.MinimumStock = request.MinimumStock;
            item.TrackingMode = request.TrackingMode;
            item.HasExpiry = request.HasExpiry;
            item.IsActive = request.IsActive;

            foreach (var removed in item.AlternateUnits.Where(u => request.AlternateUnits.All(r => r.UnitId != u.UnitId)).ToList())
                item.AlternateUnits.Remove(removed);
            foreach (var input in request.AlternateUnits)
            {
                var existing = item.AlternateUnits.FirstOrDefault(u => u.UnitId == input.UnitId);
                if (existing == null)
                    item.AlternateUnits.Add(new ItemUnit { UnitId = input.UnitId, Factor = input.Factor });
                else
                    existing.Factor = input.Factor;
            }

            await _context.SaveChangesAsync(cancellationToken);
            return item.Id;
        }

        private async Task<Unit> ValidateUnitsAsync(SaveItemCommand request, Item item, CancellationToken cancellationToken)
        {
            var ids = request.AlternateUnits.Select(u => u.UnitId).Append(request.BaseUnitId).ToList();
            var units = await _context.Units.Where(u => ids.Contains(u.Id)).ToListAsync(cancellationToken);
            var alreadyUsed = item.AlternateUnits.Select(u => u.UnitId).Append(item.BaseUnitId).ToHashSet();

            if (units.Count != ids.Distinct().Count() || units.Any(u => !u.IsActive && !alreadyUsed.Contains(u.Id)))
                throw new BadRequestException("One or more units do not exist or are inactive.");
            return units.Single(u => u.Id == request.BaseUnitId);
        }
    }

    // ============= DELETE =============
    public class DeleteItemCommand : IRequest<bool>
    {
        public long Id { get; set; }
    }

    public class DeleteItemCommandHandler : IRequestHandler<DeleteItemCommand, bool>
    {
        private readonly IApplicationDbContext _context;

        public DeleteItemCommandHandler(IApplicationDbContext context)
        {
            _context = context;
        }

        /// <summary>Purchases and stock will reference items with restricted foreign keys, so used items cannot be deleted.</summary>
        public async Task<bool> Handle(DeleteItemCommand request, CancellationToken cancellationToken)
        {
            var item = await _context.Items.FirstOrDefaultAsync(i => i.Id == request.Id, cancellationToken)
                ?? throw new NotFoundException(nameof(Item), request.Id);
            _context.Items.Remove(item);
            await _context.SaveChangesAsync(cancellationToken);
            return true;
        }
    }
}
