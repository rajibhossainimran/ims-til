using System.Globalization;
using IMS.Domain.Entities.Catalog;
using Microsoft.EntityFrameworkCore;

namespace IMS.Infrastructure.Persistence
{
    /// <summary>
    /// Imports items from docs/data/stock-2026-02.csv (--import-items path). Reads only the item columns;
    /// the quantity and price columns are for the opening stock import. All rows are saved, or none.
    /// </summary>
    public class ItemCsvImporter
    {
        private const string ExpectedHeader = "Serial,Sku,Name,Unit,Category,";

        private readonly ApplicationDbContext _context;

        public ItemCsvImporter(ApplicationDbContext context)
        {
            _context = context;
        }

        /// <returns>Number of items added; rows whose SKU already exists are skipped.</returns>
        public async Task<int> ImportAsync(IReadOnlyList<string> lines)
        {
            if (lines.Count == 0 || !lines[0].StartsWith(ExpectedHeader, StringComparison.Ordinal))
                throw new InvalidDataException($"The first line must start with '{ExpectedHeader}'.");

            var columnCount = lines[0].Split(',').Length;
            var categories = await _context.Categories.ToDictionaryAsync(c => c.Code);
            var units = await _context.Units.ToDictionaryAsync(u => u.Code);
            var existing = (await _context.Items.Select(i => i.Sku).ToListAsync()).ToHashSet();
            var seen = new HashSet<string>();
            var items = new List<Item>();

            for (var i = 1; i < lines.Count; i++)
            {
                if (string.IsNullOrWhiteSpace(lines[i])) continue;

                var cells = lines[i].Split(',').Select(c => c.Trim()).ToArray();
                InvalidDataException Error(string message) =>
                    new(string.Create(CultureInfo.InvariantCulture, $"Line {i + 1}: {message}"));

                if (cells.Length != columnCount) throw Error("wrong number of columns.");
                var sku = cells[1].ToUpperInvariant();
                if (sku.Length == 0 || cells[2].Length == 0) throw Error("SKU and name are required.");
                if (!seen.Add(sku)) throw Error($"SKU {sku} is repeated.");
                if (!units.TryGetValue(cells[3].ToUpperInvariant(), out var unit)) throw Error($"unknown unit {cells[3]}.");
                if (!categories.TryGetValue(cells[4].ToUpperInvariant(), out var category)) throw Error($"unknown category {cells[4]}.");
                if (existing.Contains(sku)) continue;

                items.Add(new Item { Sku = sku, Name = cells[2], BaseUnit = unit, Category = category });
            }

            _context.Items.AddRange(items);
            await _context.SaveChangesAsync();
            return items.Count;
        }
    }
}
