using ClosedXML.Excel;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using MiniPromo.Data;
using MiniPromo.Services;
using Xunit;

namespace MiniPromo.Tests;

public class ExportServiceTests
{
    private static (AppDbContext db, IPromoExportService svc, SqliteConnection conn) NewExportSvc()
    {
        var conn = new SqliteConnection("DataSource=:memory:");
        conn.Open();
        var opt = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(conn).Options;
        var db = new AppDbContext(opt, new TenantContext { OrgId = TenantContext.DefaultOrgId });
        db.Database.EnsureCreated();
        return (db, new PromoExportService(db), conn);
    }

    [Fact]
    public async Task ExportPromoXlsx_ProducesValidWorkbook_WithThreeSheets()
    {
        var (db, svc, conn) = NewExportSvc();
        using (conn)
        {
            await Seeder.SeedAsync(db);
            var bytes = await svc.ExportPromoXlsxAsync();

            Assert.Equal(new byte[] { (byte)'P', (byte)'K', 0x03, 0x04 }, bytes[..4]);
            using var ms = new MemoryStream(bytes);
            using var wb = new XLWorkbook(ms);
            Assert.Equal(3, wb.Worksheets.Count);
            var ws1 = wb.Worksheet(1);
            Assert.Equal(1, ws1.SheetView.SplitRow);
            Assert.True(ws1.Cell(1, 1).Style.Font.Bold);
            Assert.True(ws1.RowsUsed().Count() > 1);
        }
    }

    [Fact]
    public async Task ExportPromoPdf_And_CampaignReportPdf_ProduceValidPdfs_And_ReturnNullIfNotFound()
    {
        var (db, svc, conn) = NewExportSvc();
        using (conn)
        {
            await Seeder.SeedAsync(db);

            var summaryPdf = await svc.ExportPromoPdfAsync();
            Assert.Equal("%PDF-", System.Text.Encoding.ASCII.GetString(summaryPdf, 0, 5));

            var campId = await db.Campaigns.Select(c => c.Id).FirstAsync();
            var reportPdf = await svc.ExportCampaignReportPdfAsync(campId);
            Assert.NotNull(reportPdf);
            Assert.Equal("%PDF-", System.Text.Encoding.ASCII.GetString(reportPdf!, 0, 5));

            var missing = await svc.ExportCampaignReportPdfAsync(-999999);
            Assert.Null(missing);
        }
    }

    [Fact]
    public void ExportTable_UniversalEndpoints_ProduceValidXlsxAndPdf()
    {
        var (_, svc, conn) = NewExportSvc();
        using (conn)
        {
            var req = new TableExportRequest(
                "Bảng kiểm thử khuyến mãi",
                "Chiến dịch Q3",
                "KhuyenMai",
                "promo-test.xlsx",
                [new ExportColumnDto("Mã", "code", 16), new ExportColumnDto("Mệnh giá", "val", 14, "right")],
                [new() { ["code"] = "VCH01", ["val"] = 100000 }]
            );

            var xlsx = svc.ExportTableXlsx(req);
            Assert.Equal(new byte[] { (byte)'P', (byte)'K', 0x03, 0x04 }, xlsx[..4]);
            using var ms = new MemoryStream(xlsx);
            using var wb = new XLWorkbook(ms);
            Assert.Equal("VCH01", wb.Worksheet(1).Cell(2, 1).GetString());

            var pdf = svc.ExportTablePdf(req);
            Assert.Equal("%PDF-", System.Text.Encoding.ASCII.GetString(pdf, 0, 5));
        }
    }
}
