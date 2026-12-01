using System.Globalization;
using System.Text.RegularExpressions;
using IMS.Application.Common.Exceptions;

namespace IMS.Application.Features.Imports
{
    public sealed class StockSheetRow
    {
        public int Line { get; init; }
        public string Name { get; init; } = "";
        public string Unit { get; init; } = "";
        public string Sku { get; init; } = "";
        public string Category { get; init; } = "";
        public decimal Purchased { get; init; }
        public decimal Previous { get; init; }
        public decimal UnitPrice { get; init; }
        public decimal? PrintedInStore { get; init; }

        /// <summary>One quantity per store column, in the order of the sheet.</summary>
        public List<decimal> Deployed { get; init; } = [];
        public List<string> Errors { get; init; } = [];
    }

    /// <summary>
    /// The monthly audit sheet: Item, UoM, Purchased, one column per sub-store, In Store, Unit Price and
    /// Previous In Store Item. Columns are found by their heading; SKU and Category are optional.
    /// </summary>
    public sealed partial class StockSheet
    {
        private static readonly string[][] Months =
        [
            ["january", "জানুয়ারি", "জানুয়ারী"], ["february", "ফেব্রুয়ারি", "ফেব্রুয়ারী"], ["march", "মার্চ"], ["april", "এপ্রিল"],
            ["may", "মে"], ["june", "জুন"], ["july", "জুলাই"], ["august", "আগস্ট", "অগাস্ট"], ["september", "সেপ্টেম্বর"],
            ["october", "অক্টোবর"], ["november", "নভেম্বর"], ["december", "ডিসেম্বর"]
        ];

        public string Title { get; private init; } = "";
        public int? Year { get; private init; }
        public int? Month { get; private init; }
        public List<string> StoreNames { get; private init; } = [];
        public List<StockSheetRow> Rows { get; private init; } = [];

        [GeneratedRegex(@"\s+")]
        private static partial Regex Spaces();

        /// <summary>For comparing names: single spaces, lower case.</summary>
        public static string Key(string name) => Spaces().Replace(name.Trim(), " ").ToLowerInvariant();

        public static StockSheet Parse(byte[] content)
        {
            var lines = XlsxReader.Read(content);
            var headerIndex = lines.FindIndex(l => l.Cells.Values.Any(v => Key(v) == "item") && l.Cells.Values.Any(v => Key(v) is "uom" or "unit"));
            if (headerIndex < 0) throw new BadRequestException("No heading row with Item and UoM was found in the first sheet.");

            var header = lines[headerIndex];
            int? Find(params string[] names) => header.Cells.Where(c => names.Contains(Key(c.Value))).Select(c => (int?)c.Key).Min();
            int Required(string shown, params string[] names) =>
                Find(names) ?? throw new BadRequestException($"The column '{shown}' is missing.");

            var item = Required("Item", "item");
            var unit = Required("UoM", "uom", "unit");
            var price = Required("Unit Price", "unit price");
            var purchased = Required("Purchased", "purchased");
            var previous = Find("previous in store item", "previous in store", "previous");
            var inStore = Find("in store");
            var sku = Find("sku");
            var category = Find("category");

            // Everything between Purchased and the first total or In Store column is a sub-store.
            var end = header.Cells.Where(c => c.Key > purchased && (Key(c.Value).StartsWith("total") || Key(c.Value) == "in store" || c.Key == price))
                .Select(c => c.Key).DefaultIfEmpty(price).Min();
            var storeColumns = header.Cells.Where(c => c.Key > purchased && c.Key < end && c.Key != sku && c.Key != category && c.Key != previous)
                .Select(c => c.Key).Order().ToList();
            var storeNames = storeColumns.Select(c => Spaces().Replace(header[c], " ")).ToList();
            if (storeNames.Select(Key).Distinct().Count() != storeNames.Count)
                throw new BadRequestException("A sub-store column is repeated.");

            var rows = new List<StockSheetRow>();
            foreach (var line in lines.Skip(headerIndex + 1))
            {
                var name = Spaces().Replace(line[item], " ");
                if (name.Length == 0 || Key(name) is "total" or "grand total" or "মোট") continue;

                var errors = new List<string>();
                decimal Number(int? column, string shown)
                {
                    if (column is not { } c || line[c].Length == 0) return 0;
                    if (!decimal.TryParse(line[c], NumberStyles.Float, CultureInfo.InvariantCulture, out var value) || value is < 0 or > 1_000_000_000)
                    {
                        errors.Add($"{shown}: '{line[c]}' is not a valid number.");
                        return 0;
                    }
                    return Math.Round(value, 6); // Excel saves 3646.275 as 3646.2750000000001
                }

                rows.Add(new StockSheetRow
                {
                    Line = line.Number,
                    Name = name,
                    Unit = line[unit],
                    Sku = sku == null ? "" : line[sku.Value].ToUpperInvariant(),
                    Category = category == null ? "" : line[category.Value],
                    Purchased = Number(purchased, "Purchased"),
                    Deployed = storeColumns.Select((c, i) => Number(c, storeNames[i])).ToList(),
                    PrintedInStore = inStore != null && line[inStore.Value].Length > 0 ? Number(inStore, "In Store") : null,
                    UnitPrice = Number(price, "Unit Price"),
                    Previous = Number(previous, "Previous In Store Item"),
                    Errors = errors
                });
            }
            if (rows.Count == 0) throw new BadRequestException("The sheet has no items.");

            var title = string.Join(' ', lines.Take(headerIndex).SelectMany(l => l.Cells.OrderBy(c => c.Key).Select(c => c.Value.Trim())));
            var (year, month) = MonthOf(title);
            return new StockSheet { Title = title, Year = year, Month = month, StoreNames = storeNames, Rows = rows };
        }

        [GeneratedRegex(@"\b20\d{2}\b")]
        private static partial Regex YearPattern();

        private static (int?, int?) MonthOf(string title)
        {
            var text = string.Concat(title.ToLowerInvariant().Select(c => c is >= '০' and <= '৯' ? (char)('0' + (c - '০')) : c))
                .Normalize();
            // Whole words, so that the Bangla May is not found inside another word.
            var words = text.Split([' ', '-', '–', '—', ',', '.', '/', '(', ')', '\t', '\n'], StringSplitOptions.RemoveEmptyEntries);
            var month = Array.FindIndex(Months, names => names.Any(n => words.Contains(n.Normalize())));
            var year = YearPattern().Match(text);
            return month >= 0 && year.Success ? (int.Parse(year.Value), month + 1) : (null, null);
        }
    }
}
