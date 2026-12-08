using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using MiniPromo.Data;
using MiniPromo.Models;
using VinaCore.Core.Copilot;

namespace MiniPromo.Services;

internal static partial class PromoCopilotHelper
{
    public static IServiceScope CreateTenantScope(IServiceScopeFactory scopeFactory, CopilotActorContext actor)
    {
        var scope = scopeFactory.CreateScope();
        var tenant = scope.ServiceProvider.GetRequiredService<ITenantContext>();
        if (Guid.TryParse(actor.TenantId, out var tid) && tid != Guid.Empty)
        {
            tenant.OrgId = tid;
        }
        return scope;
    }

    public static string? ExtractStringArg(IReadOnlyDictionary<string, object?> args, params string[] keys)
    {
        foreach (var k in keys)
        {
            if (args.TryGetValue(k, out var val) && val is not null)
            {
                var s = val.ToString()?.Trim();
                if (!string.IsNullOrWhiteSpace(s)) return s;
            }
        }
        return null;
    }

    public static decimal ExtractMoneyVnd(IReadOnlyDictionary<string, object?> args, decimal fallback, params string[] keys)
    {
        foreach (var k in keys)
        {
            if (args.TryGetValue(k, out var raw) && raw is not null)
            {
                if (raw is decimal dc && dc > 0) return dc;
                if (raw is long l && l > 0) return l;
                if (raw is int i && i > 0) return i;
                var parsed = ParseVietnameseMoney(raw.ToString());
                if (parsed > 0) return parsed;
            }
        }
        var fromQuery = ParseVietnameseMoney(ExtractStringArg(args, "query"));
        return fromQuery > 0 ? fromQuery : fallback;
    }

    private static decimal ParseVietnameseMoney(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return 0m;

        var mil = MillionRegex().Match(text);
        if (mil.Success && decimal.TryParse(mil.Groups[1].Value.Replace(',', '.'), NumberStyles.Number, CultureInfo.InvariantCulture, out var mv) && mv > 0)
            return Math.Round(mv * 1_000_000m, 0);

        var thou = ThousandRegex().Match(text);
        if (thou.Success && decimal.TryParse(thou.Groups[1].Value.Replace(',', '.'), NumberStyles.Number, CultureInfo.InvariantCulture, out var kv) && kv > 0)
            return Math.Round(kv * 1_000m, 0);

        var fmt = FormattedVndRegex().Match(text);
        if (fmt.Success)
        {
            var digits = new string(fmt.Value.Where(char.IsDigit).ToArray());
            if (decimal.TryParse(digits, out var dv) && dv >= 1_000m) return dv;
        }

        foreach (Match m in PlainDigitsRegex().Matches(text))
        {
            if (decimal.TryParse(m.Value, out var pv) && pv >= 10_000m) return pv;
        }
        return 0m;
    }

    public static List<string> ExtractVoucherCodes(IReadOnlyDictionary<string, object?> args)
    {
        var list = new List<string>();
        var explicitCodes = ExtractStringArg(args, "voucherCodes", "voucherCode", "code");
        if (!string.IsNullOrWhiteSpace(explicitCodes))
        {
            list.AddRange(explicitCodes.Split([',', ';', ' '], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(x => x.ToUpperInvariant()));
        }
        var query = (ExtractStringArg(args, "query") ?? string.Empty).ToUpperInvariant();
        foreach (Match m in VoucherRegex().Matches(query))
        {
            if (!list.Contains(m.Value, StringComparer.OrdinalIgnoreCase))
                list.Add(m.Value);
        }
        return list;
    }

    public static string ExtractChannel(IReadOnlyDictionary<string, object?> args, string fallback = "TikTok Shop")
    {
        var exp = ExtractStringArg(args, "channel");
        if (!string.IsNullOrWhiteSpace(exp)) return exp;
        var norm = VinaVietnameseIntentRouter.Normalize(ExtractStringArg(args, "query") ?? string.Empty);
        if (norm.Contains("tiktok")) return "TikTok Shop";
        if (norm.Contains("shopee")) return "Shopee Mall";
        if (norm.Contains("vietqr")) return "VietQR POS";
        if (norm.Contains("zalo")) return "Zalo OA";
        if (norm.Contains("showroom")) return "Showroom";
        if (norm.Contains("b2b")) return "B2B";
        return fallback;
    }

    [GeneratedRegex(@"(\d+(?:[.,]\d+)?)\s*(?:triệu|trieu|tr)(?!\w)", RegexOptions.IgnoreCase)]
    private static partial Regex MillionRegex();

    [GeneratedRegex(@"(\d+(?:[.,]\d+)?)\s*(?:nghìn|nghin|k)(?!\w)", RegexOptions.IgnoreCase)]
    private static partial Regex ThousandRegex();

    [GeneratedRegex(@"\b\d{1,3}(?:[.,]\d{3}){1,4}(?![.,\d])")]
    private static partial Regex FormattedVndRegex();

    [GeneratedRegex(@"\b\d{5,12}(?!\d)")]
    private static partial Regex PlainDigitsRegex();

    [GeneratedRegex(@"\b(?:TET-VCH|TT12-VCH|VQR15|SVC-VCH|B2B-VCH|VIP-SR|ZLO-VCH|SPM-VCH|XAK-VCH)-[A-Z0-9-]{2,12}\b")]
    private static partial Regex VoucherRegex();
}

public sealed class EvaluateCartPromosTool(IServiceScopeFactory scopeFactory) : IVinaCopilotTool
{
    public string Name => "evaluate_cart_promos";
    public string DisplayName => "Đánh giá Xếp chồng Khuyến mãi & Giỏ hàng (NĐ 81)";
    public string Description => "Tính toán tự động kết hợp Promotion Rules, Ma trận Stacking và Voucher cho giỏ hàng theo trần giảm giá NĐ 81/2018 (50%) hoặc KM tập trung.";
    public CopilotAccessMode AccessMode => CopilotAccessMode.ReadOnly;
    public IReadOnlyList<string> AllowedRoles => ["Admin", "Trade Marketing", "TradeMarketing", "Brand Mgr", "BrandMgr", "BrandManager", "Sales", "User", "Guest"];
    public IReadOnlyList<VinaCopilotParameter> Parameters =>
    [
        new("orderAmount", "number", "Tổng giá trị đơn hàng VND (mặc định 2.000.000đ)", false),
        new("voucherCodes", "string", "Danh sách mã voucher (cách nhau dấu phẩy)", false),
        new("customerTier", "string", "Hạng khách hàng (VIP, B2B, ALL)", false),
        new("totalQty", "integer", "Tổng số lượng sản phẩm", false)
    ];
    public IReadOnlyList<string> VietnameseKeywords =>
        ["gio hang", "xep chong", "evaluate cart", "tinh khuyen mai", "ap ma", "stacking", "ma voucher", "don hang", "nd81 50%"];

    public async Task<CopilotToolResult> ExecuteAsync(IReadOnlyDictionary<string, object?> arguments, CopilotActorContext actor, CancellationToken ct = default)
    {
        using var scope = PromoCopilotHelper.CreateTenantScope(scopeFactory, actor);
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var orderAmt = PromoCopilotHelper.ExtractMoneyVnd(arguments, 2_000_000m, "orderAmount", "amount");
        var query = PromoCopilotHelper.ExtractStringArg(arguments, "query") ?? string.Empty;
        var norm = VinaVietnameseIntentRouter.Normalize(query);
        var isConcentrated = norm.Contains("tap trung") || norm.Contains("100%");
        var customerTier = PromoCopilotHelper.ExtractStringArg(arguments, "customerTier")
            ?? (norm.Contains("b2b") ? "B2B" : "VIP");
        var totalQty = arguments.TryGetValue("totalQty", out var qRaw) && int.TryParse(qRaw?.ToString(), out var qVal) && qVal > 0 ? qVal : 1;

        var codes = PromoCopilotHelper.ExtractVoucherCodes(arguments);
        if (codes.Count == 0)
        {
            codes = await db.Vouchers.AsNoTracking()
                .Where(v => v.Status == VoucherStatus.Unused && v.MinOrderAmount <= orderAmt)
                .OrderByDescending(v => v.IsStackable)
                .Take(2)
                .Select(v => v.Code)
                .ToListAsync(ct);
        }

        var vouchers = await db.Vouchers.AsNoTracking().Include(v => v.Campaign).Where(v => codes.Contains(v.Code)).ToListAsync(ct);
        var rules = await db.PromotionRules.AsNoTracking().Where(r => r.IsActive).ToListAsync(ct);
        var matrices = await db.StackingMatrices.AsNoTracking().Where(m => m.IsActive).ToListAsync(ct);

        var capPct = isConcentrated ? 100m : 50m;
        var capLimitVnd = Math.Round(orderAmt * capPct / 100m, 0);

        var candidates = new List<(string Code, string Name, string Group, bool Stackable, int Priority, decimal Discount, string Source)>();
        var rows = new List<IReadOnlyList<string>>();

        foreach (var rule in rules.OrderByDescending(r => r.Priority))
        {
            if (orderAmt < rule.MinOrderAmount || totalQty < rule.MinQty)
                continue;
            if (!string.IsNullOrWhiteSpace(rule.TargetTier) && !string.Equals(rule.TargetTier, customerTier, StringComparison.OrdinalIgnoreCase) && customerTier != "ALL")
                continue;

            var disc = rule.DiscountType == VoucherDiscountType.Percent && rule.DiscountPercent > 0
                ? Math.Round(orderAmt * rule.DiscountPercent / 100m, 0)
                : rule.DiscountValue;
            if (rule.MaxDiscountAmount > 0) disc = Math.Min(disc, rule.MaxDiscountAmount);
            candidates.Add((rule.RuleCode, rule.RuleName, rule.StackingGroup, rule.StackingPolicy == "Stackable", rule.Priority, disc, "Rule"));
        }

        foreach (var v in vouchers)
        {
            if (v.Status != VoucherStatus.Unused || orderAmt < v.MinOrderAmount || DateTime.Today > v.ExpiresAt.Date)
            {
                rows.Add(new[] { v.Code, v.Campaign?.Name ?? "Voucher", v.StackingGroup, "0 đ", "Không áp dụng", "Chưa đạt ĐK hoặc đã dùng" });
                continue;
            }
            var disc = v.DiscountType == VoucherDiscountType.Percent && v.DiscountPercent > 0
                ? Math.Round(orderAmt * v.DiscountPercent / 100m, 0)
                : v.DiscountValue;
            if (v.MaxDiscountAmount > 0) disc = Math.Min(disc, v.MaxDiscountAmount);
            candidates.Add((v.Code, v.Campaign?.Name ?? "Voucher", v.StackingGroup, v.IsStackable, 80, disc, "Voucher"));
        }

        var ordered = candidates.OrderByDescending(c => c.Discount).ThenByDescending(c => c.Priority).ToList();
        var appliedGroups = new List<string>();
        bool hasExclusive = false;
        decimal totalDisc = 0m;
        int appliedCount = 0;

        foreach (var cand in ordered)
        {
            var blocked = matrices.FirstOrDefault(m =>
                m.Compatibility == "Blocked" &&
                ((m.PrimaryGroup == cand.Group && appliedGroups.Contains(m.SecondaryGroup)) ||
                 (m.SecondaryGroup == cand.Group && appliedGroups.Contains(m.PrimaryGroup))));
            if (blocked != null)
            {
                rows.Add(new[] { cand.Code, cand.Name, cand.Group, $"{cand.Discount:N0} đ", "Bị chặn Matrix", blocked.Reason });
                continue;
            }
            if ((!cand.Stackable && appliedGroups.Count > 0) || hasExclusive)
            {
                rows.Add(new[] { cand.Code, cand.Name, cand.Group, $"{cand.Discount:N0} đ", "Loại trừ Exclusive", "Không cộng dồn ưu đãi độc quyền" });
                continue;
            }

            var remainingCap = Math.Max(0, capLimitVnd - totalDisc);
            var take = Math.Min(remainingCap, cand.Discount);
            if (take <= 0)
            {
                rows.Add(new[] { cand.Code, cand.Name, cand.Group, "0 đ", $"Chạm trần {capPct:0}%", "Giới hạn NĐ 81/2018" });
                continue;
            }

            totalDisc += take;
            appliedCount++;
            appliedGroups.Add(cand.Group);
            if (!cand.Stackable) hasExclusive = true;
            rows.Add(new[] { cand.Code, cand.Name, cand.Group, $"{take:N0} đ", "Áp dụng", $"{cand.Source} · Ưu tiên {cand.Priority}" });
        }

        var finalAmt = Math.Max(0m, orderAmt - totalDisc);
        var effPct = orderAmt > 0 ? Math.Round(totalDisc / orderAmt * 100m, 1) : 0m;

        return new CopilotToolResult(
            Summary: $"Giỏ hàng **{orderAmt:N0} đ** (Hạng {customerTier} · Trần NĐ 81 **{capPct:0}%**): Áp dụng **{appliedCount} ưu đãi**, giảm **{totalDisc:N0} đ ({effPct:0.0}%)**, khách trả **{finalAmt:N0} đ**.",
            Table: new CopilotTableData(
                Title: "Kết quả Xếp chồng Khuyến mãi & Voucher",
                Columns: ["Mã Rule / Voucher", "Chương trình", "Nhóm Stack", "Giảm giá", "Kết quả", "Ghi chú Stacking"],
                Rows: rows),
            ExportLinks:
            [
                new("Xuất Excel Quy tắc & Stacking (.xlsx)", "xlsx", "/api/v1/rules/export.xlsx"),
                new("In PDF Ma trận Stacking", "pdf", "/api/v1/rules/export.pdf")
            ]);
    }
}

public sealed class CheckBudgetBurnStatusTool(IServiceScopeFactory scopeFactory) : IVinaCopilotTool
{
    public string Name => "check_budget_burn_status";
    public string DisplayName => "Kiểm tra Tiến độ Tiêu thụ Ngân sách (Budget Burn)";
    public string Description => "Theo dõi tỷ lệ giải ngân trần ngân sách (BudgetCap vs BudgetUsed/Reserved), cảnh báo chiến dịch vượt ngưỡng 80% hoặc tự động tạm dừng.";
    public CopilotAccessMode AccessMode => CopilotAccessMode.ReadOnly;
    public IReadOnlyList<string> AllowedRoles => ["Admin", "Trade Marketing", "TradeMarketing", "Brand Mgr", "BrandMgr", "BrandManager", "Finance", "User"];
    public IReadOnlyList<VinaCopilotParameter> Parameters =>
    [
        new("campaignCode", "string", "Mã chiến dịch cần lọc (tùy chọn)", false)
    ];
    public IReadOnlyList<string> VietnameseKeywords =>
        ["ngan sach", "budget", "burn", "tieu thu", "tran ngan sach", "budgetcap", "tham hut", "so cai ngan sach"];

    public async Task<CopilotToolResult> ExecuteAsync(IReadOnlyDictionary<string, object?> arguments, CopilotActorContext actor, CancellationToken ct = default)
    {
        using var scope = PromoCopilotHelper.CreateTenantScope(scopeFactory, actor);
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var filterCode = PromoCopilotHelper.ExtractStringArg(arguments, "campaignCode");

        var campaigns = (await db.Campaigns.AsNoTracking()
            .Include(c => c.Prizes)
            .ToListAsync(ct))
            .OrderByDescending(c => c.BudgetCap)
            .ToList();

        if (!string.IsNullOrWhiteSpace(filterCode))
            campaigns = campaigns.Where(c => c.Code.Contains(filterCode, StringComparison.OrdinalIgnoreCase)).ToList();

        var vouchers = await db.Vouchers.AsNoTracking()
            .Where(v => v.Status == VoucherStatus.Redeemed)
            .ToListAsync(ct);

        var rows = new List<IReadOnlyList<string>>();
        int hotCount = 0;
        decimal totalCap = 0m, totalBurn = 0m;

        foreach (var c in campaigns.Take(12))
        {
            var prizeCost = c.Prizes.Sum(p => p.Value * p.Awarded);
            var voucherCost = vouchers.Where(v => v.CampaignId == c.Id).Sum(v => v.ActualDiscountApplied ?? v.DiscountValue);
            var burn = Math.Max(c.BudgetUsed, prizeCost + voucherCost);
            var cap = c.BudgetCap;
            var pct = cap > 0 ? Math.Round(burn / cap * 100m, 1) : 0m;
            var rem = cap > 0 ? Math.Max(0m, cap - burn) : 0m;
            var alert = c.Status == CampaignStatus.Paused ? "TẠM DỪNG (100% Cap)"
                : pct >= 80m ? "CẢNH BÁO >=80%"
                : "Bình thường";
            if (pct >= 80m || c.Status == CampaignStatus.Paused) hotCount++;

            totalCap += cap;
            totalBurn += burn;
            rows.Add(new[]
            {
                c.Code,
                c.Name,
                c.Status.ToString(),
                cap.ToString("N0") + " đ",
                burn.ToString("N0") + " đ",
                $"{pct:0.0}%",
                $"{rem:N0} đ",
                alert
            });
        }

        var overallPct = totalCap > 0 ? Math.Round(totalBurn / totalCap * 100m, 1) : 0m;
        return new CopilotToolResult(
            Summary: $"Theo dõi **{rows.Count} chiến dịch**: Tổng trần **{totalCap:N0} đ**, đã tiêu thụ **{totalBurn:N0} đ ({overallPct:0.0}%)** — có **{hotCount} chiến dịch** chạm ngưỡng cảnh báo (>=80% hoặc Paused).",
            Table: new CopilotTableData(
                Title: "Tiến độ Tiêu thụ Ngân sách Chiến dịch",
                Columns: ["Mã CD", "Tên chiến dịch", "Trạng thái", "Budget Cap", "Đã tiêu thụ", "Burn %", "Còn lại", "Cảnh báo"],
                Rows: rows),
            ExportLinks:
            [
                new("Xuất Excel Sổ cái Ngân sách (.xlsx)", "xlsx", "/api/v1/budget-ledgers/export.xlsx"),
                new("In PDF Báo cáo Ngân sách", "pdf", "/api/v1/budget-ledgers/export.pdf"),
                new("In PDF Báo cáo ROI BI", "pdf", "/api/v1/export/bi.pdf")
            ]);
    }
}

public sealed class ListDecree81FilingsTool(IServiceScopeFactory scopeFactory) : IVinaCopilotTool
{
    public string Name => "list_decree81_filings";
    public string DisplayName => "Danh sách Hồ sơ Thông báo Sở Công Thương (NĐ 81/2018)";
    public string Description => "Tra cứu tình trạng đăng ký/thông báo Sở Công Thương & Bộ Công Thương, hạn nộp 50% giải thưởng vô thừa nhận và mức giảm giá tối đa NĐ 81.";
    public CopilotAccessMode AccessMode => CopilotAccessMode.ReadOnly;
    public IReadOnlyList<string> AllowedRoles => ["Admin", "Trade Marketing", "TradeMarketing", "Brand Mgr", "BrandMgr", "BrandManager", "Legal", "Compliance", "User"];
    public IReadOnlyList<VinaCopilotParameter> Parameters =>
    [
        new("status", "string", "Lọc trạng thái (ApprovedGov, Submitted, Draft, Settled)", false)
    ];
    public IReadOnlyList<string> VietnameseKeywords =>
        ["so cong thuong", "nghi dinh 81", "nd 81", "nd81", "ho so phap ly", "filing", "nop nsnn", "bo cong thuong", "bao cao ket qua"];

    public async Task<CopilotToolResult> ExecuteAsync(IReadOnlyDictionary<string, object?> arguments, CopilotActorContext actor, CancellationToken ct = default)
    {
        using var scope = PromoCopilotHelper.CreateTenantScope(scopeFactory, actor);
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var statusFilter = PromoCopilotHelper.ExtractStringArg(arguments, "status");

        var filings = await db.TradeDeptFilings.AsNoTracking()
            .OrderByDescending(f => f.RegisteredAt)
            .ToListAsync(ct);

        if (!string.IsNullOrWhiteSpace(statusFilter))
            filings = filings.Where(f => f.FilingStatus.Equals(statusFilter, StringComparison.OrdinalIgnoreCase)).ToList();

        var totalDuty = filings.Sum(f => f.StateDutyPayable50Pct);
        var rows = filings.Select(f => (IReadOnlyList<string>)new[]
        {
            f.FilingNo,
            f.CampaignCode,
            f.AuthorityName,
            f.TotalPrizeValue.ToString("N0") + " đ",
            $"{f.MaxDiscountPctApplied:0.#}%" + (f.IsConcentratedProgram ? " (Tập trung NĐ128)" : ""),
            f.StateDutyPayable50Pct.ToString("N0") + " đ",
            f.FilingStatus,
            f.ResultReportDueAt.ToString("dd/MM/yyyy")
        }).ToList();

        return new CopilotToolResult(
            Summary: $"Hiện có **{filings.Count} hồ sơ Sở/Bộ Công Thương** theo NĐ 81/2018 & NĐ 128/2024. Tổng nghĩa vụ nộp NSNN 50% giải không người trúng: **{totalDuty:N0} đ**.",
            Table: new CopilotTableData(
                Title: "Hồ sơ Pháp lý NĐ 81/2018 & NĐ 128/2024",
                Columns: ["Số Văn bản", "Chiến dịch", "Cơ quan Tiếp nhận", "Tổng GT Giải", "Giảm tối đa", "Nộp NSNN 50%", "Trạng thái", "Hạn Báo cáo"],
                Rows: rows),
            ExportLinks:
            [
                new("Xuất Excel Hồ sơ NĐ 81 (.xlsx)", "xlsx", "/api/v1/trade-filings/export.xlsx"),
                new("In PDF Hồ sơ Sở Công Thương", "pdf", "/api/v1/trade-filings/export.pdf")
            ]);
    }
}

public sealed class CreatePromoCampaignDraftTool(IServiceScopeFactory scopeFactory) : IVinaCopilotTool
{
    public string Name => "create_promo_campaign_draft";
    public string DisplayName => "Khởi tạo Nháp Chiến dịch Khuyến mãi";
    public string Description => "Tạo mới chiến dịch khuyến mãi ở trạng thái Nháp (Draft) kèm trần ngân sách BudgetCap và kênh triển khai (luôn có Thẻ Xác Nhận).";
    public CopilotAccessMode AccessMode => CopilotAccessMode.Mutating;
    public IReadOnlyList<string> AllowedRoles => ["Admin", "Trade Marketing", "TradeMarketing", "Brand Mgr", "BrandMgr", "BrandManager"];
    public IReadOnlyList<VinaCopilotParameter> Parameters =>
    [
        new("name", "string", "Tên chiến dịch khuyến mãi", true),
        new("budgetCap", "number", "Trần ngân sách BudgetCap VND", false),
        new("channel", "string", "Kênh triển khai (TikTok Shop, Shopee Mall, Omnichannel...)", false),
        new("code", "string", "Mã chiến dịch (tự sinh nếu bỏ trống)", false)
    ];
    public IReadOnlyList<string> VietnameseKeywords =>
        ["tao chien dich", "chien dich moi", "tao promo", "len chien dich", "mo chien dich", "draft campaign", "create campaign"];

    public async Task<CopilotToolResult> ExecuteAsync(IReadOnlyDictionary<string, object?> arguments, CopilotActorContext actor, CancellationToken ct = default)
    {
        using var scope = PromoCopilotHelper.CreateTenantScope(scopeFactory, actor);
        var svc = scope.ServiceProvider.GetRequiredService<IPromoService>();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var orgId = scope.ServiceProvider.GetRequiredService<ITenantContext>().OrgId;

        var name = PromoCopilotHelper.ExtractStringArg(arguments, "name");
        if (string.IsNullOrWhiteSpace(name))
        {
            var q = PromoCopilotHelper.ExtractStringArg(arguments, "query") ?? "Chiến dịch Khuyến mãi Mới";
            name = q.Length > 72 ? q[..72] : q;
        }
        var channel = PromoCopilotHelper.ExtractChannel(arguments, "TikTok Shop");
        var budgetCap = PromoCopilotHelper.ExtractMoneyVnd(arguments, 50_000_000m, "budgetCap", "budget");
        var code = PromoCopilotHelper.ExtractStringArg(arguments, "code")?.ToUpperInvariant()
            ?? $"KM-{DateTime.Now:MMdd}-{Random.Shared.Next(100, 999)}";

        var (ok, msg, id) = await svc.CreateCampaignAsync(new Campaign
        {
            OrgId = orgId,
            Code = code,
            Name = name,
            Channel = channel,
            FromDate = DateTime.Today,
            ToDate = DateTime.Today.AddDays(30),
            Status = CampaignStatus.Draft,
            ApprovalStatus = ApprovalStatus.None,
            BudgetCap = budgetCap,
            SubmittedBy = string.IsNullOrWhiteSpace(actor.Email) ? actor.UserId : actor.Email,
            Description = $"Khởi tạo qua PromoCopilot ({actor.FullName ?? actor.UserId})"
        });

        if (!ok)
        {
            return new CopilotToolResult($"Không thể tạo chiến dịch nháp: {msg}");
        }

        var created = await db.Campaigns.AsNoTracking().FirstOrDefaultAsync(c => c.Id == id, ct);
        var finalCode = created?.Code ?? code;

        return new CopilotToolResult(
            Summary: $"Đã tạo chiến dịch nháp **{finalCode}** — **{name}** (Kênh **{channel}** · Trần ngân sách **{budgetCap:N0} đ** · Trạng thái **Draft**).",
            EntityCode: finalCode,
            Table: new CopilotTableData(
                Title: $"Chiến dịch Nháp {finalCode}",
                Columns: ["ID", "Mã Chiến dịch", "Tên Chiến dịch", "Kênh", "Budget Cap", "Hiệu lực", "Trạng thái"],
                Rows:
                [
                    [
                        id.ToString(),
                        finalCode,
                        name,
                        channel,
                        budgetCap.ToString("N0") + " đ",
                        $"{DateTime.Today:dd/MM/yy} → {DateTime.Today.AddDays(30):dd/MM/yy}",
                        "Draft"
                    ]
                ]),
            ExportLinks:
            [
                new("Xuất Excel Chiến dịch (.xlsx)", "xlsx", "/api/v1/export/promo.xlsx"),
                new("In PDF Báo cáo Chiến dịch", "pdf", $"/api/v1/export/campaigns/{id}/report.pdf")
            ]);
    }
}
