using System.Globalization;
using System.Text.Json;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using MiniPromo.Data;
using MiniPromo.Models;

namespace MiniPromo.Services;

public sealed record ExportColumnDto(string Header, string Key, int Width = 20, string? Align = null);

public sealed record TableExportRequest(
    string? Title,
    string? Subtitle,
    string? SheetName,
    string? FileName,
    List<ExportColumnDto>? Columns,
    List<Dictionary<string, object?>>? Rows,
    string? Orientation = null);

public interface IPromoExportService
{
    Task<byte[]> ExportPromoXlsxAsync(CancellationToken ct = default);
    Task<byte[]> ExportPromoPdfAsync(CancellationToken ct = default);
    Task<byte[]?> ExportCampaignReportPdfAsync(int campaignId, CancellationToken ct = default);
    Task<byte[]> ExportBiExcelAsync(CancellationToken ct = default);
    Task<byte[]> ExportBiPdfAsync(CancellationToken ct = default);
    byte[] ExportTableXlsx(TableExportRequest req);
    byte[] ExportTablePdf(TableExportRequest req);
}

public sealed class PromoExportService(AppDbContext db, ITenantContext? tenant) : IPromoExportService
{
    private static readonly XLColor BrandBg = XLColor.FromHtml("#B45309");
    private static readonly XLColor ZebraBg = XLColor.FromHtml("#F8FAFC");
    private static readonly XLColor BorderClr = XLColor.FromHtml("#CBD5E1");

    public PromoExportService(AppDbContext db) : this(db, null) { }

    public async Task<byte[]> ExportPromoXlsxAsync(CancellationToken ct = default)
    {
        var campaigns = await db.Campaigns.AsNoTracking().Include(c => c.Prizes).OrderByDescending(c => c.Id).ToListAsync(ct);
        var vouchers = await db.Vouchers.AsNoTracking().Include(v => v.Campaign).OrderByDescending(v => v.Id).Take(5000).ToListAsync(ct);
        var entries = await db.Entries.AsNoTracking().Include(e => e.Campaign).Include(e => e.Prize).OrderByDescending(e => e.Id).Take(5000).ToListAsync(ct);

        using var wb = new XLWorkbook();

        var wsCamp = wb.Worksheets.Add("Chiến dịch KM");
        var campHeaders = new (string Title, double Width)[]
        {
            ("ID", 8),
            ("Mã CD", 16),
            ("Tên chiến dịch", 32),
            ("Kênh bán", 16),
            ("Từ ngày", 14),
            ("Đến ngày", 14),
            ("Trạng thái", 16),
            ("Số hạng giải", 14),
            ("Tổng suất giải", 14),
            ("Đã phát", 12),
            ("Ngân sách trần", 18),
            ("Đã chi", 18),
            ("Mô tả", 36)
        };
        WriteHeaderRow(wsCamp, campHeaders);

        for (var i = 0; i < campaigns.Count; i++)
        {
            var r = i + 2;
            var c = campaigns[i];
            wsCamp.Cell(r, 1).Value = c.Id;
            wsCamp.Cell(r, 2).Value = c.Code;
            wsCamp.Cell(r, 3).Value = c.Name;
            wsCamp.Cell(r, 4).Value = c.Channel;
            wsCamp.Cell(r, 5).Value = c.FromDate.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
            wsCamp.Cell(r, 6).Value = c.ToDate.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
            wsCamp.Cell(r, 7).Value = Ui.Camp(c.Status).text;
            wsCamp.Cell(r, 8).Value = c.Prizes.Count;
            wsCamp.Cell(r, 9).Value = c.Prizes.Sum(p => p.Quantity);
            wsCamp.Cell(r, 10).Value = c.Prizes.Sum(p => p.Awarded);
            wsCamp.Cell(r, 11).Value = (double)c.BudgetCap;
            wsCamp.Cell(r, 11).Style.NumberFormat.Format = "#,##0";
            wsCamp.Cell(r, 12).Value = (double)c.BudgetUsed;
            wsCamp.Cell(r, 12).Style.NumberFormat.Format = "#,##0";
            wsCamp.Cell(r, 13).Value = c.Description ?? "";
            StyleDataRow(wsCamp, r, campHeaders.Length, i % 2 == 1);
        }

        var wsVoucher = wb.Worksheets.Add("Kho Voucher");
        var voucherHeaders = new (string Title, double Width)[]
        {
            ("ID", 8),
            ("Mã Voucher", 20),
            ("Mã CD", 16),
            ("Chiến dịch", 28),
            ("Mệnh giá (đ)", 16),
            ("Đơn tối thiểu", 16),
            ("Cộng dồn", 12),
            ("Trạng thái", 15),
            ("Người sử dụng", 22),
            ("SĐT", 16),
            ("Thời điểm đổi", 19),
            ("Hạn sử dụng", 14)
        };
        WriteHeaderRow(wsVoucher, voucherHeaders);

        for (var i = 0; i < vouchers.Count; i++)
        {
            var r = i + 2;
            var v = vouchers[i];
            wsVoucher.Cell(r, 1).Value = v.Id;
            wsVoucher.Cell(r, 2).Value = v.Code;
            wsVoucher.Cell(r, 3).Value = v.Campaign?.Code ?? "";
            wsVoucher.Cell(r, 4).Value = v.Campaign?.Name ?? "";
            wsVoucher.Cell(r, 5).Value = (double)v.DiscountValue;
            wsVoucher.Cell(r, 5).Style.NumberFormat.Format = "#,##0";
            wsVoucher.Cell(r, 6).Value = (double)v.MinOrderAmount;
            wsVoucher.Cell(r, 6).Style.NumberFormat.Format = "#,##0";
            wsVoucher.Cell(r, 7).Value = v.IsStackable ? "Có" : "Độc quyền";
            wsVoucher.Cell(r, 8).Value = Ui.Voucher(v.Status).text;
            wsVoucher.Cell(r, 9).Value = v.RedeemedBy ?? "";
            wsVoucher.Cell(r, 10).Value = v.RedeemedPhone ?? "";
            wsVoucher.Cell(r, 11).Value = v.RedeemedAt.HasValue ? v.RedeemedAt.Value.ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture) : "—";
            wsVoucher.Cell(r, 12).Value = v.ExpiresAt.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
            StyleDataRow(wsVoucher, r, voucherHeaders.Length, i % 2 == 1);
        }

        var wsEntry = wb.Worksheets.Add("Lượt chơi & Đổi thưởng");
        var entryHeaders = new (string Title, double Width)[]
        {
            ("ID", 8),
            ("Mã tem/QR", 20),
            ("Chiến dịch", 28),
            ("Khách hàng", 22),
            ("SĐT", 15),
            ("Kết quả", 14),
            ("Giải thưởng", 26),
            ("Giá trị (đ)", 16),
            ("Trạng thái trao", 16),
            ("Thời điểm chơi", 19)
        };
        WriteHeaderRow(wsEntry, entryHeaders);

        for (var i = 0; i < entries.Count; i++)
        {
            var r = i + 2;
            var e = entries[i];
            wsEntry.Cell(r, 1).Value = e.Id;
            wsEntry.Cell(r, 2).Value = e.Code;
            wsEntry.Cell(r, 3).Value = e.Campaign?.Name ?? "";
            wsEntry.Cell(r, 4).Value = e.CustomerName ?? "";
            wsEntry.Cell(r, 5).Value = e.Phone ?? "";
            wsEntry.Cell(r, 6).Value = e.Result == PlayResult.Win ? "Trúng thưởng" : "Không trúng";
            wsEntry.Cell(r, 7).Value = e.PrizeName ?? "—";
            wsEntry.Cell(r, 8).Value = (double)(e.Prize?.Value ?? 0m);
            wsEntry.Cell(r, 8).Style.NumberFormat.Format = "#,##0";
            wsEntry.Cell(r, 9).Value = Ui.Claim(e.Claim).text;
            wsEntry.Cell(r, 10).Value = e.CreatedAt.ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture);
            StyleDataRow(wsEntry, r, entryHeaders.Length, i % 2 == 1);
        }

        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    public async Task<byte[]> ExportPromoPdfAsync(CancellationToken ct = default)
    {
        var orgName = await ResolveOrgNameAsync(ct);
        var campaigns = await db.Campaigns.AsNoTracking().Include(c => c.Prizes).OrderByDescending(c => c.Id).ToListAsync(ct);
        var entries = await db.Entries.AsNoTracking().Include(e => e.Prize).ToListAsync(ct);
        var vouchers = await db.Vouchers.AsNoTracking().Include(v => v.Campaign).OrderByDescending(v => v.Id).Take(120).ToListAsync(ct);

        var totalPlays = entries.Count;
        var totalWins = entries.Count(e => e.Result == PlayResult.Win);
        var prizeValue = entries.Where(e => e.Result == PlayResult.Win && e.Prize != null).Sum(e => e.Prize!.Value);
        var redeemedVouchers = vouchers.Where(v => v.Status == VoucherStatus.Redeemed).ToList();
        var redeemedValue = redeemedVouchers.Sum(v => v.ActualDiscountApplied ?? v.DiscountValue);

        using var pdf = new LowMemPdfWriter(
            "MINIPROMO · HỆ THỐNG QUẢN TRỊ KHUYẾN MÃI & VOUCHER ĐA KÊNH",
            "BÁO CÁO CHIẾN DỊCH KHUYẾN MÃI & ĐỔI VOUCHER",
            $"Đơn vị: {orgName} · Chiến dịch: {campaigns.Count} ({campaigns.Count(x => x.IsLiveNow)} LIVE) · Lượt chơi: {totalPlays:N0}",
            $"Xuất lúc: {DateTime.Now:dd/MM/yyyy HH:mm}",
            "MiniPromo Engine · Managed PdfSharpCore",
            landscape: true);

        pdf.AddKpiRow(
        [
            ("Chiến dịch KM", $"{campaigns.Count} ({campaigns.Count(x => x.IsLiveNow)} LIVE)"),
            ("Lượt chơi / Trúng", $"{totalPlays:N0} / {totalWins:N0}"),
            ("Giá trị giải thưởng", FmtMoney(prizeValue)),
            ("Voucher đã đổi", $"{redeemedVouchers.Count} / {vouchers.Count}"),
            ("Giá trị Voucher đã đổi", FmtMoney(redeemedValue))
        ]);

        pdf.AddSectionHeading("1. TỔNG HỢP CHIẾN DỊCH KHUYẾN MÃI & NGÂN SÁCH");
        pdf.AddTable(
            ["Mã CD", "Tên chiến dịch", "Kênh", "Thời gian", "Trạng thái", "Lượt chơi", "Trúng / Suất", "Giá trị trao"],
            [1.1, 2.2, 1.0, 1.3, 1.1, 0.8, 0.9, 1.2],
            campaigns.Select(c =>
            {
                var cEntries = entries.Where(e => e.CampaignId == c.Id).ToList();
                var cWins = cEntries.Count(e => e.Result == PlayResult.Win);
                var cVal = cEntries.Where(e => e.Result == PlayResult.Win && e.Prize != null).Sum(e => e.Prize!.Value);
                return (IReadOnlyList<string>)new[]
                {
                    c.Code, c.Name, c.Channel,
                    $"{c.FromDate:dd/MM/yy} - {c.ToDate:dd/MM/yy}",
                    Ui.Camp(c.Status).text,
                    cEntries.Count.ToString("N0", CultureInfo.InvariantCulture),
                    $"{cWins} / {c.Prizes.Sum(p => p.Quantity)}",
                    FmtMoney(cVal)
                };
            }).ToList());

        pdf.AddSectionHeading("2. GIAO DỊCH ĐỔI VOUCHER GẦN ĐÂY");
        pdf.AddTable(
            ["Mã Voucher", "Chiến dịch", "Mệnh giá", "Đơn tối thiểu", "Trạng thái", "Khách hàng", "Thời điểm đổi"],
            [1.3, 1.8, 1.0, 1.0, 1.0, 1.5, 1.2],
            vouchers.Take(60).Select(v =>
            {
                var cust = string.IsNullOrWhiteSpace(v.RedeemedBy) ? "—" : $"{v.RedeemedBy} ({v.RedeemedPhone})";
                return (IReadOnlyList<string>)new[]
                {
                    v.Code, v.Campaign?.Name ?? "—", FmtMoney(v.DiscountValue),
                    v.MinOrderAmount > 0 ? FmtMoney(v.MinOrderAmount) : "0đ",
                    Ui.Voucher(v.Status).text, cust,
                    v.RedeemedAt.HasValue ? v.RedeemedAt.Value.ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture) : "—"
                };
            }).ToList(),
            "Chưa có dữ liệu Voucher.");

        return pdf.Finish();
    }

    public async Task<byte[]?> ExportCampaignReportPdfAsync(int campaignId, CancellationToken ct = default)
    {
        var c = await db.Campaigns.AsNoTracking().Include(x => x.Prizes).FirstOrDefaultAsync(x => x.Id == campaignId, ct);
        if (c == null) return null;
        var orgName = await ResolveOrgNameAsync(ct);

        var entries = await db.Entries.AsNoTracking().Include(e => e.Prize)
            .Where(e => e.CampaignId == campaignId)
            .OrderByDescending(e => e.Id)
            .ToListAsync(ct);

        var vouchers = await db.Vouchers.AsNoTracking()
            .Where(v => v.CampaignId == campaignId)
            .OrderByDescending(v => v.Id)
            .ToListAsync(ct);

        var totalPlays = entries.Count;
        var totalWins = entries.Count(e => e.Result == PlayResult.Win);
        var prizeValue = entries.Where(e => e.Result == PlayResult.Win && e.Prize != null).Sum(e => e.Prize!.Value);
        var voucherRedeemed = vouchers.Where(v => v.Status == VoucherStatus.Redeemed).ToList();
        var voucherRedeemedValue = voucherRedeemed.Sum(v => v.ActualDiscountApplied ?? v.DiscountValue);

        using var pdf = new LowMemPdfWriter(
            "MINIPROMO · PHIẾU QUYẾT TOÁN NGÂN SÁCH CHIẾN DỊCH",
            $"QUYẾT TOÁN CHIẾN DỊCH {c.Code}",
            $"{c.Name} · Kênh: {c.Channel} · Đơn vị: {orgName}",
            $"Ngày xuất: {DateTime.Now:dd/MM/yyyy HH:mm}",
            $"MiniPromo Campaign Settlement · {c.Code}",
            landscape: false);

        pdf.AddSectionHeading("I. THÔNG TIN CHIẾN DỊCH & KIỂM SOÁT NGÂN SÁCH");
        pdf.AddKeyValueGridWithQr(
        [
            ("Mã chiến dịch", c.Code),
            ("Trạng thái", Ui.Camp(c.Status).text),
            ("Tên chiến dịch", c.Name),
            ("Kênh triển khai", c.Channel),
            ("Thời gian áp dụng", $"{c.FromDate:dd/MM/yyyy} → {c.ToDate:dd/MM/yyyy}"),
            ("Trọng số trượt", c.LoseWeight.ToString(CultureInfo.InvariantCulture)),
            ("Ngân sách trần (Cap)", c.BudgetCap > 0 ? FmtMoney(c.BudgetCap) : "Không giới hạn"),
            ("Đã tiêu thụ", FmtMoney(Math.Max(c.BudgetUsed, prizeValue + voucherRedeemedValue)))
        ], $"https://minipromo.app/play/{c.Code}", $"QR {c.Code}");

        pdf.AddKpiRow(
        [
            ("Lượt tham gia", totalPlays.ToString("N0", CultureInfo.InvariantCulture)),
            ("Lượt trúng giải", totalWins.ToString("N0", CultureInfo.InvariantCulture)),
            ("Tổng giải đã trao", FmtMoney(prizeValue)),
            ("Voucher đã đổi", $"{voucherRedeemed.Count}/{vouchers.Count} ({FmtMoney(voucherRedeemedValue)})")
        ]);

        pdf.AddSectionHeading("1. CƠ CẤU GIẢI THƯỞNG & TÌNH TRẠNG PHÁT THƯỞNG");
        pdf.AddTable(
            ["Hạng", "Tên giải thưởng", "Đơn giá", "Tổng suất", "Đã phát", "Thành tiền"],
            [1.1, 2.3, 1.1, 0.8, 0.8, 1.2],
            c.Prizes.Select(p => (IReadOnlyList<string>)new[]
            {
                p.Tier, p.Name, FmtMoney(p.Value),
                p.Quantity.ToString(CultureInfo.InvariantCulture),
                p.Awarded.ToString(CultureInfo.InvariantCulture),
                FmtMoney(p.Value * p.Awarded)
            }).ToList());

        var winners = entries.Where(e => e.Result == PlayResult.Win).Take(40).ToList();
        pdf.AddSectionHeading($"2. DANH SÁCH KHÁCH HÀNG TRÚNG THƯỞNG ({totalWins} LƯỢT)");
        pdf.AddTable(
            ["Mã tem/QR", "Khách hàng", "SĐT", "Giải thưởng", "Trao thưởng"],
            [1.2, 1.6, 1.1, 1.8, 1.0],
            winners.Select(w => (IReadOnlyList<string>)new[]
            {
                w.Code, w.CustomerName ?? "Khách vãng lai", w.Phone ?? "—",
                w.PrizeName ?? "—", Ui.Claim(w.Claim).text
            }).ToList(),
            "Chưa có lượt trúng thưởng.");

        pdf.AddSignatureRow3(
            ("NGƯỜI LẬP PHIẾU", "(Ký, ghi rõ họ tên)", c.SubmittedBy ?? "Marketing Ops"),
            ("KẾ TOÁN ĐỐI SOÁT", "(Ký, ghi rõ họ tên)", "Phòng Tài chính Kế toán"),
            ("PHÊ DUYỆT QUYẾT TOÁN", "(Ký, đóng dấu)", c.ApprovedBy ?? orgName));

        return pdf.Finish();
    }

    public async Task<byte[]> ExportBiExcelAsync(CancellationToken ct = default)
    {
        var camps = await db.Campaigns.AsNoTracking().Include(c => c.Prizes).OrderByDescending(c => c.Id).ToListAsync(ct);
        var entries = await db.Entries.AsNoTracking().ToListAsync(ct);
        var vouchers = await db.Vouchers.AsNoTracking().ToListAsync(ct);
        var blocked = await db.BlockedEntries.AsNoTracking().OrderByDescending(b => b.Id).ToListAsync(ct);

        using var wb = new XLWorkbook();

        var wsRoi = wb.Worksheets.Add("ROI_ChienDich");
        WriteHeaderRow(wsRoi,
        [
            ("Mã CD", 15), ("Tên chiến dịch", 30), ("Kênh", 15), ("Trạng thái", 16),
            ("Ngân sách trần", 17), ("Đã chi", 17), ("Burn Rate (%)", 14),
            ("GMV ước tính", 18), ("ROI (x)", 10), ("Tỷ lệ đổi Voucher (%)", 18)
        ]);
        for (int i = 0; i < camps.Count; i++)
        {
            var c = camps[i]; int r = i + 2;
            var cV = vouchers.Where(v => v.CampaignId == c.Id).ToList();
            var cRed = cV.Count(v => v.Status == VoucherStatus.Redeemed);
            var pCost = c.Prizes.Sum(p => p.Value * p.Awarded);
            var vCost = cV.Where(v => v.Status == VoucherStatus.Redeemed).Sum(v => v.ActualDiscountApplied ?? v.DiscountValue);
            var used = Math.Max(c.BudgetUsed, pCost + vCost);
            var burn = c.BudgetCap > 0 ? Math.Round(used / c.BudgetCap * 100m, 1) : 0m;
            var gmv = c.EstimatedGmv > 0 ? c.EstimatedGmv : used * 4.5m;
            var roi = used > 0 ? Math.Round(gmv / used, 2) : 0m;
            var redRate = cV.Count > 0 ? Math.Round((decimal)cRed / cV.Count * 100m, 1) : 0m;

            wsRoi.Cell(r, 1).Value = c.Code;
            wsRoi.Cell(r, 2).Value = c.Name;
            wsRoi.Cell(r, 3).Value = c.Channel;
            wsRoi.Cell(r, 4).Value = Ui.Camp(c.Status).text;
            wsRoi.Cell(r, 5).Value = (double)c.BudgetCap; wsRoi.Cell(r, 5).Style.NumberFormat.Format = "#,##0";
            wsRoi.Cell(r, 6).Value = (double)used; wsRoi.Cell(r, 6).Style.NumberFormat.Format = "#,##0";
            wsRoi.Cell(r, 7).Value = (double)burn;
            wsRoi.Cell(r, 8).Value = (double)gmv; wsRoi.Cell(r, 8).Style.NumberFormat.Format = "#,##0";
            wsRoi.Cell(r, 9).Value = (double)roi;
            wsRoi.Cell(r, 10).Value = (double)redRate;
            StyleDataRow(wsRoi, r, 10, i % 2 == 1);
        }

        var wsFraud = wb.Worksheets.Add("ChongGianLan_AntiFraud");
        WriteHeaderRow(wsFraud,
        [
            ("Chiến dịch", 15), ("Mã tem/Voucher", 18), ("SĐT", 15), ("Thiết bị", 18),
            ("Quy tắc vi phạm", 28), ("Hành động", 12), ("Tiết kiệm ước tính", 18), ("Lý do", 42)
        ]);
        for (int i = 0; i < blocked.Count; i++)
        {
            var b = blocked[i]; int r = i + 2;
            wsFraud.Cell(r, 1).Value = b.CampaignCode ?? "—";
            wsFraud.Cell(r, 2).Value = b.EntryCode ?? "—";
            wsFraud.Cell(r, 3).Value = b.Phone ?? "—";
            wsFraud.Cell(r, 4).Value = b.DeviceFingerprint ?? "—";
            wsFraud.Cell(r, 5).Value = b.RuleName;
            wsFraud.Cell(r, 6).Value = b.ActionTaken;
            wsFraud.Cell(r, 7).Value = (double)b.EstimatedSavedValue; wsFraud.Cell(r, 7).Style.NumberFormat.Format = "#,##0";
            wsFraud.Cell(r, 8).Value = b.Reason;
            StyleDataRow(wsFraud, r, 8, i % 2 == 1);
        }

        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    public async Task<byte[]> ExportBiPdfAsync(CancellationToken ct = default)
    {
        var orgName = await ResolveOrgNameAsync(ct);
        var camps = await db.Campaigns.AsNoTracking().Include(c => c.Prizes).OrderByDescending(c => c.Id).ToListAsync(ct);
        var vouchers = await db.Vouchers.AsNoTracking().ToListAsync(ct);
        var blocked = await db.BlockedEntries.AsNoTracking().ToListAsync(ct);

        decimal totalUsed = 0, totalCap = 0, totalGmv = 0;
        var rows = new List<IReadOnlyList<string>>();
        foreach (var c in camps)
        {
            var cV = vouchers.Where(v => v.CampaignId == c.Id).ToList();
            var cRed = cV.Count(v => v.Status == VoucherStatus.Redeemed);
            var pCost = c.Prizes.Sum(p => p.Value * p.Awarded);
            var vCost = cV.Where(v => v.Status == VoucherStatus.Redeemed).Sum(v => v.ActualDiscountApplied ?? v.DiscountValue);
            var used = Math.Max(c.BudgetUsed, pCost + vCost);
            var gmv = c.EstimatedGmv > 0 ? c.EstimatedGmv : used * 4.5m;
            var burn = c.BudgetCap > 0 ? Math.Round(used / c.BudgetCap * 100m, 1) : 0m;
            var roi = used > 0 ? Math.Round(gmv / used, 2) : 0m;
            totalUsed += used; totalCap += c.BudgetCap; totalGmv += gmv;
            rows.Add(new[]
            {
                c.Code, c.Name, c.Channel, Ui.Camp(c.Status).text,
                FmtMoney(used), $"{burn:0.0}%", FmtMoney(gmv), $"{roi:0.00}x",
                cV.Count > 0 ? $"{Math.Round((decimal)cRed / cV.Count * 100m, 1):0.0}%" : "0%"
            });
        }

        using var pdf = new LowMemPdfWriter(
            "MINIPROMO BI · PHÂN TÍCH ROI CHIẾN DỊCH & CHỐNG GIAN LẬN",
            "BÁO CÁO QUẢN TRỊ ROI KHUYẾN MÃI, BURN-RATE & REDEMPTION",
            $"Đơn vị: {orgName} · Tổng chiến dịch: {camps.Count} · Gian lận đã chặn: {blocked.Count}",
            $"Ngày xuất: {DateTime.Now:dd/MM/yyyy HH:mm}",
            "MiniPromo BI · PdfSharpCore",
            landscape: true);

        var avgBurn = totalCap > 0 ? Math.Round(totalUsed / totalCap * 100m, 1) : 0m;
        var netRoi = totalUsed > 0 ? Math.Round(totalGmv / totalUsed, 2) : 0m;
        pdf.AddKpiRow(
        [
            ("Tổng ngân sách đã chi", FmtMoney(totalUsed)),
            ("Tỷ lệ Burn-rate", $"{avgBurn:0.0}%"),
            ("GMV gia tăng ước tính", FmtMoney(totalGmv)),
            ("Hệ số ROI", $"{netRoi:0.00}x"),
            ("Ngăn chặn gian lận", $"{blocked.Count} lượt ({FmtMoney(blocked.Sum(b => b.EstimatedSavedValue))})")
        ]);

        pdf.AddSectionHeading("HIỆU QUẢ ROI, BURN-RATE & TỶ LỆ ĐỔI VOUCHER THEO CHIẾN DỊCH");
        pdf.AddTable(
            ["Mã CD", "Tên chiến dịch", "Kênh", "Trạng thái", "Đã chi", "Burn %", "GMV", "ROI", "Redeem %"],
            [1.0, 2.0, 1.0, 1.1, 1.1, 0.7, 1.2, 0.6, 0.8],
            rows);

        return pdf.Finish();
    }

    public byte[] ExportTableXlsx(TableExportRequest req)
    {
        var cols = ResolveColumns(req);
        var rows = req.Rows ?? [];
        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add(SanitizeSheetName(string.IsNullOrWhiteSpace(req.SheetName) ? "Dữ liệu" : req.SheetName));
        var headers = cols.Select(c => (c.Header, (double)Math.Clamp(c.Width, 10, 65))).ToArray();
        WriteHeaderRow(ws, headers);

        for (var i = 0; i < rows.Count; i++)
        {
            var r = i + 2;
            for (var c = 0; c < cols.Count; c++)
                SetCellValue(ws.Cell(r, c + 1), GetCellValue(rows[i], cols[c].Key));
            StyleDataRow(ws, r, cols.Count, i % 2 == 1);
        }

        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    public byte[] ExportTablePdf(TableExportRequest req)
    {
        var cols = ResolveColumns(req);
        var rows = req.Rows ?? [];
        var title = string.IsNullOrWhiteSpace(req.Title) ? "BÁO CÁO DỮ LIỆU MINIPROMO" : req.Title.Trim();
        var subtitle = string.IsNullOrWhiteSpace(req.Subtitle) ? $"Tổng cộng {rows.Count} bản ghi" : req.Subtitle.Trim();
        var landscape = !string.Equals(req.Orientation, "portrait", StringComparison.OrdinalIgnoreCase);

        using var pdf = new LowMemPdfWriter(
            "MINIPROMO · XUẤT DỮ LIỆU BẢNG",
            title.ToUpperInvariant(),
            subtitle,
            $"Xuất lúc: {DateTime.Now:dd/MM/yyyy HH:mm}",
            "MiniPromo Engine · Managed PdfSharpCore",
            landscape: landscape);

        var headers = cols.Select(c => c.Header).ToList();
        var weights = cols.Select(c => (double)Math.Clamp(c.Width, 8, 50)).ToList();
        var strRows = rows
            .Select(r => (IReadOnlyList<string>)cols.Select(c => Truncate(FormatVal(GetCellValue(r, c.Key)), 140)).ToArray())
            .ToList();
        pdf.AddTable(headers, weights, strRows, "Không có dữ liệu để xuất.");
        return pdf.Finish();
    }

    private async Task<string> ResolveOrgNameAsync(CancellationToken ct)
    {
        var id = tenant?.OrgId ?? TenantContext.DefaultOrgId;
        var org = await db.Orgs.AsNoTracking().FirstOrDefaultAsync(o => o.Id == id, ct);
        return org?.Name ?? "MiniPromo Enterprise";
    }

    private static void WriteHeaderRow(IXLWorksheet ws, (string Title, double Width)[] headers)
    {
        ws.SheetView.FreezeRows(1);
        ws.Row(1).Height = 24;
        for (var i = 0; i < headers.Length; i++)
        {
            var colIdx = i + 1;
            ws.Column(colIdx).Width = headers[i].Width;
            var cell = ws.Cell(1, colIdx);
            cell.Value = headers[i].Title;
            cell.Style.Fill.BackgroundColor = BrandBg;
            cell.Style.Font.FontColor = XLColor.White;
            cell.Style.Font.Bold = true;
            cell.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
            cell.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
            cell.Style.Border.OutsideBorderColor = BorderClr;
        }
    }

    private static void StyleDataRow(IXLWorksheet ws, int row, int colCount, bool zebra)
    {
        for (var c = 1; c <= colCount; c++)
        {
            var cell = ws.Cell(row, c);
            if (zebra) cell.Style.Fill.BackgroundColor = ZebraBg;
            cell.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
            cell.Style.Border.BottomBorder = XLBorderStyleValues.Thin;
            cell.Style.Border.BottomBorderColor = BorderClr;
        }
    }

    private static List<ExportColumnDto> ResolveColumns(TableExportRequest req)
    {
        if (req.Columns is { Count: > 0 }) return req.Columns;
        var first = req.Rows?.FirstOrDefault();
        if (first is null || first.Count == 0) return [new ExportColumnDto("Dữ liệu", "value", 25)];
        return first.Keys.Select(k => new ExportColumnDto(k, k, 22)).ToList();
    }

    private static object? GetCellValue(Dictionary<string, object?>? row, string key)
    {
        if (row is null) return null;
        if (row.TryGetValue(key, out var val)) return val;
        foreach (var kv in row)
            if (string.Equals(kv.Key, key, StringComparison.OrdinalIgnoreCase)) return kv.Value;
        return null;
    }

    private static void SetCellValue(IXLCell cell, object? raw)
    {
        if (raw is null) { cell.Value = ""; return; }
        if (raw is JsonElement je)
        {
            switch (je.ValueKind)
            {
                case JsonValueKind.Number when je.TryGetDouble(out var d): cell.Value = d; return;
                case JsonValueKind.True: cell.Value = "Có"; return;
                case JsonValueKind.False: cell.Value = "Không"; return;
                case JsonValueKind.Null or JsonValueKind.Undefined: cell.Value = ""; return;
                default: cell.Value = Truncate(je.ToString(), 500); return;
            }
        }
        if (raw is int iv) { cell.Value = iv; return; }
        if (raw is long lv) { cell.Value = lv; return; }
        if (raw is decimal mv) { cell.Value = mv; return; }
        if (raw is double dv) { cell.Value = dv; return; }
        if (raw is bool bv) { cell.Value = bv ? "Có" : "Không"; return; }
        cell.Value = Truncate(raw.ToString() ?? "", 500);
    }

    private static string FormatVal(object? raw)
    {
        if (raw is null) return "—";
        if (raw is JsonElement je)
        {
            return je.ValueKind switch
            {
                JsonValueKind.Null or JsonValueKind.Undefined => "—",
                JsonValueKind.True => "Có",
                JsonValueKind.False => "Không",
                _ => je.ToString()
            };
        }
        if (raw is bool b) return b ? "Có" : "Không";
        return raw.ToString() ?? "—";
    }

    private static string FmtMoney(decimal v) => v.ToString("N0", CultureInfo.GetCultureInfo("vi-VN")) + " đ";
    private static string Truncate(string? s, int max) => string.IsNullOrEmpty(s) ? "" : (s.Length <= max ? s : s[..max] + "…");
    private static string SanitizeSheetName(string name)
    {
        foreach (var ch in new[] { ':', '\\', '/', '?', '*', '[', ']' }) name = name.Replace(ch, '_');
        return name.Length > 31 ? name[..31] : name;
    }
}
