using System.Globalization;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using MiniPromo.Data;
using MiniPromo.Models;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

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
    byte[] ExportTableXlsx(TableExportRequest req);
    byte[] ExportTablePdf(TableExportRequest req);
}

public sealed class PromoExportService(AppDbContext db) : IPromoExportService
{
    private static readonly string PdfFont = OperatingSystem.IsLinux() ? "DejaVu Sans" : "Arial";
    private static readonly XLColor TealBg = XLColor.FromHtml("#0F766E");
    private static readonly XLColor ZebraBg = XLColor.FromHtml("#F8FAFC");
    private static readonly XLColor BorderClr = XLColor.FromHtml("#CBD5E1");

    static PromoExportService()
    {
        QuestPDF.Settings.License = LicenseType.Community;
    }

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
            ("Từ ngày", 14),
            ("Đến ngày", 14),
            ("Trạng thái", 14),
            ("Số hạng giải", 14),
            ("Tổng suất giải", 14),
            ("Đã phát", 12),
            ("Ngân sách trần", 18),
            ("Mô tả", 40)
        };
        WriteHeaderRow(wsCamp, campHeaders);

        for (var i = 0; i < campaigns.Count; i++)
        {
            var r = i + 2;
            var c = campaigns[i];
            wsCamp.Cell(r, 1).Value = c.Id;
            wsCamp.Cell(r, 2).Value = c.Code;
            wsCamp.Cell(r, 3).Value = c.Name;
            wsCamp.Cell(r, 4).Value = c.FromDate.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
            wsCamp.Cell(r, 5).Value = c.ToDate.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
            wsCamp.Cell(r, 6).Value = Ui.Camp(c.Status).text;
            wsCamp.Cell(r, 7).Value = c.Prizes.Count;
            wsCamp.Cell(r, 8).Value = c.Prizes.Sum(p => p.Quantity);
            wsCamp.Cell(r, 9).Value = c.Prizes.Sum(p => p.Awarded);
            wsCamp.Cell(r, 10).Value = (double)c.BudgetCap;
            wsCamp.Cell(r, 10).Style.NumberFormat.Format = "#,##0";
            wsCamp.Cell(r, 11).Value = c.Description ?? "";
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
            wsVoucher.Cell(r, 6).Value = Ui.Voucher(v.Status).text;
            wsVoucher.Cell(r, 7).Value = v.RedeemedBy ?? "";
            wsVoucher.Cell(r, 8).Value = v.RedeemedPhone ?? "";
            wsVoucher.Cell(r, 9).Value = v.RedeemedAt.HasValue ? v.RedeemedAt.Value.ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture) : "—";
            wsVoucher.Cell(r, 10).Value = v.ExpiresAt.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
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
        var campaigns = await db.Campaigns.AsNoTracking().Include(c => c.Prizes).OrderByDescending(c => c.Id).ToListAsync(ct);
        var entries = await db.Entries.AsNoTracking().Include(e => e.Prize).ToListAsync(ct);
        var vouchers = await db.Vouchers.AsNoTracking().Include(v => v.Campaign).OrderByDescending(v => v.Id).Take(200).ToListAsync(ct);

        var totalPlays = entries.Count;
        var totalWins = entries.Count(e => e.Result == PlayResult.Win);
        var prizeValue = entries.Where(e => e.Result == PlayResult.Win && e.Prize != null).Sum(e => e.Prize!.Value);
        var redeemedVouchers = vouchers.Where(v => v.Status == VoucherStatus.Redeemed).ToList();
        var redeemedValue = redeemedVouchers.Sum(v => v.DiscountValue);

        var doc = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4.Landscape());
                page.Margin(22);
                page.DefaultTextStyle(x => x.FontFamily(PdfFont).FontSize(8.5f).FontColor(Color.FromHex("#0F172A")));

                page.Header().Element(c => BuildPdfHeader(c, "BÁO CÁO CHIẾN DỊCH KHUYẾN MÃI & ĐỔI VOUCHER", "MiniPromo · Tổng hợp hiệu suất chiến dịch, quay thưởng & sử dụng mã Voucher"));

                page.Content().PaddingTop(10).Column(col =>
                {
                    col.Spacing(10);

                    col.Item().Row(row =>
                    {
                        row.Spacing(8);
                        KpiBox(row.RelativeItem(), "Chiến dịch KM", $"{campaigns.Count} ({campaigns.Count(x => x.IsLiveNow)} LIVE)", "#0F766E");
                        KpiBox(row.RelativeItem(), "Lượt chơi / Trúng", $"{totalPlays:N0} / {totalWins:N0}", "#0284C7");
                        KpiBox(row.RelativeItem(), "Giá trị giải thưởng", FmtMoney(prizeValue), "#B45309");
                        KpiBox(row.RelativeItem(), "Voucher đã đổi", $"{redeemedVouchers.Count} / {vouchers.Count}", "#059669");
                        KpiBox(row.RelativeItem(), "Giá trị Voucher đã đổi", FmtMoney(redeemedValue), "#0F766E");
                    });

                    col.Item().Text("1. Tổng hợp Chiến dịch Khuyến mãi").Bold().FontSize(10).FontColor(Color.FromHex("#0F766E"));

                    col.Item().Table(table =>
                    {
                        table.ColumnsDefinition(cols =>
                        {
                            cols.ConstantColumn(75);
                            cols.RelativeColumn(2.0f);
                            cols.ConstantColumn(115);
                            cols.ConstantColumn(68);
                            cols.ConstantColumn(65);
                            cols.ConstantColumn(65);
                            cols.ConstantColumn(95);
                        });

                        table.Header(h =>
                        {
                            foreach (var hdr in new[] { "Mã CD", "Tên chiến dịch", "Thời gian", "Trạng thái", "Lượt chơi", "Trúng / Suất", "Giá trị trao" })
                            {
                                h.Cell().Background(Color.FromHex("#0F766E")).Padding(5)
                                    .Text(hdr).FontColor(Colors.White).Bold().FontSize(8);
                            }
                        });

                        for (var i = 0; i < campaigns.Count; i++)
                        {
                            var c = campaigns[i];
                            var cEntries = entries.Where(e => e.CampaignId == c.Id).ToList();
                            var cWins = cEntries.Count(e => e.Result == PlayResult.Win);
                            var cVal = cEntries.Where(e => e.Result == PlayResult.Win && e.Prize != null).Sum(e => e.Prize!.Value);
                            var bg = i % 2 == 1 ? Color.FromHex("#F8FAFC") : Colors.White;
                            var cells = new[]
                            {
                                c.Code,
                                c.Name,
                                $"{c.FromDate:dd/MM/yyyy} - {c.ToDate:dd/MM/yyyy}",
                                Ui.Camp(c.Status).text,
                                cEntries.Count.ToString("N0", CultureInfo.InvariantCulture),
                                $"{cWins} / {c.Prizes.Sum(p => p.Quantity)}",
                                FmtMoney(cVal)
                            };
                            foreach (var val in cells)
                            {
                                table.Cell().Background(bg).BorderBottom(0.5f).BorderColor(Color.FromHex("#E2E8F0")).Padding(4).Text(val).FontSize(8);
                            }
                        }
                    });

                    col.Item().Text("2. Giao dịch Đổi Voucher gần đây").Bold().FontSize(10).FontColor(Color.FromHex("#0F766E"));

                    col.Item().Table(table =>
                    {
                        table.ColumnsDefinition(cols =>
                        {
                            cols.ConstantColumn(105);
                            cols.RelativeColumn(1.6f);
                            cols.ConstantColumn(80);
                            cols.ConstantColumn(75);
                            cols.RelativeColumn(1.2f);
                            cols.ConstantColumn(88);
                        });

                        table.Header(h =>
                        {
                            foreach (var hdr in new[] { "Mã Voucher", "Chiến dịch", "Mệnh giá", "Trạng thái", "Khách hàng", "Thời điểm đổi" })
                            {
                                h.Cell().Background(Color.FromHex("#0F766E")).Padding(5)
                                    .Text(hdr).FontColor(Colors.White).Bold().FontSize(8);
                            }
                        });

                        var topVouchers = vouchers.Take(60).ToList();
                        if (topVouchers.Count == 0)
                        {
                            table.Cell().ColumnSpan(6).Padding(10).AlignCenter().Text("Chưa có dữ liệu Voucher.").Italic().FontColor(Color.FromHex("#64748B"));
                        }

                        for (var i = 0; i < topVouchers.Count; i++)
                        {
                            var v = topVouchers[i];
                            var bg = i % 2 == 1 ? Color.FromHex("#F8FAFC") : Colors.White;
                            var cust = string.IsNullOrWhiteSpace(v.RedeemedBy) ? "—" : $"{v.RedeemedBy} ({v.RedeemedPhone})";
                            var cells = new[]
                            {
                                v.Code,
                                v.Campaign?.Name ?? "—",
                                FmtMoney(v.DiscountValue),
                                Ui.Voucher(v.Status).text,
                                cust,
                                v.RedeemedAt.HasValue ? v.RedeemedAt.Value.ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture) : "—"
                            };
                            foreach (var val in cells)
                            {
                                table.Cell().Background(bg).BorderBottom(0.5f).BorderColor(Color.FromHex("#E2E8F0")).Padding(4).Text(val).FontSize(8);
                            }
                        }
                    });
                });

                page.Footer().Element(BuildPdfFooter);
            });
        });

        return doc.GeneratePdf();
    }

    public async Task<byte[]?> ExportCampaignReportPdfAsync(int campaignId, CancellationToken ct = default)
    {
        var c = await db.Campaigns.AsNoTracking().Include(x => x.Prizes).FirstOrDefaultAsync(x => x.Id == campaignId, ct);
        if (c == null) return null;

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
        var voucherRedeemedValue = voucherRedeemed.Sum(v => v.DiscountValue);

        var doc = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(24);
                page.DefaultTextStyle(x => x.FontFamily(PdfFont).FontSize(9).FontColor(Color.FromHex("#0F172A")));

                page.Header().Element(h => BuildPdfHeader(h, "PHIẾU QUYẾT TOÁN CHIẾN DỊCH KHUYẾN MÃI", $"Mã chiến dịch: {c.Code} · {c.Name}"));

                page.Content().PaddingTop(12).Column(col =>
                {
                    col.Spacing(10);

                    col.Item().Border(0.75f).BorderColor(Color.FromHex("#CBD5E1")).Background(Color.FromHex("#F8FAFC")).Padding(10).Column(info =>
                    {
                        info.Spacing(4);
                        info.Item().Text(t => { t.Span("Tên chiến dịch: ").Bold(); t.Span(c.Name); });
                        info.Item().Text(t => { t.Span("Thời gian áp dụng: ").Bold(); t.Span($"{c.FromDate:dd/MM/yyyy} → {c.ToDate:dd/MM/yyyy}   |   Trạng thái: {Ui.Camp(c.Status).text}"); });
                        info.Item().Text(t => { t.Span("Ngân sách trần: ").Bold(); t.Span(c.BudgetCap > 0 ? FmtMoney(c.BudgetCap) : "Không giới hạn"); t.Span("   |   Trọng số không trúng: ").Bold(); t.Span(c.LoseWeight.ToString(CultureInfo.InvariantCulture)); });
                        if (!string.IsNullOrWhiteSpace(c.Description))
                            info.Item().Text(t => { t.Span("Mô tả: ").Bold(); t.Span(c.Description); });
                    });

                    col.Item().Row(row =>
                    {
                        row.Spacing(8);
                        KpiBox(row.RelativeItem(), "Lượt tham gia", totalPlays.ToString("N0", CultureInfo.InvariantCulture), "#0F766E");
                        KpiBox(row.RelativeItem(), "Lượt trúng giải", totalWins.ToString("N0", CultureInfo.InvariantCulture), "#0284C7");
                        KpiBox(row.RelativeItem(), "Tổng giải đã trao", FmtMoney(prizeValue), "#B45309");
                        KpiBox(row.RelativeItem(), "Voucher đã đổi", $"{voucherRedeemed.Count}/{vouchers.Count} ({FmtMoney(voucherRedeemedValue)})", "#059669");
                    });

                    col.Item().Text("1. Cơ cấu Giải thưởng & Tình trạng phát thưởng").Bold().FontSize(10).FontColor(Color.FromHex("#0F766E"));

                    col.Item().Table(table =>
                    {
                        table.ColumnsDefinition(cols =>
                        {
                            cols.ConstantColumn(75);
                            cols.RelativeColumn(2f);
                            cols.ConstantColumn(85);
                            cols.ConstantColumn(60);
                            cols.ConstantColumn(60);
                            cols.ConstantColumn(85);
                        });

                        table.Header(h =>
                        {
                            foreach (var hdr in new[] { "Hạng", "Tên giải thưởng", "Đơn giá", "Tổng suất", "Đã phát", "Thành tiền" })
                            {
                                h.Cell().Background(Color.FromHex("#0F766E")).Padding(5)
                                    .Text(hdr).FontColor(Colors.White).Bold().FontSize(8);
                            }
                        });

                        for (var i = 0; i < c.Prizes.Count; i++)
                        {
                            var p = c.Prizes[i];
                            var bg = i % 2 == 1 ? Color.FromHex("#F8FAFC") : Colors.White;
                            var cells = new[]
                            {
                                p.Tier,
                                p.Name,
                                FmtMoney(p.Value),
                                p.Quantity.ToString(CultureInfo.InvariantCulture),
                                p.Awarded.ToString(CultureInfo.InvariantCulture),
                                FmtMoney(p.Value * p.Awarded)
                            };
                            foreach (var val in cells)
                            {
                                table.Cell().Background(bg).BorderBottom(0.5f).BorderColor(Color.FromHex("#E2E8F0")).Padding(4).Text(val).FontSize(8);
                            }
                        }
                    });

                    col.Item().Text($"2. Danh sách Khách hàng trúng thưởng ({totalWins} lượt)").Bold().FontSize(10).FontColor(Color.FromHex("#0F766E"));

                    var winners = entries.Where(e => e.Result == PlayResult.Win).Take(40).ToList();
                    col.Item().Table(table =>
                    {
                        table.ColumnsDefinition(cols =>
                        {
                            cols.ConstantColumn(90);
                            cols.RelativeColumn(1.4f);
                            cols.ConstantColumn(80);
                            cols.RelativeColumn(1.4f);
                            cols.ConstantColumn(70);
                        });

                        table.Header(h =>
                        {
                            foreach (var hdr in new[] { "Mã tem/QR", "Khách hàng", "SĐT", "Giải thưởng", "Trao thưởng" })
                            {
                                h.Cell().Background(Color.FromHex("#0F766E")).Padding(5)
                                    .Text(hdr).FontColor(Colors.White).Bold().FontSize(8);
                            }
                        });

                        if (winners.Count == 0)
                        {
                            table.Cell().ColumnSpan(5).Padding(10).AlignCenter().Text("Chưa có lượt trúng thưởng.").Italic().FontColor(Color.FromHex("#64748B"));
                        }

                        for (var i = 0; i < winners.Count; i++)
                        {
                            var w = winners[i];
                            var bg = i % 2 == 1 ? Color.FromHex("#F8FAFC") : Colors.White;
                            foreach (var val in new[] { w.Code, w.CustomerName ?? "Khách vãng lai", w.Phone ?? "—", w.PrizeName ?? "—", Ui.Claim(w.Claim).text })
                            {
                                table.Cell().Background(bg).BorderBottom(0.5f).BorderColor(Color.FromHex("#E2E8F0")).Padding(4).Text(val).FontSize(8);
                            }
                        }
                    });

                    col.Item().PaddingTop(14).Row(sign =>
                    {
                        sign.RelativeItem().AlignCenter().Column(s =>
                        {
                            s.Item().AlignCenter().Text("NGƯỜI LẬP PHIẾU").Bold().FontSize(8.5f);
                            s.Item().PaddingTop(26).AlignCenter().Text("(Ký, ghi rõ họ tên)").FontSize(7.5f).FontColor(Color.FromHex("#64748B"));
                        });
                        sign.RelativeItem().AlignCenter().Column(s =>
                        {
                            s.Item().AlignCenter().Text("KẾ TOÁN ĐỐI SOÁT").Bold().FontSize(8.5f);
                            s.Item().PaddingTop(26).AlignCenter().Text("(Ký, ghi rõ họ tên)").FontSize(7.5f).FontColor(Color.FromHex("#64748B"));
                        });
                        sign.RelativeItem().AlignCenter().Column(s =>
                        {
                            s.Item().AlignCenter().Text("PHÊ DUYỆT QUYẾT TOÁN").Bold().FontSize(8.5f);
                            s.Item().PaddingTop(26).AlignCenter().Text("(Ký, đóng dấu)").FontSize(7.5f).FontColor(Color.FromHex("#64748B"));
                        });
                    });
                });

                page.Footer().Element(BuildPdfFooter);
            });
        });

        return doc.GeneratePdf();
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
            {
                SetCellValue(ws.Cell(r, c + 1), GetCellValue(rows[i], cols[c].Key));
            }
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

        var doc = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(landscape ? PageSizes.A4.Landscape() : PageSizes.A4);
                page.Margin(22);
                page.DefaultTextStyle(x => x.FontFamily(PdfFont).FontSize(8.5f).FontColor(Color.FromHex("#0F172A")));

                page.Header().Element(c => BuildPdfHeader(c, title, subtitle));

                page.Content().PaddingTop(10).Table(table =>
                {
                    table.ColumnsDefinition(def =>
                    {
                        foreach (var col in cols) def.RelativeColumn(Math.Clamp(col.Width, 8, 50));
                    });

                    table.Header(h =>
                    {
                        foreach (var col in cols)
                        {
                            var txt = h.Cell().Background(Color.FromHex("#0F766E")).Padding(5).Text(col.Header).FontColor(Colors.White).Bold().FontSize(8);
                            if (string.Equals(col.Align, "right", StringComparison.OrdinalIgnoreCase)) txt.AlignRight();
                        }
                    });

                    if (rows.Count == 0)
                    {
                        table.Cell().ColumnSpan((uint)Math.Max(1, cols.Count)).Padding(14).AlignCenter()
                            .Text("Không có dữ liệu để xuất.").Italic().FontColor(Color.FromHex("#64748B"));
                    }

                    for (var i = 0; i < rows.Count; i++)
                    {
                        var bg = i % 2 == 1 ? Color.FromHex("#F8FAFC") : Colors.White;
                        for (var c = 0; c < cols.Count; c++)
                        {
                            var val = FormatVal(GetCellValue(rows[i], cols[c].Key));
                            var txt = table.Cell().Background(bg).BorderBottom(0.5f).BorderColor(Color.FromHex("#E2E8F0")).Padding(4).Text(Truncate(val, 140)).FontSize(8);
                            if (string.Equals(cols[c].Align, "right", StringComparison.OrdinalIgnoreCase)) txt.AlignRight();
                        }
                    }
                });

                page.Footer().Element(BuildPdfFooter);
            });
        });

        return doc.GeneratePdf();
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
            cell.Style.Fill.BackgroundColor = TealBg;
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

    private static void BuildPdfHeader(IContainer container, string title, string subtitle)
    {
        container.Background(Color.FromHex("#0F766E")).Padding(10).Row(r =>
        {
            r.RelativeItem().Column(left =>
            {
                left.Item().Text(title).FontColor(Colors.White).Bold().FontSize(13);
                left.Item().PaddingTop(2).Text(subtitle).FontColor(Color.FromHex("#CCFBF1")).FontSize(8.5f);
            });
            r.ConstantItem(150).AlignRight().AlignMiddle().Column(right =>
            {
                right.Item().AlignRight().Text("MiniPromo Engine").FontColor(Colors.White).Bold().FontSize(9);
                right.Item().AlignRight().Text($"Xuất lúc: {DateTime.Now:dd/MM/yyyy HH:mm}").FontColor(Color.FromHex("#CCFBF1")).FontSize(7.5f);
            });
        });
    }

    private static void BuildPdfFooter(IContainer container)
    {
        container.PaddingTop(6).BorderTop(0.5f).BorderColor(Color.FromHex("#CBD5E1")).Row(row =>
        {
            row.RelativeItem().Text($"MiniPromo · Báo cáo khuyến mãi & voucher ({DateTime.Now:dd/MM/yyyy HH:mm:ss})").FontSize(7.5f).FontColor(Color.FromHex("#64748B"));
            row.ConstantItem(90).AlignRight().Text(t =>
            {
                t.DefaultTextStyle(s => s.FontSize(7.5f).FontColor(Color.FromHex("#64748B")));
                t.Span("Trang ");
                t.CurrentPageNumber();
                t.Span(" / ");
                t.TotalPages();
            });
        });
    }

    private static void KpiBox(IContainer container, string label, string value, string accentHex)
    {
        container.Border(0.75f).BorderColor(Color.FromHex("#CBD5E1")).Background(Color.FromHex("#FFFFFF")).Padding(7).Column(c =>
        {
            c.Item().Text(label).FontSize(7.5f).FontColor(Color.FromHex("#64748B"));
            c.Item().PaddingTop(2).Text(value).FontSize(12).Bold().FontColor(Color.FromHex(accentHex));
        });
    }

    private static List<ExportColumnDto> ResolveColumns(TableExportRequest req)
    {
        if (req.Columns is { Count: > 0 }) return req.Columns;
        var first = req.Rows?.FirstOrDefault();
        if (first is null || first.Count == 0) return [new ExportColumnDto("Dữ liệu", "value", 25)];
        return first.Keys.Select(k => new ExportColumnDto(k, k, 22)).ToList();
    }

    private static object? GetCellValue(Dictionary<string, object?> row, string key)
    {
        if (row.TryGetValue(key, out var val)) return val;
        foreach (var kv in row)
            if (string.Equals(kv.Key, key, StringComparison.OrdinalIgnoreCase)) return kv.Value;
        return null;
    }

    private static void SetCellValue(IXLCell cell, object? raw)
    {
        if (raw is null) { cell.Value = ""; return; }
        if (raw is System.Text.Json.JsonElement je)
        {
            switch (je.ValueKind)
            {
                case System.Text.Json.JsonValueKind.Number when je.TryGetDouble(out var d): cell.Value = d; return;
                case System.Text.Json.JsonValueKind.True: cell.Value = "Có"; return;
                case System.Text.Json.JsonValueKind.False: cell.Value = "Không"; return;
                case System.Text.Json.JsonValueKind.Null:
                case System.Text.Json.JsonValueKind.Undefined: cell.Value = ""; return;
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
        if (raw is System.Text.Json.JsonElement je)
        {
            return je.ValueKind switch
            {
                System.Text.Json.JsonValueKind.Null or System.Text.Json.JsonValueKind.Undefined => "—",
                System.Text.Json.JsonValueKind.True => "Có",
                System.Text.Json.JsonValueKind.False => "Không",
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
