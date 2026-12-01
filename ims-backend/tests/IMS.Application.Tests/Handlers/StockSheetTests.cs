using System.IO.Compression;
using IMS.Application.Common.Exceptions;
using IMS.Application.Features.Imports;

namespace IMS.Application.Tests.Handlers
{
    public class StockSheetTests
    {
        private static byte[] AuditFile => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "store-audit-2026-05.xlsx"));

        /// <summary>A small workbook with inline texts, as other programs write them.</summary>
        private static byte[] Workbook(params string[][] rows)
        {
            var stream = new MemoryStream();
            using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, true))
            {
                void Part(string path, string xml)
                {
                    using var writer = new StreamWriter(zip.CreateEntry(path).Open());
                    writer.Write(xml);
                }
                Part("xl/workbook.xml", "<workbook xmlns:r='http://schemas.openxmlformats.org/officeDocument/2006/relationships'><sheets><sheet name='h' state='hidden' r:id='x'/><sheet name='a' r:id='r1'/></sheets></workbook>");
                Part("xl/_rels/workbook.xml.rels", "<Relationships><Relationship Id='r1' Target='worksheets/s.xml'/></Relationships>");
                Part("xl/worksheets/s.xml", "<worksheet><sheetData>" + string.Concat(rows.Select((cells, r) =>
                    $"<row r='{r + 1}'>" + string.Concat(cells.Select((c, i) =>
                        $"<c r='{(char)('A' + i)}{r + 1}' t='inlineStr'><is><t>{System.Security.SecurityElement.Escape(c)}</t></is></c>")) + "</row>")) + "</sheetData></worksheet>");
            }
            return stream.ToArray();
        }

        private static readonly string[] Header = ["Item", "UoM", "Purchased", "Site A", "Total Deployed", "In Store", "Unit Price", "Previous In Store Item"];

        [Fact]
        public void AuditSheet_IsReadCompletely()
        {
            var sheet = StockSheet.Parse(AuditFile);
            Assert.Equal((2026, 5), (sheet.Year, sheet.Month));
            Assert.Equal(["Dhaka Cantonment", "Mirpur", "Jolshiri", "Savar DOHS"], sheet.StoreNames);
            Assert.Equal(58, sheet.Rows.Count);
            Assert.All(sheet.Rows, r => Assert.Empty(r.Errors));

            // Every printed number of the paper sheet, recalculated.
            Assert.All(sheet.Rows, r => Assert.Equal(r.PrintedInStore, r.Purchased - r.Deployed.Sum()));
            // The total printed in the file, 585502.05, leaves out its last line (Power Meter, 6600).
            Assert.Equal(585502.05m + 6600, sheet.Rows.Sum(r => r.Deployed.Sum() * r.UnitPrice));
            Assert.Equal(19826.275m, sheet.Rows.Sum(r => (r.Purchased - r.Deployed.Sum()) * r.UnitPrice));
            Assert.Equal(207858m, sheet.Rows.Sum(r => r.Previous * r.UnitPrice));

            var utp = sheet.Rows[0];
            Assert.Equal(("UTP Cable Cat-6", "Mtr", 7015m, 11.955m), (utp.Name, utp.Unit, utp.Purchased, utp.UnitPrice));
            Assert.Equal([5950m, 355m, 100m, 305m], utp.Deployed);
        }

        [Theory]
        [InlineData("মাসিক মজুদ গণনা- ফেব্রুয়ারি ২০২৬", 2)]
        [InlineData("Store audit - March 2026", 3)]
        [InlineData("মাসিক মজুদ গণনা", null)]
        public void Month_IsReadFromTheTitle(string title, int? month) =>
            Assert.Equal(month, StockSheet.Parse(Workbook([title], Header, ["Bag", "Pcs", "1", "", "", "1", "5", ""])).Month);

        [Fact]
        public void BadNumbers_AreReportedOnTheirRow()
        {
            var sheet = StockSheet.Parse(Workbook(Header, ["Bag", "Pcs", "ten", "-1", "", "", "5", ""], ["Total", "", "9"]));
            var row = Assert.Single(sheet.Rows);
            Assert.Equal(2, row.Errors.Count);
        }

        [Fact]
        public void WrongFiles_AreRefused()
        {
            Assert.Throws<BadRequestException>(() => StockSheet.Parse("not a workbook"u8.ToArray()));
            Assert.Throws<BadRequestException>(() => StockSheet.Parse(Workbook(["Name", "Price"], ["Bag", "5"])));
            Assert.Throws<BadRequestException>(() => StockSheet.Parse(Workbook(["Item", "UoM", "Purchased"], ["Bag", "Pcs", "5"])));
            Assert.Throws<BadRequestException>(() => StockSheet.Parse(Workbook(Header)));

            var stream = new MemoryStream(); // unpacks to far more than its size
            using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, true))
            using (var writer = new StreamWriter(zip.CreateEntry("xl/sharedStrings.xml").Open()))
                for (var i = 0; i < 300; i++) writer.Write(new string(' ', 100_000));
            Assert.Throws<BadRequestException>(() => StockSheet.Parse(stream.ToArray()));
        }
    }
}
