using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MiniPromo.Services;

namespace MiniPromo.Controllers;

[Authorize]
[ApiController]
[Route("api/v1/export")]
public class ExportController(IPromoExportService exportSvc) : ControllerBase
{
    private const string XlsxMime = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
    private const string PdfMime = "application/pdf";

    [HttpGet("promo.xlsx")]
    public async Task<IActionResult> PromoXlsx(CancellationToken ct)
    {
        var bytes = await exportSvc.ExportPromoXlsxAsync(ct);
        return File(bytes, XlsxMime, $"khuyen-mai-voucher-{DateTime.Now:yyyyMMdd-HHmm}.xlsx");
    }

    [HttpGet("promo.pdf")]
    public async Task<IActionResult> PromoPdf(CancellationToken ct)
    {
        var bytes = await exportSvc.ExportPromoPdfAsync(ct);
        return File(bytes, PdfMime, $"bao-cao-khuyen-mai-{DateTime.Now:yyyyMMdd-HHmm}.pdf");
    }

    [HttpGet("bi.xlsx")]
    public async Task<IActionResult> BiXlsx(CancellationToken ct)
    {
        var bytes = await exportSvc.ExportBiExcelAsync(ct);
        return File(bytes, XlsxMime, $"MiniPromo-ROI-BI-{DateTime.Now:yyyyMMdd}.xlsx");
    }

    [HttpGet("bi.pdf")]
    public async Task<IActionResult> BiPdf(CancellationToken ct)
    {
        var bytes = await exportSvc.ExportBiPdfAsync(ct);
        return File(bytes, PdfMime, $"MiniPromo-ROI-BI-{DateTime.Now:yyyyMMdd}.pdf");
    }

    [HttpGet("campaigns/{id:int}/report.pdf")]
    public async Task<IActionResult> CampaignReportPdf(int id, CancellationToken ct)
    {
        var bytes = await exportSvc.ExportCampaignReportPdfAsync(id, ct);
        if (bytes == null) return NotFound(new { error = "Không tìm thấy chiến dịch." });
        return File(bytes, PdfMime, $"quyet-toan-chien-dich-{id}.pdf");
    }

    [HttpPost("table.xlsx")]
    public IActionResult TableXlsx([FromBody] TableExportRequest req)
    {
        var bytes = exportSvc.ExportTableXlsx(req);
        return File(bytes, XlsxMime, EnsureExt(req.FileName, "du-lieu-promo", ".xlsx"));
    }

    [HttpPost("table.pdf")]
    public IActionResult TablePdf([FromBody] TableExportRequest req)
    {
        var bytes = exportSvc.ExportTablePdf(req);
        return File(bytes, PdfMime, EnsureExt(req.FileName, "bao-cao-promo", ".pdf"));
    }

    private static string EnsureExt(string? raw, string fallback, string ext)
    {
        var baseName = string.IsNullOrWhiteSpace(raw) ? fallback : Path.GetFileNameWithoutExtension(raw.Trim());
        return string.IsNullOrWhiteSpace(baseName) ? fallback + ext : baseName + ext;
    }
}
