using FluentValidation;
using IMS.Application.Common.Exceptions;
using IMS.Application.Common.Interfaces;
using IMS.Domain.Entities.Catalog;
using IMS.Domain.Entities.Purchasing;
using IMS.Domain.Enums;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IMS.Application.Features.Purchasing.Purchases.Commands
{
    /// <summary>Creates a draft when Id is 0; otherwise replaces a draft or returned purchase.</summary>
    public class SavePurchaseCommand : IRequest<long>
    {
        public long Id { get; set; }

        /// <summary>On update, the version that was read; a newer version on the server is not overwritten.</summary>
        public int Version { get; set; }
        /// <summary>Empty when every line names its own supplier.</summary>
        public long? SupplierId { get; set; }
        public string? SupplierInvoiceNo { get; set; }

        /// <summary>Buy for this project; empty buys for the Main Store.</summary>
        public long? ProjectStoreId { get; set; }
        public DateOnly PurchaseDate { get; set; }
        public string? Remarks { get; set; }
        public List<PurchaseItemInput> Items { get; set; } = new();
    }

    public class PurchaseItemInput
    {
        public long ItemId { get; set; }
        public long UnitId { get; set; }

        /// <summary>Bought from another supplier than the purchase's; empty for the purchase's supplier.</summary>
        public long? SupplierId { get; set; }
        public decimal Quantity { get; set; }
        public decimal UnitPrice { get; set; }
        public string? BatchNo { get; set; }
        public DateOnly? ExpiryDate { get; set; }
        public string? Remarks { get; set; }
        public List<string> SerialNumbers { get; set; } = new();
    }

    public class SavePurchaseCommandValidator : AbstractValidator<SavePurchaseCommand>
    {
        public SavePurchaseCommandValidator()
        {
            RuleFor(x => x.SupplierInvoiceNo).MaximumLength(100);
            RuleFor(x => x.Remarks).MaximumLength(1000);
            RuleFor(x => x.PurchaseDate)
                .Must(d => d.Year >= 2000 && d <= DateOnly.FromDateTime(DateTime.UtcNow.AddDays(1)))
                .WithMessage("Purchase date is missing or in the future.");
            RuleFor(x => x.Items).NotEmpty().Must(i => i == null || i.Count <= 500).WithMessage("At most 500 lines are allowed.");
            RuleFor(x => x.Items).Must(i => i.All(l => l.SupplierId != null)).When(x => x.SupplierId == null && x.Items != null)
                .WithMessage("Choose the supplier of the purchase, or a supplier on every line.");
            RuleForEach(x => x.Items).ChildRules(line =>
            {
                line.RuleFor(l => l.Quantity).GreaterThan(0).LessThan(1_000_000_000).PrecisionScale(18, 3, true);
                line.RuleFor(l => l.UnitPrice).GreaterThanOrEqualTo(0).LessThan(1_000_000_000).PrecisionScale(18, 8, true);
                line.RuleFor(l => l.BatchNo).MaximumLength(100);
                line.RuleFor(l => l.Remarks).MaximumLength(1000);
                line.RuleFor(l => l.SerialNumbers).NotNull();
                line.RuleForEach(l => l.SerialNumbers).NotEmpty().MaximumLength(100);
            });
        }
    }

    public class SavePurchaseCommandHandler : IRequestHandler<SavePurchaseCommand, long>
    {
        private readonly IApplicationDbContext _context;
        private readonly IDocumentNumberService _numbers;
        private readonly ICurrentUserService _currentUser;

        public SavePurchaseCommandHandler(
            IApplicationDbContext context, IDocumentNumberService numbers, ICurrentUserService currentUser)
        {
            _context = context;
            _numbers = numbers;
            _currentUser = currentUser;
        }

        public async Task<long> Handle(SavePurchaseCommand request, CancellationToken cancellationToken)
        {
            Purchase? purchase = null;
            if (request.Id != 0)
            {
                purchase = await _context.Purchases.Include(p => p.Items).ThenInclude(i => i.Item)
                    .FirstOrDefaultAsync(p => p.Id == request.Id, cancellationToken)
                    ?? throw new NotFoundException(nameof(Purchase), request.Id);
                if (!purchase.IsEditable && purchase.Status != PurchaseStatus.Dispatched)
                    throw new BadRequestException($"A purchase in status {purchase.Status} cannot be changed.");
                if (purchase.Status == PurchaseStatus.Dispatched)
                {
                    // Dispatched editing is guarded by the UPDATE permission on the controller.
                    // Super Admins are also allowed to edit while receiving.
                }
                if (purchase.Version != request.Version)
                    throw new BadRequestException("The purchase was changed by someone else. Please reload and try again.");
            }

            if (request.SupplierId != null && !await _context.Suppliers.AnyAsync(s => s.Id == request.SupplierId && s.IsActive, cancellationToken))
                throw new BadRequestException("Supplier does not exist or is inactive.");

            if (request.ProjectStoreId != null &&
                !await _context.Stores.AnyAsync(s => s.Id == request.ProjectStoreId && s.Type == StoreType.Project && s.IsActive, cancellationToken))
                throw new BadRequestException("Project does not exist or is inactive.");

            var invoiceNo = string.IsNullOrWhiteSpace(request.SupplierInvoiceNo)
                ? null : request.SupplierInvoiceNo.Trim().ToUpperInvariant();
            if (invoiceNo != null && request.SupplierId != null && await _context.Purchases.AnyAsync(p => p.Id != request.Id
                    && p.SupplierId == request.SupplierId && p.SupplierInvoiceNo == invoiceNo
                    && p.Status != PurchaseStatus.Rejected, cancellationToken))
                throw new BadRequestException("This supplier invoice number is already entered.");

            var lines = await BuildLinesAsync(request, cancellationToken);

            var isUpdate = purchase != null;
            var oldSupplierId = purchase?.SupplierId;
            var oldInvoiceNo = purchase?.SupplierInvoiceNo;
            var oldProjectStoreId = purchase?.ProjectStoreId;
            var oldPurchaseDate = purchase?.PurchaseDate;
            var oldRemarks = purchase?.Remarks;
            var oldLines = purchase?.Items.OrderBy(i => i.Id).ToList() ?? [];

            if (purchase == null)
            {
                purchase = new Purchase
                {
                    ReferenceNo = await _numbers.NextAsync("PUR", request.PurchaseDate.Year, cancellationToken)
                };
                _context.Purchases.Add(purchase);
            }

            purchase.SupplierId = request.SupplierId;
            purchase.SupplierInvoiceNo = invoiceNo;
            purchase.ProjectStoreId = request.ProjectStoreId;
            purchase.PurchaseDate = request.PurchaseDate;
            purchase.Remarks = string.IsNullOrWhiteSpace(request.Remarks) ? null : request.Remarks.Trim();
            purchase.LastEditedBy = _currentUser.UserId;
            purchase.Version++;

            if (isUpdate)
            {
                int editLimit;
                if (_currentUser.IsSuperAdmin)
                {
                    var limitSetting = await _context.ApplicationSettings.AsNoTracking()
                        .Where(s => s.Key == "PurchaseEditLimit")
                        .Select(s => s.Value)
                        .FirstOrDefaultAsync(cancellationToken);
                    editLimit = int.TryParse(limitSetting, out var configured) ? configured : 3;
                }
                else
                {
                    var roleLimits = await _context.UserRoles.AsNoTracking()
                        .Where(ur => ur.UserId == _currentUser.UserId)
                        .Select(ur => ur.Role.PurchaseEditLimit)
                        .ToListAsync(cancellationToken);
                    editLimit = roleLimits.Any(x => x.HasValue)
                        ? roleLimits.Where(x => x.HasValue).Max(x => x!.Value)
                        : 3;
                }
                if (purchase.EditCount >= editLimit)
                    throw new BadRequestException($"The configured purchase edit limit ({editLimit}) has been reached.");

                var changes = new List<(string Field, string? Previous, string? Updated)>();
                void AddChange(string field, string? previous, string? updated)
                {
                    if (!string.Equals(previous, updated, StringComparison.Ordinal))
                        changes.Add((field, previous, updated));
                }
                AddChange("Supplier", oldSupplierId?.ToString(), purchase.SupplierId?.ToString());
                AddChange("Supplier invoice number", oldInvoiceNo, purchase.SupplierInvoiceNo);
                AddChange("Project", oldProjectStoreId?.ToString(), purchase.ProjectStoreId?.ToString());
                AddChange("Purchase date", oldPurchaseDate?.ToString("yyyy-MM-dd"), purchase.PurchaseDate.ToString("yyyy-MM-dd"));
                AddChange("Remarks", oldRemarks, purchase.Remarks);

                var oldOrdered = oldLines;
                var newOrdered = lines;
                for (var i = 0; i < Math.Max(oldOrdered.Count, newOrdered.Count); i++)
                {
                    var oldLine = i < oldOrdered.Count ? oldOrdered[i] : null;
                    var newLine = i < newOrdered.Count ? newOrdered[i] : null;
                    var label = newLine != null ? (await _context.Items.AsNoTracking().Where(x => x.Id == newLine.ItemId).Select(x => x.Name).FirstOrDefaultAsync(cancellationToken) ?? $"Line {i + 1}") : (oldLine?.Item?.Name ?? $"Line {i + 1}");
                    AddChange($"{label} quantity", oldLine?.Quantity.ToString(), newLine?.Quantity.ToString());
                    AddChange($"{label} unit price", oldLine?.UnitPrice.ToString(), newLine?.UnitPrice.ToString());
                    AddChange($"{label} supplier", (oldLine?.SupplierId ?? oldSupplierId)?.ToString(), (newLine?.SupplierId ?? (newLine != null ? purchase.SupplierId : null))?.ToString());
                }

                if (changes.Count > 0)
                {
                    purchase.EditCount++;
                    foreach (var change in changes)
                        _context.PurchaseEditHistories.Add(new PurchaseEditHistory
                        {
                            PurchaseId = purchase.Id,
                            FieldName = change.Field,
                            PreviousValue = change.Previous,
                            UpdatedValue = change.Updated,
                            EditedBy = _currentUser.UserId ?? 0,
                            EditedByName = _currentUser.Username ?? "Unknown",
                            EditedAt = DateTime.UtcNow
                        });
                }
            }

            _context.PurchaseItems.RemoveRange(purchase.Items);
            foreach (var line in lines)
            {
                line.Purchase = purchase;
                _context.PurchaseItems.Add(line);
            }

            await _context.SaveChangesAsync(cancellationToken);
            return purchase.Id;
        }

        private async Task<List<PurchaseItem>> BuildLinesAsync(SavePurchaseCommand request, CancellationToken cancellationToken)
        {
            var itemIds = request.Items.Select(l => l.ItemId).Distinct().ToList();
            var items = await _context.Items.AsNoTracking()
                .Include(i => i.BaseUnit)
                .Include(i => i.AlternateUnits).ThenInclude(u => u.Unit)
                .Where(i => itemIds.Contains(i.Id))
                .ToDictionaryAsync(i => i.Id, cancellationToken);

            // A line's own supplier must be active; the same as the purchase's is kept as empty.
            var lineSuppliers = request.Items.Where(l => l.SupplierId != null && l.SupplierId != request.SupplierId)
                .Select(l => l.SupplierId!.Value).Distinct().ToList();
            var active = await _context.Suppliers.AsNoTracking().Where(s => lineSuppliers.Contains(s.Id) && s.IsActive)
                .Select(s => s.Id).ToListAsync(cancellationToken);
            var missing = request.Items.Select((l, i) => (Line: l, Number: i + 1))
                .FirstOrDefault(x => x.Line.SupplierId != null && x.Line.SupplierId != request.SupplierId && !active.Contains(x.Line.SupplierId.Value));
            if (missing.Line != null)
                throw new BadRequestException($"Line {missing.Number}: the supplier does not exist or is inactive.");

            var serials = new HashSet<(long, string)>();
            return request.Items.Select((line, index) =>
            {
                var built = BuildLine(line, index + 1, items, serials);
                built.SupplierId = line.SupplierId == request.SupplierId ? null : line.SupplierId;
                return built;
            }).ToList();
        }

        private static PurchaseItem BuildLine(
            PurchaseItemInput line, int number, Dictionary<long, Item> items, HashSet<(long, string)> serials)
        {
            BadRequestException Error(string message) => new($"Line {number}: {message}");

            if (!items.TryGetValue(line.ItemId, out var item) || !item.IsActive)
                throw Error("item does not exist or is inactive.");

            var alternate = item.AlternateUnits.FirstOrDefault(u => u.UnitId == line.UnitId);
            if (alternate == null && line.UnitId != item.BaseUnitId)
                throw Error($"{item.Name} cannot be bought in this unit.");
            var unit = alternate?.Unit ?? item.BaseUnit;
            var factor = alternate?.Factor ?? 1m;

            var baseQuantity = line.Quantity * factor;
            if (!unit.AllowsDecimal && line.Quantity % 1 != 0)
                throw Error($"quantity in {unit.Name} must be a whole number.");
            if (!item.BaseUnit.AllowsDecimal && baseQuantity % 1 != 0)
                throw Error($"quantity in {item.BaseUnit.Name} must be a whole number.");
            if (baseQuantity != Math.Round(baseQuantity, 3))
                throw Error("quantity has too many decimals in the base unit.");

            var batchNo = string.IsNullOrWhiteSpace(line.BatchNo) ? null : line.BatchNo.Trim();
            var remarks = string.IsNullOrWhiteSpace(line.Remarks) ? null : line.Remarks.Trim();
            var serialNumbers = line.SerialNumbers.Select(s => s.Trim().ToUpperInvariant()).ToList();

            if ((item.TrackingMode == TrackingMode.Batch) != (batchNo != null))
                throw Error(batchNo == null ? "batch number is required." : "item is not batch tracked.");
            if (item.HasExpiry != (line.ExpiryDate != null))
                throw Error(line.ExpiryDate == null ? "expiry date is required." : "item has no expiry date.");
            if (item.TrackingMode != TrackingMode.Serial && serialNumbers.Count > 0)
                throw Error("item is not serial tracked.");
            if (item.TrackingMode == TrackingMode.Serial && serialNumbers.Count != baseQuantity)
                throw Error($"{baseQuantity:0} serial numbers are required, {serialNumbers.Count} given.");
            if (serialNumbers.FirstOrDefault(s => !serials.Add((item.Id, s))) is { } repeated)
                throw Error($"serial number {repeated} is repeated.");

            return new PurchaseItem
            {
                ItemId = item.Id,
                UnitId = unit.Id,
                Quantity = line.Quantity,
                Factor = factor,
                BaseQuantity = baseQuantity,
                UnitPrice = line.UnitPrice,
                LineTotal = Math.Round(line.Quantity * line.UnitPrice, 2, MidpointRounding.AwayFromZero),
                BatchNo = batchNo,
                ExpiryDate = line.ExpiryDate,
                Remarks = remarks,
                SerialNumbers = serialNumbers
            };
        }
    }
}
