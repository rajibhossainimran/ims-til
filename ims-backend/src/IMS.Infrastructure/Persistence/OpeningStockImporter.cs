using System.Globalization;
using IMS.Application.Common.Interfaces;
using IMS.Domain.Entities.Inventory;
using IMS.Domain.Entities.Organization;
using IMS.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace IMS.Infrastructure.Persistence
{
    /// <summary>
    /// One-time opening stock from docs/data/stock-2026-02.csv (--import-opening path month-end-date).
    /// Each item gets up to two lots: previous stock, and what was bought in the month. Previous stock and the
    /// undeployed part go to the Main Store; deployed quantities go to the sub-store named by their column.
    /// </summary>
    public class OpeningStockImporter
    {
        private const int FirstStoreColumn = 6; // Serial,Sku,Name,Unit,Category,Purchased,<stores...>,UnitPrice,PreviousStock

        private readonly ApplicationDbContext _context;
        private readonly IStockPostingService _posting;

        public OpeningStockImporter(ApplicationDbContext context, IStockPostingService posting)
        {
            _context = context;
            _posting = posting;
        }

        /// <returns>Number of lots created.</returns>
        public Task<int> ImportAsync(IReadOnlyList<string> lines, DateOnly monthEnd) =>
            _context.ExecuteInTransactionAsync(() => ImportCoreAsync(lines, monthEnd), default);

        private async Task<int> ImportCoreAsync(IReadOnlyList<string> lines, DateOnly monthEnd)
        {
            // Held until commit, so two imports cannot both pass the check below.
            await _posting.LockAllAsync(default);
            if (await _context.StockLedger.AnyAsync())
                throw new InvalidOperationException("Opening stock can be imported only before any stock movement.");

            var header = (lines.FirstOrDefault() ?? "").Split(',').Select(h => h.Trim()).ToArray();
            if (header.Length <= FirstStoreColumn + 2 || header[1] != "Sku" || header[5] != "Purchased" ||
                header[^2] != "UnitPrice" || header[^1] != "PreviousStock")
                throw new InvalidDataException("Unexpected header line.");

            var main = await _context.Stores.SingleAsync(s => s.Type == StoreType.Main);
            var stores = new List<Store>();
            foreach (var name in header[FirstStoreColumn..^2])
            {
                var code = name.ToUpperInvariant().Replace(' ', '-');
                var store = await _context.Stores.FirstOrDefaultAsync(s => s.Code == code);
                if (store == null)
                {
                    store = new Store { Code = code, Name = name, Type = StoreType.Sub };
                    _context.Stores.Add(store);
                }
                stores.Add(store);
            }

            var items = await _context.Items.Include(i => i.BaseUnit).ToDictionaryAsync(i => i.Sku);
            var previousDate = new DateOnly(monthEnd.Year, monthEnd.Month, 1).AddDays(-1);
            var seen = new HashSet<string>();
            var lots = 0;
            var movements = new List<StockMovement>();

            for (var i = 1; i < lines.Count; i++)
            {
                if (string.IsNullOrWhiteSpace(lines[i])) continue;
                var cells = lines[i].Split(',').Select(c => c.Trim()).ToArray();
                InvalidDataException Error(string message) => new($"Line {i + 1}: {message}");

                if (cells.Length != header.Length) throw Error("wrong number of columns.");
                if (!items.TryGetValue(cells[1].ToUpperInvariant(), out var item)) throw Error($"unknown SKU {cells[1]}.");
                if (!seen.Add(item.Sku)) throw Error($"SKU {item.Sku} is repeated.");
                if (item.TrackingMode != TrackingMode.None) throw Error("tracked items cannot be imported without batch or serial numbers.");

                decimal Number(int column)
                {
                    if (!decimal.TryParse(cells[column], NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value))
                        throw Error($"'{cells[column]}' is not a valid number.");
                    return value;
                }
                decimal Quantity(int column)
                {
                    var value = Number(column);
                    if (value != Math.Round(value, item.BaseUnit.AllowsDecimal ? 3 : 0)) throw Error($"invalid quantity {value}.");
                    return value;
                }

                var price = Number(header.Length - 2);
                var previous = Quantity(header.Length - 1);
                var purchased = Quantity(5);
                var deployed = stores.Select((store, n) => (store, quantity: Quantity(FirstStoreColumn + n))).ToList();
                var remaining = purchased - deployed.Sum(d => d.quantity);
                if (remaining < 0) throw Error("more was deployed than purchased.");

                void AddLot(StockLotSource source, string prefix, DateOnly date, IEnumerable<(Store Store, decimal Quantity)> quantities)
                {
                    var lot = new StockLot { LotNo = $"{prefix}-{item.Sku}", ItemId = item.Id, Source = source, ReceivedDate = date, UnitCost = price };
                    _context.StockLots.Add(lot);
                    lots++;
                    movements.AddRange(quantities.Where(q => q.Quantity > 0).Select(q => new StockMovement(
                        q.Store.Id, lot.Id, StockCondition.Good, StockMovementType.Opening, q.Quantity, lot.Id, lot.LotNo)));
                }

                if (previous > 0)
                    AddLot(StockLotSource.OpeningPrevious, "OPN-PREV", previousDate, [(main, previous)]);
                if (purchased > 0)
                    AddLot(StockLotSource.OpeningPurchase, "OPN-CUR", monthEnd, deployed.Append((main, remaining)));
            }

            await _context.SaveChangesAsync();
            await _posting.PostAsync(movements, default);
            return lots;
        }
    }
}
