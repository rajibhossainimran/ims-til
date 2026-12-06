using FluentValidation;
using IMS.Application.Common.Exceptions;
using IMS.Application.Common.Interfaces;
using IMS.Domain.Entities.Catalog;
using IMS.Domain.Entities.Inventory;
using IMS.Domain.Entities.Organization;
using IMS.Domain.Enums;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Unit = IMS.Domain.Entities.Catalog.Unit;

namespace IMS.Application.Features.Imports
{
    public class StockImportPreviewDto
    {
        public string Title { get; set; } = string.Empty;
        public int? Year { get; set; }
        public int? Month { get; set; }
        public List<ImportStoreDto> Stores { get; set; } = new();
        public List<ImportRowDto> Rows { get; set; } = new();

        /// <summary>Problems of the whole sheet; a row lists its own.</summary>
        public List<string> Errors { get; set; } = new();

        /// <summary>Opening stock was entered before and cannot be entered twice.</summary>
        public bool HasOpening { get; set; }
        public bool HasOtherMovements { get; set; }
        public decimal MainValue { get; set; }
        public decimal SubValue { get; set; }
        public bool HasErrors => Errors.Count > 0 || Rows.Any(r => r.Errors.Count > 0);
    }

    public class ImportStoreDto
    {
        public string Name { get; set; } = string.Empty;
        public long? StoreId { get; set; }
        public decimal Value { get; set; }
    }

    public class ImportRowDto
    {
        public int Line { get; set; }
        public string Name { get; set; } = string.Empty;
        public string Unit { get; set; } = string.Empty;
        public string? Sku { get; set; }
        public long? ItemId { get; set; }
        public long? CategoryId { get; set; }
        public decimal UnitPrice { get; set; }
        public decimal Previous { get; set; }
        public decimal Purchased { get; set; }
        public List<decimal> Deployed { get; set; } = new();

        /// <summary>Purchased and not sent to a sub-store.</summary>
        public decimal Remaining { get; set; }
        public List<string> Errors { get; set; } = new();
        public List<string> Warnings { get; set; } = new();
    }

    public class StockImportResultDto
    {
        public int ItemsAdded { get; set; }
        public int StoresAdded { get; set; }
        public int LotsAdded { get; set; }
        public decimal MainValue { get; set; }
        public decimal SubValue { get; set; }
    }

    internal static class ImportFile
    {
        public const int MaxBytes = 5 * 1024 * 1024;

        public static void Rules<T>(AbstractValidator<T> validator, Func<T, byte[]> content)
        {
            validator.RuleFor(x => content(x)).Must(c => c.Length > 0).WithMessage("Choose an Excel file.").OverridePropertyName("File");
            validator.RuleFor(x => content(x)).Must(c => c.Length <= MaxBytes).WithMessage("The file is larger than 5 MB.").OverridePropertyName("File");
        }
    }

    // ============= PREVIEW =============
    public class PreviewStockImportQuery : IRequest<StockImportPreviewDto>
    {
        public byte[] Content { get; set; } = [];
    }

    public class PreviewStockImportQueryValidator : AbstractValidator<PreviewStockImportQuery>
    {
        public PreviewStockImportQueryValidator() => ImportFile.Rules(this, x => x.Content);
    }

    public class PreviewStockImportQueryHandler(StockSheetImporter importer) : IRequestHandler<PreviewStockImportQuery, StockImportPreviewDto>
    {
        public Task<StockImportPreviewDto> Handle(PreviewStockImportQuery request, CancellationToken cancellationToken) =>
            importer.PreviewAsync(StockSheet.Parse(request.Content), cancellationToken);
    }

    // ============= IMPORT =============
    /// <summary>Adds the items that do not exist yet and, when asked, the opening stock of every store.</summary>
    public class ImportStockCommand : IRequest<StockImportResultDto>
    {
        public byte[] Content { get; set; } = [];
        public bool WithStock { get; set; }

        /// <summary>The month the sheet closes. Needed for the stock.</summary>
        public int Year { get; set; }
        public int Month { get; set; }

        /// <summary>The user knows that stock moved before and the opening stock comes on top of it.</summary>
        public bool AcceptExistingStock { get; set; }

        /// <summary>Category of each new item, by sheet line.</summary>
        public Dictionary<int, long> Categories { get; set; } = new();
    }

    public class ImportStockCommandValidator : AbstractValidator<ImportStockCommand>
    {
        public ImportStockCommandValidator()
        {
            ImportFile.Rules(this, x => x.Content);
            RuleFor(x => x.Year).InclusiveBetween(2020, 2100).When(x => x.WithStock);
            RuleFor(x => x.Month).InclusiveBetween(1, 12).When(x => x.WithStock);
            RuleFor(x => x.Categories).NotNull();
        }
    }

    public class ImportStockCommandHandler(StockSheetImporter importer) : IRequestHandler<ImportStockCommand, StockImportResultDto>
    {
        public Task<StockImportResultDto> Handle(ImportStockCommand request, CancellationToken cancellationToken) =>
            importer.ImportAsync(request, cancellationToken);
    }

    public class StockSheetImporter(IApplicationDbContext context, IStockPostingService posting)
    {
        public async Task<StockImportPreviewDto> PreviewAsync(StockSheet sheet, CancellationToken cancellationToken)
        {
            var stores = await context.Stores.AsNoTracking().ToListAsync(cancellationToken);
            var items = await context.Items.AsNoTracking().Include(i => i.BaseUnit).ToListAsync(cancellationToken);
            var units = await context.Units.AsNoTracking().ToListAsync(cancellationToken);
            var categories = await context.Categories.AsNoTracking().ToListAsync(cancellationToken);

            var preview = new StockImportPreviewDto
            {
                Title = sheet.Title,
                Year = sheet.Year,
                Month = sheet.Month,
                HasOpening = await context.StockLedger.AnyAsync(e => e.MovementType == StockMovementType.Opening, cancellationToken),
                HasOtherMovements = await context.StockLedger.AnyAsync(e => e.MovementType != StockMovementType.Opening, cancellationToken)
            };

            foreach (var name in sheet.StoreNames)
            {
                var store = stores.FirstOrDefault(s => StockSheet.Key(s.Name) == StockSheet.Key(name) || s.Code == StoreCode(name));
                if (name.Length > 200) preview.Errors.Add($"The column name '{name[..40]}...' is too long.");
                if (store is { Type: StoreType.Main }) preview.Errors.Add($"The column '{name}' is the Main Store; its stock comes from the In Store column.");
                if (store is { IsActive: false }) preview.Errors.Add($"The sub-store '{name}' is inactive.");
                if (store != null && stores.Any(s => s.ParentStoreId == store.Id))
                    preview.Errors.Add($"'{name}' is divided into zones; use one column per zone instead.");
                if (store is { Type: StoreType.Project }) preview.Errors.Add($"'{name}' is a project, not a sub-store.");
                preview.Stores.Add(new ImportStoreDto { Name = name, StoreId = store?.Id });
            }
            if (sheet.StoreNames.Select(StoreCode).Distinct().Count() != sheet.StoreNames.Count)
                preview.Errors.Add("Two sub-store names are too similar.");

            var seen = new HashSet<string>();
            var seenItems = new HashSet<long>();
            foreach (var row in sheet.Rows)
            {
                var dto = new ImportRowDto
                {
                    Line = row.Line,
                    Name = row.Name,
                    Unit = row.Unit,
                    UnitPrice = row.UnitPrice,
                    Previous = row.Previous,
                    Purchased = row.Purchased,
                    Deployed = row.Deployed,
                    Remaining = row.Purchased - row.Deployed.Sum(),
                    Errors = [.. row.Errors]
                };
                preview.Rows.Add(dto);

                if (row.Name.Length > 200) dto.Errors.Add("The name is longer than 200 characters.");
                if (row.Sku.Length > 50) dto.Errors.Add("The SKU is longer than 50 characters.");
                var unit = FindUnit(units, row.Unit);
                if (unit == null) dto.Errors.Add($"Unknown unit '{row.Unit}'. Add it on the Units page first.");

                var matches = row.Sku.Length > 0
                    ? items.Where(i => i.Sku == row.Sku).ToList()
                    : items.Where(i => StockSheet.Key(i.Name) == StockSheet.Key(row.Name)).ToList();
                if (matches.Count > 1) dto.Errors.Add("More than one item has this name. Add a SKU column to tell them apart.");
                if (matches.Count == 1)
                {
                    var item = matches[0];
                    dto.ItemId = item.Id;
                    dto.Sku = item.Sku;
                    dto.CategoryId = item.CategoryId;
                    if (unit != null && unit.Id != item.BaseUnitId) dto.Errors.Add($"The item is kept in {item.BaseUnit.Name}, not {unit.Name}.");
                    if (item.TrackingMode != TrackingMode.None) dto.Errors.Add("Items with batch or serial numbers cannot be imported; enter a purchase.");
                    if (!item.IsActive) dto.Warnings.Add("The item is inactive.");
                    if (!seenItems.Add(item.Id)) dto.Errors.Add("The item is repeated.");
                }
                else if (matches.Count == 0)
                {
                    dto.Sku = row.Sku.Length > 0 ? row.Sku : null;
                    if (!seen.Add(row.Sku.Length > 0 ? "sku:" + row.Sku : StockSheet.Key(row.Name))) dto.Errors.Add("The item is repeated.");
                    if (row.Category.Length > 0)
                    {
                        dto.CategoryId = categories.FirstOrDefault(c => c.IsActive &&
                            (StockSheet.Key(c.Name) == StockSheet.Key(row.Category) || c.Code == row.Category.ToUpperInvariant()))?.Id;
                        if (dto.CategoryId == null) dto.Errors.Add($"Unknown category '{row.Category}'.");
                    }
                }

                if (dto.Remaining < 0) dto.Errors.Add("More was sent to the sub-stores than was purchased.");
                var decimals = unit?.AllowsDecimal == true ? 3 : 0;
                if (row.Deployed.Append(row.Purchased).Append(row.Previous).Any(q => q != Math.Round(q, decimals)))
                    dto.Errors.Add($"Invalid quantity for {unit?.Name ?? row.Unit}.");
                if (row.UnitPrice == 0 && row.Purchased + row.Previous > 0) dto.Errors.Add("The unit price is missing.");
                if (row.PrintedInStore is { } printed && printed != dto.Remaining)
                    dto.Warnings.Add($"In Store says {printed:0.###}, but purchased minus sent is {dto.Remaining:0.###}. The calculated quantity is used.");

                preview.MainValue += (dto.Remaining + dto.Previous) * dto.UnitPrice;
                for (var i = 0; i < preview.Stores.Count; i++)
                    preview.Stores[i].Value += dto.Deployed[i] * dto.UnitPrice;
            }
            preview.SubValue = preview.Stores.Sum(s => s.Value);
            return preview;
        }

        public Task<StockImportResultDto> ImportAsync(ImportStockCommand request, CancellationToken cancellationToken) =>
            context.ExecuteInTransactionAsync(() => ImportCoreAsync(request, cancellationToken), cancellationToken);

        private async Task<StockImportResultDto> ImportCoreAsync(ImportStockCommand request, CancellationToken cancellationToken)
        {
            // Held until commit, so two imports cannot both pass the checks below.
            await posting.LockAllAsync(cancellationToken);

            var sheet = StockSheet.Parse(request.Content);
            var preview = await PreviewAsync(sheet, cancellationToken);
            if (preview.HasErrors)
            {
                var first = preview.Errors.FirstOrDefault() ??
                    preview.Rows.Where(r => r.Errors.Count > 0).Select(r => $"Line {r.Line}, {r.Name}: {r.Errors[0]}").First();
                throw new BadRequestException(first);
            }
            if (request.WithStock && preview.HasOpening)
                throw new BadRequestException("Opening stock was already entered. It can be entered only once.");
            if (request.WithStock && preview.HasOtherMovements && !request.AcceptExistingStock)
                throw new BadRequestException("Stock already moved in the system. Confirm that the opening stock comes on top of it.");

            var result = new StockImportResultDto();
            var itemIds = await AddItemsAsync(request, preview, result, cancellationToken);
            if (request.WithStock)
                await AddStockAsync(request, preview, itemIds, result, cancellationToken);
            else
                await context.SaveChangesAsync(cancellationToken);
            return result;
        }

        private async Task<Dictionary<int, (long Id, string Sku)>> AddItemsAsync(
            ImportStockCommand request, StockImportPreviewDto preview, StockImportResultDto result, CancellationToken cancellationToken)
        {
            var units = await context.Units.ToListAsync(cancellationToken);
            var categories = await context.Categories.Where(c => c.IsActive).ToDictionaryAsync(c => c.Id, cancellationToken);
            var skus = (await context.Items.Select(i => i.Sku).ToListAsync(cancellationToken)).ToHashSet();
            var ids = new Dictionary<int, (long, string)>();

            foreach (var row in preview.Rows)
            {
                if (row.ItemId is { } existing)
                {
                    ids[row.Line] = (existing, row.Sku!);
                    continue;
                }

                var categoryId = request.Categories.TryGetValue(row.Line, out var chosen) ? chosen : row.CategoryId;
                if (categoryId == null || !categories.TryGetValue(categoryId.Value, out var category))
                    throw new BadRequestException($"Choose a category for {row.Name}.");

                var sku = row.Sku ?? NextSku(category.Code, skus);
                skus.Add(sku);
                var item = new Item { Sku = sku, Name = row.Name, CategoryId = category.Id, BaseUnitId = FindUnit(units, row.Unit)!.Id };
                context.Items.Add(item);
                ids[row.Line] = (item.Id, sku);
                result.ItemsAdded++;
            }
            return ids;
        }

        private async Task AddStockAsync(ImportStockCommand request, StockImportPreviewDto preview,
            Dictionary<int, (long Id, string Sku)> items, StockImportResultDto result, CancellationToken cancellationToken)
        {
            var main = await context.Stores.SingleAsync(s => s.Type == StoreType.Main, cancellationToken);
            var storeIds = new List<long>();
            foreach (var dto in preview.Stores)
            {
                if (dto.StoreId is { } id)
                {
                    storeIds.Add(id);
                    continue;
                }
                var store = new Store { Code = StoreCode(dto.Name), Name = dto.Name, Type = StoreType.Sub };
                context.Stores.Add(store);
                storeIds.Add(store.Id);
                result.StoresAdded++;
            }

            var first = new DateOnly(request.Year, request.Month, 1);
            var movements = new List<StockMovement>();
            foreach (var row in preview.Rows)
            {
                var (itemId, sku) = items[row.Line];

                // The lot number is unique, so the same item cannot get a second opening.
                void AddLot(StockLotSource source, string prefix, DateOnly date, IEnumerable<(long StoreId, decimal Quantity)> quantities)
                {
                    var lot = new StockLot { LotNo = $"{prefix}-{sku}", ItemId = itemId, Source = source, ReceivedDate = date, UnitCost = row.UnitPrice };
                    context.StockLots.Add(lot);
                    result.LotsAdded++;
                    movements.AddRange(quantities.Where(q => q.Quantity > 0).Select(q => new StockMovement(
                        q.StoreId, lot.Id, StockCondition.Good, StockMovementType.Opening, q.Quantity, lot.Id, lot.LotNo)));
                }

                if (row.Previous > 0)
                    AddLot(StockLotSource.OpeningPrevious, "OPN-PREV", first.AddDays(-1), [(main.Id, row.Previous)]);
                if (row.Purchased > 0)
                    AddLot(StockLotSource.OpeningPurchase, "OPN-CUR", first.AddMonths(1).AddDays(-1),
                        row.Deployed.Select((q, i) => (storeIds[i], q)).Append((main.Id, row.Remaining)));
            }

            await context.SaveChangesAsync(cancellationToken);
            await posting.PostAsync(movements, cancellationToken);
            result.MainValue = preview.MainValue;
            result.SubValue = preview.SubValue;
        }

        private static string StoreCode(string name)
        {
            var code = StockSheet.Key(name).ToUpperInvariant().Replace(' ', '-');
            return code.Length <= 30 ? code : code[..30];
        }

        private static Unit? FindUnit(List<Unit> units, string text)
        {
            var key = StockSheet.Key(text);
            if (key is "pc" or "piece" or "pieces") key = "pcs"; // the paper sheets use both
            return units.FirstOrDefault(u => u.IsActive && (StockSheet.Key(u.Code) == key || StockSheet.Key(u.Name) == key));
        }

        /// <summary>PAS-046 after PAS-045, from the first letters of the category.</summary>
        private static string NextSku(string categoryCode, HashSet<string> skus)
        {
            var prefix = (categoryCode.Length > 3 ? categoryCode[..3] : categoryCode) + "-";
            var last = skus.Where(s => s.StartsWith(prefix, StringComparison.Ordinal))
                .Select(s => int.TryParse(s.AsSpan(prefix.Length), out var n) ? n : 0).DefaultIfEmpty().Max();
            return $"{prefix}{last + 1:D3}";
        }
    }
}
