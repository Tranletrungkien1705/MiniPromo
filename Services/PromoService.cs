using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using MiniPromo.Data;
using MiniPromo.Models;

namespace MiniPromo.Services;

public record PagedResult<T>(List<T> Items, int Page, int PageSize, int TotalCount, int TotalPages);
public record PlayOutcome(bool ok, string msg, bool win, string? prizeName, decimal prizeValue);
public record RedeemOutcome(bool ok, string msg, string? code, decimal discountValue);
public record CampaignStat(Campaign Campaign, int Plays, int Wins, int PrizesTotal, int PrizesLeft, decimal ValueAwarded, decimal VoucherRedeemedValue = 0m);
public record PromoDash(int Campaigns, int Running, int TotalPlays, int TotalWins, decimal ValueAwarded, List<CampaignStat> Top, int PendingApproval = 0, int Paused = 0, int BlockedFraudCount = 0);

public sealed record VoucherBatchRequest(
    int CampaignId,
    string? BatchName,
    int Count,
    string? Prefix,
    VoucherDiscountType DiscountType,
    decimal DiscountValue,
    decimal DiscountPercent,
    decimal MaxDiscountAmount,
    decimal MinOrderAmount,
    bool IsStackable,
    DateTime? ExpiresAt,
    string? CreatedBy = null);

public sealed record CartSimulateRequest(
    decimal OrderAmount,
    List<string>? VoucherCodes,
    string? CustomerPhone = null,
    string? Channel = null);

public sealed record CartVoucherEval(
    string Code,
    string? CampaignCode,
    string? CampaignName,
    bool Eligible,
    bool Applied,
    bool IsStackable,
    VoucherDiscountType DiscountType,
    decimal DiscountValue,
    decimal DiscountPercent,
    decimal MaxDiscountAmount,
    decimal MinOrderAmount,
    decimal DiscountApplied,
    string Reason);

public sealed record CartSimulateResult(
    decimal OrderAmount,
    decimal TotalDiscount,
    decimal FinalAmount,
    decimal DiscountRatePct,
    bool HasConflict,
    List<CartVoucherEval> Evaluations,
    string Summary);

public interface IPromoService
{
    Task<List<Campaign>> CampaignsAsync();
    Task<List<Campaign>> CampaignsAsync(string? q, CampaignStatus? status, string? channel = null);
    Task<Campaign?> GetCampaignAsync(int id);
    Task<Campaign?> GetByCodeAsync(string code);            // xuyên tenant cho trang chơi công khai
    Task<(bool ok, string msg, int id)> CreateCampaignAsync(Campaign c);
    Task<(bool ok, string msg)> UpdateCampaignAsync(int id, Campaign c);
    Task<(bool ok, string msg)> DeleteCampaignAsync(int id);
    Task<(bool ok, string msg)> SetStatusAsync(int id, CampaignStatus status);
    Task<(bool ok, string msg)> SubmitApprovalAsync(int id, string? actor);
    Task<(bool ok, string msg)> ApproveCampaignAsync(int id, string? actor);
    Task<(bool ok, string msg)> RejectCampaignAsync(int id, string? reason);
    Task<(bool ok, string msg)> PauseCampaignAsync(int id, string? reason);
    Task<(bool ok, string msg)> EndCampaignAsync(int id);

    Task<(bool ok, string msg)> AddPrizeAsync(Prize p);
    Task<(bool ok, string msg)> UpdatePrizeAsync(int id, Prize p);
    Task<(bool ok, string msg)> DeletePrizeAsync(int id);

    Task<CampaignStat> StatAsync(int campaignId);
    Task<List<Entry>> EntriesAsync(int? campaignId, PlayResult? result);
    Task<List<Entry>> EntriesAsync(int? campaignId, PlayResult? result, string? q);
    Task<PlayOutcome> PlayAsync(string campaignCode, string playCode, string? name, string? phone);
    Task<PlayOutcome> PlayAsync(string campaignCode, string playCode, string? name, string? phone, string? deviceFingerprint, string? ipAddress, string? channel = null);
    Task<(bool ok, string msg)> SetClaimAsync(int entryId, ClaimStatus status, string? notes = null);

    Task<List<Voucher>> VouchersAsync(int? campaignId, VoucherStatus? status);
    Task<List<Voucher>> VouchersAsync(int? campaignId, VoucherStatus? status, string? q);
    Task<List<VoucherBatch>> VoucherBatchesAsync(int? campaignId = null);
    Task<(bool ok, string msg, int added)> GenerateVouchersAsync(int campaignId, int count, string prefix, decimal discountValue, DateTime? expiresAt);
    Task<(bool ok, string msg, int batchId, int added, List<string> codes)> GenerateVoucherBatchAsync(VoucherBatchRequest req);
    Task<(bool ok, string msg, int id)> CreateVoucherAsync(Voucher v);
    Task<(bool ok, string msg)> UpdateVoucherAsync(int id, Voucher v);
    Task<(bool ok, string msg)> DeleteVoucherAsync(int id);
    Task<(bool ok, string msg)> VoidVoucherAsync(int id, string? reason);
    Task<RedeemOutcome> RedeemVoucherAsync(string campaignCode, string voucherCode, string? customerName, string? phone);
    Task<RedeemOutcome> RedeemVoucherAsync(string campaignCode, string voucherCode, string? customerName, string? phone, decimal orderAmount, string? orderRef);
    Task<CartSimulateResult> SimulateCartAsync(CartSimulateRequest req);

    Task<List<AntiFraudRule>> AntiFraudRulesAsync();
    Task<(bool ok, string msg, int id)> CreateAntiFraudRuleAsync(AntiFraudRule r);
    Task<(bool ok, string msg)> UpdateAntiFraudRuleAsync(int id, AntiFraudRule r);
    Task<(bool ok, string msg)> DeleteAntiFraudRuleAsync(int id);
    Task<List<BlockedEntry>> BlockedEntriesAsync(string? q = null);

    Task<List<Org>> OrgsAsync();
    Task<(bool ok, string msg, Org? org)> CreateOrgAsync(Org input);
    Task<(bool ok, string msg, Org? org)> UpdateOrgAsync(Guid id, Org input);
    Task<(bool ok, string msg)> DeleteOrgAsync(Guid id);
    Task<(bool ok, string msg, Org? org)> RotateOrgKeyAsync(Guid id);

    Task<PromoDash> DashboardAsync();
    Task<object> PromoBiAsync();
}

public class PromoService(AppDbContext db, ITenantContext? tenant) : IPromoService
{
    private const string SafeAlphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";

    public PromoService(AppDbContext db) : this(db, null) { }

    private Guid CurrentOrgId => tenant?.OrgId ?? TenantContext.DefaultOrgId;

    public static PagedResult<T> Paginate<T>(IReadOnlyList<T> all, int page, int pageSize)
    {
        page = Math.Max(1, page);
        pageSize = pageSize is 15 or 25 or 50 ? pageSize : 15;
        var total = all.Count;
        var totalPages = Math.Max(1, (int)Math.Ceiling(total / (double)pageSize));
        if (page > totalPages) page = totalPages;
        var items = all.Skip((page - 1) * pageSize).Take(pageSize).ToList();
        return new PagedResult<T>(items, page, pageSize, total, totalPages);
    }

    private static string CryptoCode(int len)
    {
        Span<char> chars = stackalloc char[len];
        for (int i = 0; i < len; i++) chars[i] = SafeAlphabet[RandomNumberGenerator.GetInt32(SafeAlphabet.Length)];
        return new string(chars);
    }

    // ── Campaigns & Multi-State Approval Workflow ────────────────────────────
    public Task<List<Campaign>> CampaignsAsync() =>
        db.Campaigns.AsNoTracking().Include(c => c.Prizes).OrderByDescending(c => c.Id).ToListAsync();

    public async Task<List<Campaign>> CampaignsAsync(string? q, CampaignStatus? status, string? channel = null)
    {
        var query = db.Campaigns.AsNoTracking().Include(c => c.Prizes).AsQueryable();
        if (status.HasValue) query = query.Where(c => c.Status == status.Value);
        if (!string.IsNullOrWhiteSpace(channel)) query = query.Where(c => c.Channel == channel);
        var list = await query.OrderByDescending(c => c.Id).ToListAsync();
        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = q.Trim();
            list = list.Where(c =>
                c.Code.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                c.Name.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                (c.Description?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false)).ToList();
        }
        return list;
    }

    public Task<Campaign?> GetCampaignAsync(int id) =>
        db.Campaigns.Include(c => c.Prizes).FirstOrDefaultAsync(c => c.Id == id);

    public Task<Campaign?> GetByCodeAsync(string code) =>
        db.Campaigns.IgnoreQueryFilters().Include(c => c.Prizes).FirstOrDefaultAsync(c => c.Code == code);

    public async Task<(bool ok, string msg, int id)> CreateCampaignAsync(Campaign c)
    {
        if (string.IsNullOrWhiteSpace(c.Name)) return (false, "Cần tên chiến dịch.", 0);
        if (c.ToDate != default && c.FromDate != default && c.ToDate.Date < c.FromDate.Date)
            return (false, "Ngày kết thúc phải lớn hơn hoặc bằng ngày bắt đầu.", 0);
        c.Code = string.IsNullOrWhiteSpace(c.Code) ? "KM" + CryptoCode(6) : c.Code.Trim().ToUpperInvariant();
        c.Name = c.Name.Trim();
        if (string.IsNullOrWhiteSpace(c.Channel)) c.Channel = "Omnichannel";
        if (string.IsNullOrWhiteSpace(c.StackingGroup)) c.StackingGroup = "DEFAULT";
        if (c.Priority <= 0) c.Priority = 100;
        if (await db.Campaigns.IgnoreQueryFilters().AnyAsync(x => x.Code == c.Code))
            return (false, "Mã chiến dịch đã tồn tại.", 0);
        c.UpdatedAt = DateTime.UtcNow;
        db.Campaigns.Add(c);
        await db.SaveChangesAsync();
        return (true, "Đã tạo chiến dịch.", c.Id);
    }

    public async Task<(bool ok, string msg)> UpdateCampaignAsync(int id, Campaign input)
    {
        var c = await db.Campaigns.Include(x => x.Prizes).FirstOrDefaultAsync(x => x.Id == id);
        if (c == null) return (false, "Không tìm thấy chiến dịch.");
        if (string.IsNullOrWhiteSpace(input.Name)) return (false, "Cần tên chiến dịch.");
        if (input.ToDate.Date < input.FromDate.Date) return (false, "Ngày kết thúc phải >= ngày bắt đầu.");
        var spent = await GetCampaignSpentAsync(c);
        if (input.BudgetCap > 0 && input.BudgetCap < spent)
            return (false, $"Không thể đặt ngân sách trần ({Ui.Money(input.BudgetCap)}) thấp hơn đã chi ({Ui.Money(spent)}).");

        c.Name = input.Name.Trim();
        c.Description = input.Description;
        if (!string.IsNullOrWhiteSpace(input.Channel)) c.Channel = input.Channel.Trim();
        c.FromDate = input.FromDate;
        c.ToDate = input.ToDate;
        c.LoseWeight = Math.Max(0, input.LoseWeight);
        c.BudgetCap = Math.Max(0, input.BudgetCap);
        if (!string.IsNullOrWhiteSpace(input.StackingGroup)) c.StackingGroup = input.StackingGroup.Trim();
        if (input.Priority > 0) c.Priority = input.Priority;
        if (input.EstimatedGmv >= 0) c.EstimatedGmv = input.EstimatedGmv;
        c.UpdatedAt = DateTime.UtcNow;

        if (c.Status == CampaignStatus.Paused && c.BudgetCap > spent && c.PauseReason?.Contains("100%") == true)
            c.PauseReason = null;

        await db.SaveChangesAsync();
        return (true, "Đã cập nhật chiến dịch.");
    }

    public async Task<(bool ok, string msg)> DeleteCampaignAsync(int id)
    {
        var c = await db.Campaigns.Include(x => x.Prizes).FirstOrDefaultAsync(x => x.Id == id);
        if (c == null) return (false, "Không tìm thấy chiến dịch.");
        if (c.Status == CampaignStatus.Running)
            return (false, "Vui lòng tạm dừng hoặc kết thúc chiến dịch trước khi xóa.");
        var hasEntries = await db.Entries.AnyAsync(e => e.CampaignId == id);
        var hasRedeemed = await db.Vouchers.AnyAsync(v => v.CampaignId == id && v.Status == VoucherStatus.Redeemed);
        if (hasEntries || hasRedeemed)
            return (false, "Chiến dịch đã phát sinh giao dịch lượt chơi / đổi voucher, không thể xóa vĩnh viễn.");

        var vouchers = await db.Vouchers.Where(v => v.CampaignId == id).ToListAsync();
        var batches = await db.VoucherBatches.Where(b => b.CampaignId == id).ToListAsync();
        db.Vouchers.RemoveRange(vouchers);
        db.VoucherBatches.RemoveRange(batches);
        db.Prizes.RemoveRange(c.Prizes);
        db.Campaigns.Remove(c);
        await db.SaveChangesAsync();
        return (true, $"Đã xóa chiến dịch {c.Code}.");
    }

    public async Task<(bool ok, string msg)> SetStatusAsync(int id, CampaignStatus status)
    {
        var c = await db.Campaigns.Include(x => x.Prizes).FirstOrDefaultAsync(x => x.Id == id);
        if (c == null) return (false, "Không tìm thấy.");
        if (status == CampaignStatus.Running)
        {
            if (c.Prizes.Count == 0) return (false, "Cần ít nhất 1 giải trước khi chạy.");
            var spent = await GetCampaignSpentAsync(c);
            if (c.BudgetCap > 0 && spent >= c.BudgetCap)
                return (false, "Chiến dịch đã chạm trần ngân sách, hãy tăng BudgetCap trước khi kích hoạt.");
            c.ApprovalStatus = ApprovalStatus.Approved;
            c.ApprovedBy ??= "Quản trị viên";
            c.ApprovedAt ??= DateTime.UtcNow;
            c.PauseReason = null;
        }
        c.Status = status;
        c.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        return (true, $"Chiến dịch: {Ui.Camp(status).text}.");
    }

    public async Task<(bool ok, string msg)> SubmitApprovalAsync(int id, string? actor)
    {
        var c = await db.Campaigns.Include(x => x.Prizes).FirstOrDefaultAsync(x => x.Id == id);
        if (c == null) return (false, "Không tìm thấy chiến dịch.");
        if (c.Status is not (CampaignStatus.Draft or CampaignStatus.Paused))
            return (false, $"Chỉ chiến dịch Nháp/Tạm dừng mới có thể trình duyệt (hiện tại: {Ui.Camp(c.Status).text}).");
        if (c.ToDate.Date < c.FromDate.Date) return (false, "Khoảng thời gian áp dụng không hợp lệ.");
        var hasVouchers = await db.Vouchers.AnyAsync(v => v.CampaignId == id);
        if (c.Prizes.Count == 0 && !hasVouchers && c.BudgetCap <= 0)
            return (false, "Cần cấu hình ít nhất 1 giải thưởng hoặc ngân sách trước khi trình duyệt.");

        c.Status = CampaignStatus.PendingApproval;
        c.ApprovalStatus = ApprovalStatus.Pending;
        c.SubmittedBy = string.IsNullOrWhiteSpace(actor) ? "Marketing Manager" : actor.Trim();
        c.SubmittedAt = DateTime.UtcNow;
        c.RejectReason = null;
        c.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        return (true, $"Đã trình duyệt chiến dịch {c.Code}.");
    }

    public async Task<(bool ok, string msg)> ApproveCampaignAsync(int id, string? actor)
    {
        var c = await db.Campaigns.Include(x => x.Prizes).FirstOrDefaultAsync(x => x.Id == id);
        if (c == null) return (false, "Không tìm thấy chiến dịch.");
        if (c.Status == CampaignStatus.Ended) return (false, "Chiến dịch đã kết thúc, không thể phê duyệt lại.");

        var spent = await GetCampaignSpentAsync(c);
        if (c.BudgetCap > 0 && spent >= c.BudgetCap)
            return (false, "Ngân sách chiến dịch đã tiêu thụ 100%, không thể kích hoạt Live.");

        c.Status = CampaignStatus.Running;
        c.ApprovalStatus = ApprovalStatus.Approved;
        c.ApprovedBy = string.IsNullOrWhiteSpace(actor) ? "Giám đốc Tài chính" : actor.Trim();
        c.ApprovedAt = DateTime.UtcNow;
        c.RejectReason = null;
        c.PauseReason = null;
        c.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        return (true, $"Đã phê duyệt & kích hoạt Live chiến dịch {c.Code}.");
    }

    public async Task<(bool ok, string msg)> RejectCampaignAsync(int id, string? reason)
    {
        var c = await db.Campaigns.FirstOrDefaultAsync(x => x.Id == id);
        if (c == null) return (false, "Không tìm thấy chiến dịch.");
        if (c.Status != CampaignStatus.PendingApproval) return (false, "Chỉ từ chối được chiến dịch đang chờ duyệt.");

        c.Status = CampaignStatus.Draft;
        c.ApprovalStatus = ApprovalStatus.Rejected;
        c.RejectReason = string.IsNullOrWhiteSpace(reason) ? "Cần bổ sung thông tin ngân sách / thể lệ." : reason.Trim();
        c.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        return (true, $"Đã trả về Nháp chiến dịch {c.Code}.");
    }

    public async Task<(bool ok, string msg)> PauseCampaignAsync(int id, string? reason)
    {
        var c = await db.Campaigns.FirstOrDefaultAsync(x => x.Id == id);
        if (c == null) return (false, "Không tìm thấy chiến dịch.");
        if (c.Status != CampaignStatus.Running) return (false, "Chỉ tạm dừng được chiến dịch đang chạy.");

        c.Status = CampaignStatus.Paused;
        c.PauseReason = string.IsNullOrWhiteSpace(reason) ? "Tạm dừng chủ động bởi quản trị viên." : reason.Trim();
        c.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        return (true, $"Đã tạm dừng chiến dịch {c.Code}.");
    }

    public async Task<(bool ok, string msg)> EndCampaignAsync(int id)
    {
        var c = await db.Campaigns.FirstOrDefaultAsync(x => x.Id == id);
        if (c == null) return (false, "Không tìm thấy chiến dịch.");
        c.Status = CampaignStatus.Ended;
        c.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        return (true, $"Đã kết thúc chiến dịch {c.Code}.");
    }

    // ── Prizes CRUD ──────────────────────────────────────────────────────────
    public async Task<(bool ok, string msg)> AddPrizeAsync(Prize p)
    {
        if (string.IsNullOrWhiteSpace(p.Name)) return (false, "Cần tên giải.");
        if (p.Quantity <= 0) return (false, "Số suất phải > 0.");
        if (p.Weight <= 0) p.Weight = 1;
        if (!await db.Campaigns.AnyAsync(c => c.Id == p.CampaignId)) return (false, "Không tìm thấy chiến dịch.");
        p.Name = p.Name.Trim();
        p.Tier = (p.Tier ?? "").Trim();
        p.UpdatedAt = DateTime.UtcNow;
        db.Prizes.Add(p);
        await db.SaveChangesAsync();
        return (true, "Đã thêm giải.");
    }

    public async Task<(bool ok, string msg)> UpdatePrizeAsync(int id, Prize input)
    {
        var p = await db.Prizes.FirstOrDefaultAsync(x => x.Id == id);
        if (p == null) return (false, "Không tìm thấy giải thưởng.");
        if (string.IsNullOrWhiteSpace(input.Name)) return (false, "Cần tên giải.");
        if (input.Quantity < p.Awarded) return (false, $"Số suất ({input.Quantity}) không được nhỏ hơn đã phát ({p.Awarded}).");
        p.Name = input.Name.Trim();
        p.Tier = (input.Tier ?? "").Trim();
        p.Value = Math.Max(0, input.Value);
        p.Quantity = input.Quantity;
        p.Weight = input.Weight <= 0 ? 1 : input.Weight;
        p.DailyMaxQuota = input.DailyMaxQuota;
        p.ColorHex = input.ColorHex;
        p.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        return (true, "Đã cập nhật hạng giải.");
    }

    public async Task<(bool ok, string msg)> DeletePrizeAsync(int id)
    {
        var p = await db.Prizes.FirstOrDefaultAsync(x => x.Id == id);
        if (p == null) return (false, "Không tìm thấy giải thưởng.");
        if (p.Awarded > 0) return (false, "Hạng giải đã có người trúng, không thể xóa.");
        db.Prizes.Remove(p);
        await db.SaveChangesAsync();
        return (true, "Đã xóa hạng giải.");
    }

    // ── Budget & Anti-Fraud Helpers ──────────────────────────────────────────
    private async Task<decimal> GetCampaignSpentAsync(Campaign c)
    {
        var prizeAwarded = await db.Prizes.AsNoTracking().IgnoreQueryFilters()
            .Where(p => p.CampaignId == c.Id)
            .Select(p => p.Value * p.Awarded)
            .ToListAsync();
        var voucherRedeemed = await db.Vouchers.AsNoTracking().IgnoreQueryFilters()
            .Where(v => v.CampaignId == c.Id && v.Status == VoucherStatus.Redeemed)
            .Select(v => v.ActualDiscountApplied ?? v.DiscountValue)
            .ToListAsync();
        return Math.Max(c.BudgetUsed, prizeAwarded.Sum() + voucherRedeemed.Sum());
    }

    private async Task<(bool allowed, string? msg)> CheckAntiFraudForPlayAsync(Campaign camp, string playCode, string? phone, string? deviceFingerprint, string? ipAddress)
    {
        var rules = await db.AntiFraudRules.AsNoTracking().IgnoreQueryFilters()
            .Where(r => r.OrgId == camp.OrgId && r.IsActive)
            .ToListAsync();
        if (rules.Count == 0) return (true, null);

        var estVal = camp.Prizes.Where(p => p.Remaining > 0).OrderByDescending(p => p.Value).Select(p => p.Value).FirstOrDefault();
        if (estVal <= 0) estVal = 200_000m;

        foreach (var rule in rules)
        {
            var cutoff = DateTime.UtcNow.AddHours(-Math.Max(1, rule.WindowHours));
            if ((rule.RuleType == AntiFraudRuleType.MaxPlaysPerPhone || rule.RuleType == AntiFraudRuleType.DailyCooldown)
                && !string.IsNullOrWhiteSpace(phone))
            {
                var pNorm = phone.Trim();
                var count = await db.Entries.AsNoTracking().IgnoreQueryFilters()
                    .CountAsync(e => e.OrgId == camp.OrgId && e.Phone == pNorm && e.CreatedAt >= cutoff);
                if (count >= rule.MaxThreshold)
                {
                    var reason = $"SĐT {pNorm} đạt {count}/{rule.MaxThreshold} lượt trong {rule.WindowHours}h ({rule.RuleName}).";
                    db.BlockedEntries.Add(new BlockedEntry
                    {
                        OrgId = camp.OrgId, CampaignId = camp.Id, CampaignCode = camp.Code, EntryCode = playCode,
                        Phone = pNorm, DeviceFingerprint = deviceFingerprint, IpAddress = ipAddress,
                        RuleCode = rule.RuleCode, RuleName = rule.RuleName,
                        ActionTaken = rule.Action == AntiFraudAction.Block ? "Blocked" : "Warned",
                        Reason = reason, EstimatedSavedValue = estVal
                    });
                    await db.SaveChangesAsync();
                    if (rule.Action == AntiFraudAction.Block) return (false, $"Chặn chống gian lận: {reason}");
                }
            }
            else if (rule.RuleType == AntiFraudRuleType.MaxPlaysPerDevice && !string.IsNullOrWhiteSpace(deviceFingerprint))
            {
                var dfNorm = deviceFingerprint.Trim();
                var count = await db.Entries.AsNoTracking().IgnoreQueryFilters()
                    .CountAsync(e => e.OrgId == camp.OrgId && e.DeviceFingerprint == dfNorm && e.CreatedAt >= cutoff);
                if (count >= rule.MaxThreshold)
                {
                    var reason = $"Thiết bị {dfNorm} đạt {count}/{rule.MaxThreshold} lượt trong {rule.WindowHours}h ({rule.RuleName}).";
                    db.BlockedEntries.Add(new BlockedEntry
                    {
                        OrgId = camp.OrgId, CampaignId = camp.Id, CampaignCode = camp.Code, EntryCode = playCode,
                        Phone = phone, DeviceFingerprint = dfNorm, IpAddress = ipAddress,
                        RuleCode = rule.RuleCode, RuleName = rule.RuleName,
                        ActionTaken = rule.Action == AntiFraudAction.Block ? "Blocked" : "Warned",
                        Reason = reason, EstimatedSavedValue = estVal
                    });
                    await db.SaveChangesAsync();
                    if (rule.Action == AntiFraudAction.Block) return (false, $"Chặn chống gian lận: {reason}");
                }
            }
        }
        return (true, null);
    }

    private async Task<(bool allowed, string? msg)> CheckAntiFraudForRedeemAsync(Campaign camp, Voucher v, string? phone)
    {
        if (string.IsNullOrWhiteSpace(phone)) return (true, null);
        var rules = await db.AntiFraudRules.AsNoTracking().IgnoreQueryFilters()
            .Where(r => r.OrgId == camp.OrgId && r.IsActive && r.RuleType == AntiFraudRuleType.MaxRedemptionsPerPhone)
            .ToListAsync();
        if (rules.Count == 0) return (true, null);

        var pNorm = phone.Trim();
        foreach (var rule in rules)
        {
            var cutoff = DateTime.UtcNow.AddHours(-Math.Max(1, rule.WindowHours));
            var count = await db.Vouchers.AsNoTracking().IgnoreQueryFilters()
                .CountAsync(x => x.OrgId == camp.OrgId && x.Status == VoucherStatus.Redeemed && x.RedeemedPhone == pNorm && x.RedeemedAt >= cutoff);
            if (count >= rule.MaxThreshold)
            {
                var reason = $"SĐT {pNorm} đã đổi {count}/{rule.MaxThreshold} voucher trong {rule.WindowHours}h ({rule.RuleName}).";
                db.BlockedEntries.Add(new BlockedEntry
                {
                    OrgId = camp.OrgId, CampaignId = camp.Id, CampaignCode = camp.Code, EntryCode = v.Code,
                    Phone = pNorm, RuleCode = rule.RuleCode, RuleName = rule.RuleName,
                    ActionTaken = rule.Action == AntiFraudAction.Block ? "Blocked" : "Warned",
                    Reason = reason, EstimatedSavedValue = v.DiscountValue
                });
                await db.SaveChangesAsync();
                if (rule.Action == AntiFraudAction.Block) return (false, $"Chặn chống gian lận: {reason}");
            }
        }
        return (true, null);
    }

    // ── Play Lucky Wheel (Crypto RNG + Atomic Prize & BudgetCap Guard) ───────
    public Task<PlayOutcome> PlayAsync(string campaignCode, string playCode, string? name, string? phone) =>
        PlayAsync(campaignCode, playCode, name, phone, null, null, null);

    public async Task<PlayOutcome> PlayAsync(string campaignCode, string playCode, string? name, string? phone, string? deviceFingerprint, string? ipAddress, string? channel = null)
    {
        await using var tx = await db.LockCampaignsAsync(x => x.Code == campaignCode);
        var outcome = await PlayLockedAsync(campaignCode, playCode, name, phone, deviceFingerprint, ipAddress, channel);
        await tx.CommitAsync();
        return outcome;
    }

    private async Task<PlayOutcome> PlayLockedAsync(string campaignCode, string playCode, string? name, string? phone, string? deviceFingerprint, string? ipAddress, string? channel)
    {
        if (string.IsNullOrWhiteSpace(playCode)) return new(false, "Cần nhập mã dự thưởng.", false, null, 0);
        var c = await GetByCodeAsync(campaignCode);
        if (c == null) return new(false, "Chiến dịch không tồn tại.", false, null, 0);
        db.PublicOrg = c.OrgId;

        // Kiểm tra ngân sách trước khi chơi — tự động chuyển Paused nếu đã đạt 100%
        var spentBudget = await GetCampaignSpentAsync(c);
        if (c.Status == CampaignStatus.Running && c.BudgetCap > 0 && spentBudget >= c.BudgetCap)
        {
            c.Status = CampaignStatus.Paused;
            c.BudgetUsed = spentBudget;
            c.PauseReason = "Tự động tạm dừng: Đã chạm 100% trần ngân sách (BudgetCap).";
            c.UpdatedAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
            return new(false, "Chiến dịch đã tự động tạm dừng do đạt 100% trần ngân sách.", false, null, 0);
        }

        if (!c.IsLiveNow)
            return new(false, c.Status == CampaignStatus.Paused ? "Chiến dịch đang tạm dừng (đạt trần ngân sách hoặc bảo trì)." : "Chiến dịch chưa mở hoặc đã kết thúc.", false, null, 0);

        var org = c.OrgId;
        playCode = playCode.Trim();

        // 1 mã chơi 1 lần / chiến dịch
        if (await db.Entries.IgnoreQueryFilters().AnyAsync(e => e.CampaignId == c.Id && e.Code == playCode))
            return new(false, "Mã này đã được sử dụng.", false, null, 0);

        // Kiểm tra quy tắc chống gian lận (Anti-Fraud)
        var (afOk, afMsg) = await CheckAntiFraudForPlayAsync(c, playCode, phone, deviceFingerprint, ipAddress);
        if (!afOk) return new(false, afMsg!, false, null, 0);

        // Chọn giải bằng Cryptographic RNG trong phạm vi BudgetCap còn lại
        var dayStart = DateTime.UtcNow.AddHours(7).Date.AddHours(-7); // ngày theo giờ Việt Nam
        var wonToday = (await db.Entries.AsNoTracking().IgnoreQueryFilters()
            .Where(e => e.CampaignId == c.Id && e.PrizeId != null && e.CreatedAt >= dayStart).Select(e => e.PrizeId!.Value).ToListAsync())
            .GroupBy(id => id).ToDictionary(g => g.Key, g => g.Count());
        var prizes = c.Prizes.Where(p => p.Remaining > 0 && (c.BudgetCap <= 0 || spentBudget + p.Value <= c.BudgetCap)
            && !(p.DailyMaxQuota > 0 && wonToday.GetValueOrDefault(p.Id) >= p.DailyMaxQuota)).ToList();
        Prize? won = null;
        if (prizes.Count > 0)
        {
            long total = Math.Max(0, c.LoseWeight) + prizes.Sum(p => (long)Math.Max(1, p.Weight));
            if (total > 0)
            {
                int bound = total > int.MaxValue ? int.MaxValue : (int)total;
                long roll = RandomNumberGenerator.GetInt32(0, bound);
                long acc = Math.Max(0, c.LoseWeight);
                if (roll >= acc)
                {
                    foreach (var p in prizes)
                    {
                        acc += Math.Max(1, p.Weight);
                        if (roll < acc) { won = p; break; }
                    }
                }
            }
        }

        var entry = new Entry
        {
            OrgId = org,
            CampaignId = c.Id,
            Code = playCode,
            CustomerName = name,
            Phone = phone,
            DeviceFingerprint = deviceFingerprint,
            IpAddress = ipAddress,
            Channel = channel ?? c.Channel,
            Result = PlayResult.Lose,
            Claim = ClaimStatus.None
        };

        if (won != null)
        {
            // Guard nguyên tử chống race condition: chỉ tăng Awarded nếu Awarded < Quantity.
            var updated = await db.Prizes.IgnoreQueryFilters()
                .Where(p => p.Id == won.Id && p.Awarded < p.Quantity)
                .ExecuteUpdateAsync(s => s.SetProperty(p => p.Awarded, p => p.Awarded + 1));

            if (updated == 1)
            {
                await db.Entry(won).ReloadAsync();
                var newBudgetUsed = spentBudget + won.Value;
                c.BudgetUsed = newBudgetUsed;

                // Automatic Budget Cap Guard: đạt 100% BudgetCap -> tự động tạm dừng (Paused)
                if (c.BudgetCap > 0 && newBudgetUsed >= c.BudgetCap)
                {
                    c.Status = CampaignStatus.Paused;
                    c.PauseReason = "Tự động tạm dừng: Đã sử dụng 100% trần ngân sách (BudgetCap).";
                }
                c.UpdatedAt = DateTime.UtcNow;

                entry.Result = PlayResult.Win;
                entry.PrizeId = won.Id;
                entry.PrizeName = won.Name;
                entry.Claim = ClaimStatus.Pending;
                db.Entries.Add(entry);
                await db.SaveChangesAsync();
                return new(true, "Chúc mừng bạn đã trúng thưởng!", true, won.Name, won.Value);
            }
        }

        db.Entries.Add(entry);
        await db.SaveChangesAsync();
        return new(true, "Chúc bạn may mắn lần sau.", false, null, 0);
    }

    public async Task<CampaignStat> StatAsync(int campaignId)
    {
        var c = await db.Campaigns.Include(x => x.Prizes).FirstAsync(x => x.Id == campaignId);
        var plays = await db.Entries.AsNoTracking().CountAsync(e => e.CampaignId == campaignId);
        var wins = await db.Entries.AsNoTracking().CountAsync(e => e.CampaignId == campaignId && e.Result == PlayResult.Win);
        var awardedVal = c.Prizes.Sum(p => p.Value * p.Awarded);
        var voucherVal = (await db.Vouchers.AsNoTracking().Where(v => v.CampaignId == campaignId && v.Status == VoucherStatus.Redeemed)
            .Select(v => v.ActualDiscountApplied ?? v.DiscountValue).ToListAsync()).Sum();
        return new CampaignStat(c, plays, wins, c.Prizes.Sum(x => x.Quantity), c.Prizes.Sum(x => x.Remaining), awardedVal, voucherVal);
    }

    public Task<List<Entry>> EntriesAsync(int? campaignId, PlayResult? result) =>
        EntriesAsync(campaignId, result, null);

    public async Task<List<Entry>> EntriesAsync(int? campaignId, PlayResult? result, string? q)
    {
        var query = db.Entries.AsNoTracking().Include(e => e.Campaign).AsQueryable();
        if (campaignId.HasValue) query = query.Where(e => e.CampaignId == campaignId.Value);
        if (result.HasValue) query = query.Where(e => e.Result == result.Value);
        var list = await query.OrderByDescending(e => e.Id).Take(1000).ToListAsync();
        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = q.Trim();
            list = list.Where(e =>
                e.Code.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                (e.CustomerName?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false) ||
                (e.Phone?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false) ||
                (e.PrizeName?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false) ||
                (e.Campaign?.Name.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false)).ToList();
        }
        return list;
    }

    public async Task<(bool ok, string msg)> SetClaimAsync(int entryId, ClaimStatus status, string? notes = null)
    {
        var e = await db.Entries.FirstOrDefaultAsync(x => x.Id == entryId);
        if (e == null || e.Result != PlayResult.Win) return (false, "Không hợp lệ.");
        var note = string.IsNullOrWhiteSpace(notes) ? e.ClaimNotes : notes.Trim();
        DateTime? at = status == ClaimStatus.Claimed ? DateTime.UtcNow : null;
        // Ghi có điều kiện để hai người bấm cùng lúc không trao giải hai lần.
        var updated = await db.Entries.Where(x => x.Id == entryId && x.Claim != status)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.Claim, status).SetProperty(x => x.ClaimNotes, note).SetProperty(x => x.ClaimedAt, at));
        if (updated != 1) return (false, status == ClaimStatus.Claimed ? "Giải này đã được trao trước đó." : "Lượt trúng đã ở trạng thái này.");
        await db.Entry(e).ReloadAsync();
        return (true, status == ClaimStatus.Claimed ? "Đã trao giải." : "Đã cập nhật.");
    }

    // ── Vouchers, Batches & Cart Stacking Simulator ──────────────────────────
    public Task<List<Voucher>> VouchersAsync(int? campaignId, VoucherStatus? status) =>
        VouchersAsync(campaignId, status, null);

    public async Task<List<Voucher>> VouchersAsync(int? campaignId, VoucherStatus? status, string? q)
    {
        var query = db.Vouchers.AsNoTracking().Include(v => v.Campaign).Include(v => v.Batch).AsQueryable();
        if (campaignId.HasValue) query = query.Where(v => v.CampaignId == campaignId.Value);
        if (status.HasValue) query = query.Where(v => v.Status == status.Value);
        var list = await query.OrderByDescending(v => v.Id).Take(1000).ToListAsync();
        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = q.Trim();
            list = list.Where(v =>
                v.Code.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                (v.Campaign?.Name.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false) ||
                (v.Campaign?.Code.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false) ||
                (v.RedeemedBy?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false) ||
                (v.RedeemedPhone?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false)).ToList();
        }
        return list;
    }

    public Task<List<VoucherBatch>> VoucherBatchesAsync(int? campaignId = null)
    {
        var q = db.VoucherBatches.AsNoTracking().Include(b => b.Campaign).AsQueryable();
        if (campaignId.HasValue) q = q.Where(b => b.CampaignId == campaignId.Value);
        return q.OrderByDescending(b => b.Id).ToListAsync();
    }

    public async Task<(bool ok, string msg, int added)> GenerateVouchersAsync(int campaignId, int count, string prefix, decimal discountValue, DateTime? expiresAt)
    {
        var res = await GenerateVoucherBatchAsync(new VoucherBatchRequest(
            campaignId,
            null,
            count,
            prefix,
            VoucherDiscountType.FixedAmount,
            discountValue,
            0,
            0,
            0,
            false,
            expiresAt));
        return (res.ok, res.msg, res.added);
    }

    public async Task<(bool ok, string msg, int batchId, int added, List<string> codes)> GenerateVoucherBatchAsync(VoucherBatchRequest req)
    {
        if (req.Count is < 1 or > 500) return (false, "Số lượng mỗi đợt phải từ 1 đến 500.", 0, 0, []);
        if (req.DiscountType == VoucherDiscountType.FixedAmount && req.DiscountValue <= 0)
            return (false, "Giá trị voucher phải > 0.", 0, 0, []);
        if (req.DiscountType == VoucherDiscountType.Percent && (req.DiscountPercent <= 0 || req.DiscountPercent > 100))
            return (false, "Tỷ lệ giảm % phải trong khoảng 1–100%.", 0, 0, []);

        var c = await db.Campaigns.FirstOrDefaultAsync(x => x.Id == req.CampaignId);
        if (c == null) return (false, "Không tìm thấy chiến dịch.", 0, 0, []);

        var pfx = string.IsNullOrWhiteSpace(req.Prefix) ? c.Code : req.Prefix.Trim().ToUpperInvariant();
        var exp = req.ExpiresAt ?? c.ToDate;
        var batchCode = $"B-{pfx}-{CryptoCode(4)}";
        var batch = new VoucherBatch
        {
            OrgId = c.OrgId,
            CampaignId = c.Id,
            BatchCode = batchCode,
            BatchName = string.IsNullOrWhiteSpace(req.BatchName) ? $"Lô {pfx} ({req.Count} mã)" : req.BatchName.Trim(),
            Prefix = pfx,
            DiscountType = req.DiscountType,
            DiscountValue = req.DiscountType == VoucherDiscountType.FixedAmount ? req.DiscountValue : (req.MaxDiscountAmount > 0 ? req.MaxDiscountAmount : req.DiscountValue),
            DiscountPercent = req.DiscountType == VoucherDiscountType.Percent ? req.DiscountPercent : 0,
            MaxDiscountAmount = req.MaxDiscountAmount,
            MinOrderAmount = Math.Max(0, req.MinOrderAmount),
            IsStackable = req.IsStackable,
            StackingGroup = "VOUCHER",
            ExpiresAt = exp,
            CreatedBy = req.CreatedBy ?? "Marketing Ops"
        };
        db.VoucherBatches.Add(batch);
        await db.SaveChangesAsync();

        var exist = (await db.Vouchers.IgnoreQueryFilters().Where(v => v.CampaignId == req.CampaignId).Select(v => v.Code).ToListAsync()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var generatedCodes = new List<string>(req.Count);
        int safety = 0;
        while (generatedCodes.Count < req.Count && safety < req.Count * 5)
        {
            safety++;
            var code = $"{pfx}-{CryptoCode(8)}";
            if (!exist.Add(code)) continue;
            db.Vouchers.Add(new Voucher
            {
                OrgId = c.OrgId,
                CampaignId = c.Id,
                BatchId = batch.Id,
                Code = code,
                DiscountType = batch.DiscountType,
                DiscountValue = batch.DiscountValue,
                DiscountPercent = batch.DiscountPercent,
                MaxDiscountAmount = batch.MaxDiscountAmount,
                MinOrderAmount = batch.MinOrderAmount,
                IsStackable = batch.IsStackable,
                StackingGroup = batch.StackingGroup,
                ExpiresAt = exp
            });
            generatedCodes.Add(code);
        }
        batch.TotalGenerated = generatedCodes.Count;
        await db.SaveChangesAsync();
        return (true, $"Đã phát hành lô {batch.BatchCode} ({generatedCodes.Count} mã voucher).", batch.Id, generatedCodes.Count, generatedCodes);
    }

    public async Task<(bool ok, string msg, int id)> CreateVoucherAsync(Voucher v)
    {
        var c = await db.Campaigns.FirstOrDefaultAsync(x => x.Id == v.CampaignId);
        if (c == null) return (false, "Không tìm thấy chiến dịch.", 0);
        if (v.DiscountType == VoucherDiscountType.FixedAmount && v.DiscountValue <= 0)
            return (false, "Mệnh giá voucher phải > 0.", 0);
        v.Code = string.IsNullOrWhiteSpace(v.Code) ? $"{c.Code}-{CryptoCode(6)}" : v.Code.Trim().ToUpperInvariant();
        if (await db.Vouchers.IgnoreQueryFilters().AnyAsync(x => x.CampaignId == c.Id && x.Code == v.Code))
            return (false, "Mã voucher đã tồn tại trong chiến dịch.", 0);
        v.OrgId = c.OrgId;
        if (v.ExpiresAt == default) v.ExpiresAt = c.ToDate;
        db.Vouchers.Add(v);
        await db.SaveChangesAsync();
        return (true, $"Đã tạo voucher {v.Code}.", v.Id);
    }

    public async Task<(bool ok, string msg)> UpdateVoucherAsync(int id, Voucher input)
    {
        var v = await db.Vouchers.FirstOrDefaultAsync(x => x.Id == id);
        if (v == null) return (false, "Không tìm thấy voucher.");
        if (v.Status == VoucherStatus.Redeemed) return (false, "Voucher đã sử dụng, không thể chỉnh sửa.");
        v.DiscountType = input.DiscountType;
        v.DiscountValue = Math.Max(0, input.DiscountValue);
        v.DiscountPercent = Math.Max(0, input.DiscountPercent);
        v.MaxDiscountAmount = Math.Max(0, input.MaxDiscountAmount);
        v.MinOrderAmount = Math.Max(0, input.MinOrderAmount);
        v.IsStackable = input.IsStackable;
        if (input.ExpiresAt != default) v.ExpiresAt = input.ExpiresAt;
        await db.SaveChangesAsync();
        return (true, "Đã cập nhật voucher.");
    }

    public async Task<(bool ok, string msg)> DeleteVoucherAsync(int id)
    {
        var v = await db.Vouchers.FirstOrDefaultAsync(x => x.Id == id);
        if (v == null) return (false, "Không tìm thấy voucher.");
        if (v.Status == VoucherStatus.Redeemed) return (false, "Voucher đã đổi, hãy dùng chức năng Thu hồi (Void) thay vì Xóa.");
        db.Vouchers.Remove(v);
        await db.SaveChangesAsync();
        return (true, $"Đã xóa voucher {v.Code}.");
    }

    public async Task<(bool ok, string msg)> VoidVoucherAsync(int id, string? reason)
    {
        var v = await db.Vouchers.Include(x => x.Campaign).FirstOrDefaultAsync(x => x.Id == id);
        if (v == null) return (false, "Không tìm thấy voucher.");
        if (v.Status == VoucherStatus.Voided) return (false, "Voucher đã ở trạng thái thu hồi.");

        if (v.Status == VoucherStatus.Redeemed && v.Campaign != null)
        {
            var refund = v.ActualDiscountApplied ?? v.DiscountValue;
            v.Campaign.BudgetUsed = Math.Max(0, v.Campaign.BudgetUsed - refund);
            v.Campaign.UpdatedAt = DateTime.UtcNow;
        }
        v.Status = VoucherStatus.Voided;
        v.VoidReason = string.IsNullOrWhiteSpace(reason) ? "Thu hồi bởi quản trị viên" : reason.Trim();
        await db.SaveChangesAsync();
        return (true, $"Đã thu hồi voucher {v.Code}.");
    }

    public Task<RedeemOutcome> RedeemVoucherAsync(string campaignCode, string voucherCode, string? customerName, string? phone) =>
        RedeemVoucherAsync(campaignCode, voucherCode, customerName, phone, 0, null);

    public async Task<RedeemOutcome> RedeemVoucherAsync(string campaignCode, string voucherCode, string? customerName, string? phone, decimal orderAmount, string? orderRef)
    {
        await using var tx = await db.LockCampaignsAsync(x => x.Code == campaignCode);
        var outcome = await RedeemLockedAsync(campaignCode, voucherCode, customerName, phone, orderAmount, orderRef);
        await tx.CommitAsync();
        return outcome;
    }

    private async Task<RedeemOutcome> RedeemLockedAsync(string campaignCode, string voucherCode, string? customerName, string? phone, decimal orderAmount, string? orderRef)
    {
        if (string.IsNullOrWhiteSpace(voucherCode)) return new(false, "Cần nhập mã voucher.", null, 0);
        var c = await db.Campaigns.Include(x => x.Prizes).FirstOrDefaultAsync(x => x.Code == campaignCode); // chỉ đổi mã của tổ chức mình
        if (c == null) return new(false, "Chiến dịch không tồn tại.", null, 0);

        var spent = await GetCampaignSpentAsync(c);
        if (c.Status == CampaignStatus.Running && c.BudgetCap > 0 && spent >= c.BudgetCap)
        {
            c.Status = CampaignStatus.Paused;
            c.BudgetUsed = spent;
            c.PauseReason = "Tự động tạm dừng: Đã chạm 100% trần ngân sách (BudgetCap).";
            await db.SaveChangesAsync();
            return new(false, "Chiến dịch đã chạm trần ngân sách (Budget Cap).", null, 0);
        }

        if (!c.IsLiveNow) return new(false, "Chiến dịch chưa mở hoặc đã kết thúc.", null, 0);

        var code = voucherCode.Trim().ToUpperInvariant();
        var v = await db.Vouchers.IgnoreQueryFilters().FirstOrDefaultAsync(x => x.CampaignId == c.Id && x.Code == code);
        if (v == null) return new(false, "Mã voucher không tồn tại trong chiến dịch.", null, 0);
        if (v.Status == VoucherStatus.Redeemed) return new(false, "Mã voucher đã được sử dụng.", null, 0);
        if (v.Status == VoucherStatus.Voided) return new(false, "Mã voucher đã bị thu hồi.", null, 0);
        if (v.Status == VoucherStatus.Expired || DateTime.Today > v.ExpiresAt.Date) return new(false, "Mã voucher đã hết hạn.", null, 0);

        if (orderAmount > 0 && v.MinOrderAmount > 0 && orderAmount < v.MinOrderAmount)
            return new(false, $"Đơn hàng tối thiểu phải đạt {Ui.Money(v.MinOrderAmount)} để áp dụng mã này.", null, 0);

        var discount = ComputeVoucherDiscount(v, orderAmount > 0 ? orderAmount : 0);
        if (c.BudgetCap > 0 && spent + discount > c.BudgetCap)
            return new(false, "Chiến dịch đã chạm trần ngân sách (Budget Cap).", null, 0);

        var (afOk, afMsg) = await CheckAntiFraudForRedeemAsync(c, v, phone);
        if (!afOk) return new(false, afMsg!, null, 0);

        var now = DateTime.UtcNow;
        var updated = await db.Vouchers.IgnoreQueryFilters()
            .Where(x => x.Id == v.Id && x.Status == VoucherStatus.Unused)
            .ExecuteUpdateAsync(s => s
                .SetProperty(x => x.Status, VoucherStatus.Redeemed)
                .SetProperty(x => x.RedeemedBy, customerName)
                .SetProperty(x => x.RedeemedPhone, phone)
                .SetProperty(x => x.RedeemedAt, now)
                .SetProperty(x => x.RedeemedOrderRef, orderRef)
                .SetProperty(x => x.RedeemedOrderAmount, orderAmount > 0 ? orderAmount : (decimal?)null)
                .SetProperty(x => x.ActualDiscountApplied, discount));
        if (updated != 1) return new(false, "Mã voucher vừa được sử dụng ở phiên khác.", null, 0);

        await db.Entry(v).ReloadAsync();
        c.BudgetUsed = spent + discount;
        if (orderAmount > 0) c.EstimatedGmv += orderAmount;
        if (c.BudgetCap > 0 && c.BudgetUsed >= c.BudgetCap)
        {
            c.Status = CampaignStatus.Paused;
            c.PauseReason = "Tự động tạm dừng: Đã sử dụng 100% trần ngân sách (BudgetCap).";
        }
        c.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();

        return new(true, $"Áp dụng thành công voucher {v.Code} ({Ui.Money(discount)}).", v.Code, discount);
    }

    private static decimal ComputeVoucherDiscount(Voucher v, decimal orderAmount)
    {
        decimal d = v.DiscountType == VoucherDiscountType.Percent && v.DiscountPercent > 0 && orderAmount > 0
            ? Math.Round(orderAmount * v.DiscountPercent / 100m, 0)
            : v.DiscountValue;
        if (v.MaxDiscountAmount > 0 && d > v.MaxDiscountAmount) d = v.MaxDiscountAmount;
        if (orderAmount > 0 && d > orderAmount) d = orderAmount;
        return Math.Max(0, d);
    }

    public async Task<CartSimulateResult> SimulateCartAsync(CartSimulateRequest req)
    {
        var orderAmt = Math.Max(0, req.OrderAmount);
        var rawCodes = (req.VoucherCodes ?? []).Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x.Trim().ToUpperInvariant()).ToList();
        if (rawCodes.Count == 0)
            return new(orderAmt, 0, orderAmt, 0, false, [], "Chưa nhập mã voucher nào.");

        var allVouchers = await db.Vouchers.AsNoTracking().Include(v => v.Campaign).Where(v => rawCodes.Contains(v.Code)).ToListAsync();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var candidates = new List<(Voucher Voucher, decimal Discount)>();
        var invalidEvals = new List<CartVoucherEval>();

        foreach (var code in rawCodes)
        {
            if (!seen.Add(code))
            {
                invalidEvals.Add(new CartVoucherEval(code, null, null, false, false, false, VoucherDiscountType.FixedAmount, 0, 0, 0, 0, 0, "Mã trùng lặp trong giỏ hàng."));
                continue;
            }
            var v = allVouchers.FirstOrDefault(x => string.Equals(x.Code, code, StringComparison.OrdinalIgnoreCase));
            if (v == null)
            {
                invalidEvals.Add(new CartVoucherEval(code, null, null, false, false, false, VoucherDiscountType.FixedAmount, 0, 0, 0, 0, 0, "Mã voucher không tồn tại."));
                continue;
            }
            if (v.Status != VoucherStatus.Unused)
            {
                invalidEvals.Add(new CartVoucherEval(v.Code, v.Campaign?.Code, v.Campaign?.Name, false, false, v.IsStackable, v.DiscountType, v.DiscountValue, v.DiscountPercent, v.MaxDiscountAmount, v.MinOrderAmount, 0, $"Mã không khả dụng ({Ui.Voucher(v.Status).text})."));
                continue;
            }
            if (DateTime.Today > v.ExpiresAt.Date)
            {
                invalidEvals.Add(new CartVoucherEval(v.Code, v.Campaign?.Code, v.Campaign?.Name, false, false, v.IsStackable, v.DiscountType, v.DiscountValue, v.DiscountPercent, v.MaxDiscountAmount, v.MinOrderAmount, 0, "Mã voucher đã hết hạn sử dụng."));
                continue;
            }
            if (v.Campaign == null || !v.Campaign.IsLiveNow)
            {
                invalidEvals.Add(new CartVoucherEval(v.Code, v.Campaign?.Code, v.Campaign?.Name, false, false, v.IsStackable, v.DiscountType, v.DiscountValue, v.DiscountPercent, v.MaxDiscountAmount, v.MinOrderAmount, 0, "Chiến dịch của voucher chưa chạy hoặc đã tạm dừng."));
                continue;
            }
            if (orderAmt < v.MinOrderAmount)
            {
                invalidEvals.Add(new CartVoucherEval(v.Code, v.Campaign.Code, v.Campaign.Name, false, false, v.IsStackable, v.DiscountType, v.DiscountValue, v.DiscountPercent, v.MaxDiscountAmount, v.MinOrderAmount, 0, $"Đơn chưa đạt tối thiểu {Ui.Money(v.MinOrderAmount)}."));
                continue;
            }

            var disc = ComputeVoucherDiscount(v, orderAmt);
            if (v.Campaign.BudgetCap > 0)
            {
                var spent = await GetCampaignSpentAsync(v.Campaign);
                if (spent + disc > v.Campaign.BudgetCap)
                {
                    invalidEvals.Add(new CartVoucherEval(v.Code, v.Campaign.Code, v.Campaign.Name, false, false, v.IsStackable, v.DiscountType, v.DiscountValue, v.DiscountPercent, v.MaxDiscountAmount, v.MinOrderAmount, 0, "Chiến dịch không đủ ngân sách còn lại."));
                    continue;
                }
            }
            candidates.Add((v, disc));
        }

        // Stacking & Exclusive Evaluation
        var stackables = candidates.Where(x => x.Voucher.IsStackable).OrderByDescending(x => x.Discount).ToList();
        var exclusives = candidates.Where(x => !x.Voucher.IsStackable).OrderByDescending(x => x.Discount).ToList();

        var stackTotal = Math.Min(orderAmt, stackables.Sum(x => x.Discount));
        var bestExclusive = exclusives.FirstOrDefault();
        var bestExclusiveVal = bestExclusive.Voucher != null ? bestExclusive.Discount : 0m;

        bool chooseExclusive = bestExclusive.Voucher != null && bestExclusiveVal >= stackTotal;
        bool hasConflict = (exclusives.Count > 1) || (exclusives.Count >= 1 && stackables.Count >= 1);

        var appliedSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var appliedAmounts = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);

        if (chooseExclusive && bestExclusive.Voucher != null)
        {
            appliedSet.Add(bestExclusive.Voucher.Code);
            appliedAmounts[bestExclusive.Voucher.Code] = bestExclusive.Discount;
        }
        else
        {
            decimal remaining = orderAmt;
            foreach (var s in stackables)
            {
                var take = Math.Min(remaining, s.Discount);
                if (take > 0)
                {
                    appliedSet.Add(s.Voucher.Code);
                    appliedAmounts[s.Voucher.Code] = take;
                    remaining -= take;
                }
            }
        }

        var finalEvals = new List<CartVoucherEval>(invalidEvals);
        foreach (var cand in candidates)
        {
            var v = cand.Voucher;
            if (appliedSet.Contains(v.Code))
            {
                var appliedAmt = appliedAmounts[v.Code];
                finalEvals.Add(new CartVoucherEval(v.Code, v.Campaign?.Code, v.Campaign?.Name, true, true, v.IsStackable, v.DiscountType, v.DiscountValue, v.DiscountPercent, v.MaxDiscountAmount, v.MinOrderAmount, appliedAmt,
                    v.IsStackable ? "Hợp lệ · Áp dụng (Cộng dồn Stackable)" : "Hợp lệ · Áp dụng (Độc quyền Exclusive)"));
            }
            else
            {
                var reason = !v.IsStackable
                    ? "Xung đột xếp chồng: Mã độc quyền (Non-stackable), đã chọn phương án giảm tối ưu hơn."
                    : "Không thể cộng dồn với mã độc quyền đã chọn.";
                finalEvals.Add(new CartVoucherEval(v.Code, v.Campaign?.Code, v.Campaign?.Name, true, false, v.IsStackable, v.DiscountType, v.DiscountValue, v.DiscountPercent, v.MaxDiscountAmount, v.MinOrderAmount, 0, reason));
            }
        }

        var totalDiscount = Math.Min(orderAmt, appliedAmounts.Values.Sum());
        var finalAmount = Math.Max(0, orderAmt - totalDiscount);
        var rate = orderAmt > 0 ? Math.Round((totalDiscount / orderAmt) * 100m, 2) : 0m;
        var summary = totalDiscount > 0
            ? $"Áp dụng {appliedSet.Count}/{rawCodes.Count} mã · Giảm {Ui.Money(totalDiscount)} ({rate}%) · Khách trả {Ui.Money(finalAmount)}."
            : "Không có mã voucher nào đủ điều kiện áp dụng cho đơn hàng này.";

        return new CartSimulateResult(orderAmt, totalDiscount, finalAmount, rate, hasConflict, finalEvals, summary);
    }

    // ── Anti-Fraud Rules CRUD ────────────────────────────────────────────────
    public Task<List<AntiFraudRule>> AntiFraudRulesAsync() =>
        db.AntiFraudRules.AsNoTracking().OrderByDescending(r => r.Id).ToListAsync();

    public async Task<(bool ok, string msg, int id)> CreateAntiFraudRuleAsync(AntiFraudRule r)
    {
        if (string.IsNullOrWhiteSpace(r.RuleName)) return (false, "Cần tên quy tắc chống gian lận.", 0);
        if (r.MaxThreshold <= 0) return (false, "Ngưỡng tối đa phải > 0.", 0);
        if (r.WindowHours <= 0) r.WindowHours = 24;
        r.RuleCode = string.IsNullOrWhiteSpace(r.RuleCode) ? "AF-" + CryptoCode(5) : r.RuleCode.Trim().ToUpperInvariant();
        if (await db.AntiFraudRules.AnyAsync(x => x.RuleCode == r.RuleCode))
            return (false, "Mã quy tắc đã tồn tại.", 0);
        r.RuleName = r.RuleName.Trim();
        r.UpdatedAt = DateTime.UtcNow;
        db.AntiFraudRules.Add(r);
        await db.SaveChangesAsync();
        return (true, $"Đã tạo quy tắc {r.RuleCode}.", r.Id);
    }

    public async Task<(bool ok, string msg)> UpdateAntiFraudRuleAsync(int id, AntiFraudRule input)
    {
        var r = await db.AntiFraudRules.FirstOrDefaultAsync(x => x.Id == id);
        if (r == null) return (false, "Không tìm thấy quy tắc.");
        if (string.IsNullOrWhiteSpace(input.RuleName)) return (false, "Cần tên quy tắc.");
        r.RuleName = input.RuleName.Trim();
        r.RuleType = input.RuleType;
        r.MaxThreshold = Math.Max(1, input.MaxThreshold);
        r.WindowHours = Math.Max(1, input.WindowHours);
        r.Action = input.Action;
        r.IsActive = input.IsActive;
        r.Description = input.Description;
        r.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        return (true, "Đã cập nhật quy tắc chống gian lận.");
    }

    public async Task<(bool ok, string msg)> DeleteAntiFraudRuleAsync(int id)
    {
        var r = await db.AntiFraudRules.FirstOrDefaultAsync(x => x.Id == id);
        if (r == null) return (false, "Không tìm thấy quy tắc.");
        db.AntiFraudRules.Remove(r);
        await db.SaveChangesAsync();
        return (true, $"Đã xóa quy tắc {r.RuleCode}.");
    }

    public async Task<List<BlockedEntry>> BlockedEntriesAsync(string? q = null)
    {
        var list = await db.BlockedEntries.AsNoTracking().OrderByDescending(b => b.Id).Take(500).ToListAsync();
        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = q.Trim();
            list = list.Where(b =>
                (b.Phone?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false) ||
                (b.DeviceFingerprint?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false) ||
                (b.CampaignCode?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false) ||
                b.RuleName.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                b.Reason.Contains(term, StringComparison.OrdinalIgnoreCase)).ToList();
        }
        return list;
    }

    // ── Orgs Multi-Tenant CRUD ───────────────────────────────────────────────
    public Task<List<Org>> OrgsAsync() =>
        db.Orgs.AsNoTracking().IgnoreQueryFilters().OrderBy(o => o.CreatedAt).ToListAsync();

    public async Task<(bool ok, string msg, Org? org)> CreateOrgAsync(Org input)
    {
        if (string.IsNullOrWhiteSpace(input.Name)) return (false, "Cần tên doanh nghiệp / tổ chức.", null);
        var code = string.IsNullOrWhiteSpace(input.Code) ? "ORG-" + CryptoCode(4) : input.Code.Trim().ToUpperInvariant();
        if (await db.Orgs.IgnoreQueryFilters().AnyAsync(o => o.Code == code))
            return (false, "Mã tổ chức đã tồn tại.", null);
        var org = new Org
        {
            Code = code,
            Name = input.Name.Trim(),
            TaxCode = input.TaxCode?.Trim(),
            ChannelScope = string.IsNullOrWhiteSpace(input.ChannelScope) ? "Omnichannel" : input.ChannelScope.Trim(),
            ApiKey = "promo_" + Guid.NewGuid().ToString("N"),
            IsActive = true
        };
        db.Orgs.Add(org);
        await db.SaveChangesAsync();
        return (true, $"Đã tạo tổ chức {org.Name}.", org);
    }

    public async Task<(bool ok, string msg, Org? org)> UpdateOrgAsync(Guid id, Org input)
    {
        var org = await db.Orgs.IgnoreQueryFilters().FirstOrDefaultAsync(o => o.Id == id);
        if (org == null) return (false, "Không tìm thấy tổ chức.", null);
        if (string.IsNullOrWhiteSpace(input.Name)) return (false, "Cần tên tổ chức.", null);
        org.Name = input.Name.Trim();
        if (!string.IsNullOrWhiteSpace(input.Code)) org.Code = input.Code.Trim().ToUpperInvariant();
        org.TaxCode = input.TaxCode?.Trim();
        org.ChannelScope = input.ChannelScope?.Trim();
        org.IsActive = input.IsActive;
        await db.SaveChangesAsync();
        return (true, "Đã cập nhật tổ chức.", org);
    }

    public async Task<(bool ok, string msg)> DeleteOrgAsync(Guid id)
    {
        if (id == TenantContext.DefaultOrgId) return (false, "Không thể xóa tổ chức mặc định hệ thống.");
        var org = await db.Orgs.IgnoreQueryFilters().FirstOrDefaultAsync(o => o.Id == id);
        if (org == null) return (false, "Không tìm thấy tổ chức.");
        db.Orgs.Remove(org);
        await db.SaveChangesAsync();
        return (true, $"Đã xóa tổ chức {org.Name}.");
    }

    public async Task<(bool ok, string msg, Org? org)> RotateOrgKeyAsync(Guid id)
    {
        var org = await db.Orgs.IgnoreQueryFilters().FirstOrDefaultAsync(o => o.Id == id);
        if (org == null) return (false, "Không tìm thấy tổ chức.", null);
        org.ApiKey = "promo_" + Guid.NewGuid().ToString("N");
        await db.SaveChangesAsync();
        return (true, "Đã xoay vòng API Key mới.", org);
    }

    // ── Dashboard & Campaign ROI BI Report ───────────────────────────────────
    public async Task<PromoDash> DashboardAsync()
    {
        var camps = await db.Campaigns.AsNoTracking().Include(c => c.Prizes).ToListAsync();
        var plays = await db.Entries.AsNoTracking().CountAsync();
        var wins = await db.Entries.AsNoTracking().CountAsync(e => e.Result == PlayResult.Win);
        var blockedCount = await db.BlockedEntries.AsNoTracking().CountAsync();
        decimal awarded = 0;
        var stats = new List<CampaignStat>();
        foreach (var c in camps)
        {
            var p = await db.Entries.AsNoTracking().CountAsync(e => e.CampaignId == c.Id);
            var w = await db.Entries.AsNoTracking().CountAsync(e => e.CampaignId == c.Id && e.Result == PlayResult.Win);
            var av = c.Prizes.Sum(x => x.Value * x.Awarded);
            awarded += av;
            stats.Add(new CampaignStat(c, p, w, c.Prizes.Sum(x => x.Quantity), c.Prizes.Sum(x => x.Remaining), av));
        }
        return new PromoDash(
            camps.Count,
            camps.Count(c => c.IsLiveNow),
            plays,
            wins,
            awarded,
            stats.OrderByDescending(s => s.Plays).Take(6).ToList(),
            camps.Count(c => c.Status == CampaignStatus.PendingApproval),
            camps.Count(c => c.Status == CampaignStatus.Paused),
            blockedCount);
    }

    public async Task<object> PromoBiAsync()
    {
        var camps = await db.Campaigns.AsNoTracking().Include(c => c.Prizes).OrderByDescending(c => c.Id).ToListAsync();
        var entries = await db.Entries.AsNoTracking().ToListAsync();
        var vouchers = await db.Vouchers.AsNoTracking().ToListAsync();
        var blocked = await db.BlockedEntries.AsNoTracking().OrderByDescending(b => b.Id).ToListAsync();

        var campaignRows = new List<object>();
        decimal totalCap = 0, totalUsed = 0, totalPrizeCost = 0, totalVoucherCost = 0, totalGmv = 0;

        foreach (var c in camps)
        {
            var cEntries = entries.Where(e => e.CampaignId == c.Id).ToList();
            var cVouchers = vouchers.Where(v => v.CampaignId == c.Id).ToList();
            var prizeCost = c.Prizes.Sum(p => p.Value * p.Awarded);
            var voucherRedeemed = cVouchers.Where(v => v.Status == VoucherStatus.Redeemed).ToList();
            var voucherCost = voucherRedeemed.Sum(v => v.ActualDiscountApplied ?? v.DiscountValue);
            var promoCost = Math.Max(c.BudgetUsed, prizeCost + voucherCost);
            var burnPct = c.BudgetCap > 0 ? Math.Round((promoCost / c.BudgetCap) * 100m, 1) : 0m;
            var gmv = c.EstimatedGmv > 0 ? c.EstimatedGmv : promoCost * 4.5m;
            var roiMult = promoCost > 0 ? Math.Round(gmv / promoCost, 2) : 0m;
            var redRate = cVouchers.Count > 0 ? Math.Round((voucherRedeemed.Count / (decimal)cVouchers.Count) * 100m, 1) : 0m;

            totalCap += c.BudgetCap;
            totalUsed += promoCost;
            totalPrizeCost += prizeCost;
            totalVoucherCost += voucherCost;
            totalGmv += gmv;

            campaignRows.Add(new
            {
                c.Id, c.Code, c.Name, c.Channel,
                status = (int)c.Status, statusText = Ui.Camp(c.Status).text, statusCss = Ui.Camp(c.Status).css,
                c.BudgetCap, budgetUsed = promoCost, burnRatePct = burnPct,
                prizeCost, voucherCost, totalPromoCost = promoCost,
                estimatedGmv = gmv, roiMultiplier = roiMult,
                plays = cEntries.Count, wins = cEntries.Count(e => e.Result == PlayResult.Win),
                vouchersTotal = cVouchers.Count, vouchersRedeemed = voucherRedeemed.Count,
                redemptionRatePct = redRate
            });
        }

        var totalPromoCost = totalPrizeCost + totalVoucherCost;
        var netRoiMultiplier = totalPromoCost > 0 ? Math.Round(totalGmv / totalPromoCost, 2) : 0m;
        var netRoiPct = totalPromoCost > 0 ? Math.Round(((totalGmv - totalPromoCost) / totalPromoCost) * 100m, 1) : 0m;
        var redeemedAll = vouchers.Count(v => v.Status == VoucherStatus.Redeemed);
        var blockedSavings = blocked.Sum(b => b.EstimatedSavedValue);

        var byChannel = camps.GroupBy(c => string.IsNullOrWhiteSpace(c.Channel) ? "Omnichannel" : c.Channel)
            .Select(g =>
            {
                var ids = g.Select(x => x.Id).ToHashSet();
                var chEntries = entries.Where(e => ids.Contains(e.CampaignId)).ToList();
                var chVouchers = vouchers.Where(v => ids.Contains(v.CampaignId)).ToList();
                var chRedeemed = chVouchers.Count(v => v.Status == VoucherStatus.Redeemed);
                var pCost = g.Sum(c => c.Prizes.Sum(p => p.Value * p.Awarded));
                var vCost = chVouchers.Where(v => v.Status == VoucherStatus.Redeemed).Sum(v => v.ActualDiscountApplied ?? v.DiscountValue);
                var cost = pCost + vCost;
                var gmv = g.Sum(c => c.EstimatedGmv > 0 ? c.EstimatedGmv : (c.Prizes.Sum(p => p.Value * p.Awarded) * 4m));
                return new
                {
                    channel = g.Key,
                    campaigns = g.Count(),
                    plays = chEntries.Count,
                    wins = chEntries.Count(e => e.Result == PlayResult.Win),
                    vouchersTotal = chVouchers.Count,
                    vouchersRedeemed = chRedeemed,
                    redemptionRatePct = chVouchers.Count > 0 ? Math.Round((chRedeemed / (decimal)chVouchers.Count) * 100m, 1) : 0m,
                    promoCost = cost,
                    estimatedGmv = gmv,
                    roiMultiplier = cost > 0 ? Math.Round(gmv / cost, 2) : 0m
                };
            }).OrderByDescending(x => x.estimatedGmv).ToList();

        var fraudByRule = blocked.GroupBy(b => b.RuleName)
            .Select(g => new { ruleName = g.Key, blockedCount = g.Count(), savedValue = g.Sum(x => x.EstimatedSavedValue) })
            .OrderByDescending(x => x.savedValue)
            .ToList();

        return new
        {
            summary = new
            {
                totalCampaigns = camps.Count,
                liveCampaigns = camps.Count(c => c.IsLiveNow),
                pendingCampaigns = camps.Count(c => c.Status == CampaignStatus.PendingApproval),
                pausedCampaigns = camps.Count(c => c.Status == CampaignStatus.Paused),
                endedCampaigns = camps.Count(c => c.Status == CampaignStatus.Ended),
                totalBudgetCap = totalCap,
                totalBudgetUsed = totalUsed,
                burnRatePct = totalCap > 0 ? Math.Round((totalUsed / totalCap) * 100m, 1) : 0m,
                totalPrizeCost,
                totalVoucherCost,
                totalPromoCost,
                estimatedGmv = totalGmv,
                netRoiMultiplier,
                netRoiPct,
                totalPlays = entries.Count,
                totalWins = entries.Count(e => e.Result == PlayResult.Win),
                winRatePct = entries.Count > 0 ? Math.Round((entries.Count(e => e.Result == PlayResult.Win) / (decimal)entries.Count) * 100m, 1) : 0m,
                totalVouchers = vouchers.Count,
                redeemedVouchers = redeemedAll,
                voucherRedemptionRatePct = vouchers.Count > 0 ? Math.Round((redeemedAll / (decimal)vouchers.Count) * 100m, 1) : 0m,
                blockedFraudCount = blocked.Count,
                blockedFraudSavings = blockedSavings
            },
            campaignRoi = campaignRows,
            byChannel,
            fraudSummary = fraudByRule
        };
    }
}
