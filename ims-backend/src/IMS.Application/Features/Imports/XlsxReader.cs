using System.IO.Compression;
using System.Xml;
using IMS.Application.Common.Exceptions;

namespace IMS.Application.Features.Imports
{
    public sealed record SheetLine(int Number, IReadOnlyDictionary<int, string> Cells)
    {
        /// <summary>Trimmed text of a column counted from 0, empty when there is none.</summary>
        public string this[int column] => Cells.TryGetValue(column, out var value) ? value.Trim() : "";
    }

    /// <summary>Reads the values of the first sheet of an .xlsx file. Formulas give their last saved result.</summary>
    public static class XlsxReader
    {
        private const int MaxPartBytes = 20 * 1024 * 1024; // unpacked, so a small file cannot fill the memory
        private const int MaxRows = 5000;
        private const int MaxColumns = 100;

        public static List<SheetLine> Read(byte[] content)
        {
            try
            {
                using var archive = new ZipArchive(new MemoryStream(content), ZipArchiveMode.Read);
                var shared = ReadSharedStrings(archive);
                return ReadSheet(archive, FirstSheetPath(archive), shared);
            }
            catch (Exception e) when (e is InvalidDataException or XmlException or FormatException)
            {
                throw new BadRequestException("The file is not a readable Excel workbook (.xlsx).");
            }
        }

        private static XmlReader? Open(ZipArchive archive, string path)
        {
            var entry = archive.GetEntry(path);
            if (entry == null) return null;

            var buffer = new MemoryStream();
            using (var stream = entry.Open())
            {
                var chunk = new byte[81920];
                int read;
                while ((read = stream.Read(chunk)) > 0)
                {
                    if (buffer.Length + read > MaxPartBytes) throw new BadRequestException("The workbook is too large.");
                    buffer.Write(chunk, 0, read);
                }
            }
            buffer.Position = 0;
            return XmlReader.Create(buffer, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
        }

        private static string FirstSheetPath(ZipArchive archive)
        {
            string? id = null;
            using (var workbook = Open(archive, "xl/workbook.xml") ?? throw new InvalidDataException())
            {
                while (id == null && workbook.Read())
                {
                    if (workbook is { NodeType: XmlNodeType.Element, LocalName: "sheet" } && workbook.GetAttribute("state") is (null or "visible"))
                        id = workbook.GetAttribute("id", "http://schemas.openxmlformats.org/officeDocument/2006/relationships");
                }
            }

            using var relations = Open(archive, "xl/_rels/workbook.xml.rels") ?? throw new InvalidDataException();
            while (relations.Read())
            {
                if (relations is { NodeType: XmlNodeType.Element, LocalName: "Relationship" } && relations.GetAttribute("Id") == id)
                {
                    var target = relations.GetAttribute("Target") ?? throw new InvalidDataException();
                    return target.StartsWith('/') ? target[1..] : "xl/" + target;
                }
            }
            throw new InvalidDataException();
        }

        private static List<string> ReadSharedStrings(ZipArchive archive)
        {
            var strings = new List<string>();
            using var reader = Open(archive, "xl/sharedStrings.xml");
            if (reader == null) return strings;

            while (reader.Read())
            {
                if (reader is { NodeType: XmlNodeType.Element, LocalName: "si" })
                    strings.Add(ReadText(reader, "si"));
            }
            return strings;
        }

        /// <summary>All text of an element, without the pronunciation hints Excel may add.</summary>
        private static string ReadText(XmlReader reader, string element)
        {
            var text = "";
            if (reader.IsEmptyElement) return text;
            var hint = false;
            while (reader.Read() && !(reader.NodeType == XmlNodeType.EndElement && reader.LocalName == element))
            {
                if (reader.LocalName == "rPh") hint = reader.NodeType == XmlNodeType.Element && !reader.IsEmptyElement;
                else if (!hint && reader.NodeType is (XmlNodeType.Text or XmlNodeType.SignificantWhitespace or XmlNodeType.Whitespace or XmlNodeType.CDATA))
                    text += reader.Value;
            }
            return text;
        }

        private static List<SheetLine> ReadSheet(ZipArchive archive, string path, List<string> shared)
        {
            var lines = new List<SheetLine>();
            using var reader = Open(archive, path) ?? throw new InvalidDataException();
            Dictionary<int, string>? cells = null;
            var number = 0;

            while (reader.Read())
            {
                if (reader.NodeType != XmlNodeType.Element) continue;
                if (reader.LocalName == "row")
                {
                    if (lines.Count >= MaxRows) throw new BadRequestException($"The sheet has more than {MaxRows} rows.");
                    number = int.TryParse(reader.GetAttribute("r"), out var r) ? r : number + 1;
                    cells = [];
                    lines.Add(new SheetLine(number, cells));
                }
                else if (reader.LocalName == "c" && cells != null)
                {
                    var column = ColumnOf(reader.GetAttribute("r"), cells.Count == 0 ? 0 : cells.Keys.Max() + 1);
                    var type = reader.GetAttribute("t");
                    var value = ReadCell(reader);
                    if (type == "s") value = int.TryParse(value, out var index) && index >= 0 && index < shared.Count ? shared[index] : throw new InvalidDataException();
                    if (type == "e") value = "#" + value.TrimStart('#');
                    if (value.Length > 0 && column < MaxColumns) cells[column] = value;
                }
            }
            return lines;
        }

        private static string ReadCell(XmlReader reader)
        {
            if (reader.IsEmptyElement) return "";
            var value = "";
            while (reader.Read() && !(reader.NodeType == XmlNodeType.EndElement && reader.LocalName == "c"))
            {
                if (reader is { NodeType: XmlNodeType.Element, LocalName: "v" or "is" })
                    value = ReadText(reader, reader.LocalName);
            }
            return value;
        }

        /// <summary>'B12' is column 1.</summary>
        private static int ColumnOf(string? reference, int fallback)
        {
            if (string.IsNullOrEmpty(reference)) return fallback;
            var column = 0;
            foreach (var c in reference.TakeWhile(char.IsAsciiLetterUpper))
                column = Math.Min(column * 26 + (c - 'A' + 1), 100_000);
            return column - 1;
        }
    }
}
