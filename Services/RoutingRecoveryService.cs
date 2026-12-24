using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using MiniPromo.Data;
using MiniPromo.Models;

namespace MiniPromo.Services;

public sealed record UpsertRoutingFormRequest(
    int? Id,
    string? FormCode,
    string? FormName,
    int CampaignId,
    string? Description,
    string? Channel,
    string? FieldsJson,
    string? RulesJson,
    int? DefaultPolicyId,
    bool IsActive = true);

public sealed record EvaluateRoutingFormRequest(
    string? CustomerName,
    string? CustomerPhone,
    decimal EstimatedOrderValue,
    int Quantity = 1,
    string? CustomerTier = null,
    string? Channel = null,
    Dictionary<string, object?>? Answers = null);

public sealed record PoolMemberInput(
    string? AgentCode,
    string? AgentName,
    string? AgentEmail,
    string? TeamName,
    int Weight = 1,
    int MaxDailyCapacity = 50,
    bool IsAvailable = true);

public sealed record UpsertAssignmentPolicyRequest(
    int? Id,
    string? PolicyCode,
    string? PolicyName,
    int? CampaignId,
    string? Channel,
    string? Strategy,
    bool IsActive = true,
    List<PoolMemberInput>? Members = null);

public sealed record RoundRobinPickRequest(
    int? PolicyId,
    string? PolicyCode,
    int? BookingId = null,
    string? CustomerName = null,
    string? CustomerPhone = null);

public sealed record MarkNoShowRequest(
    string? Reason,
    string? Channel = "Zalo OA",
    bool AutoQueueRecovery = true);

public sealed record ReengageNoShowRequest(
    string? Channel = "Zalo OA",
    decimal RecoveryDiscountValue = 100_000m,
    int ExtendDays = 7,
    bool AutoCreateRecoveryVoucher = true,
    int? SequenceStep = 1);

public sealed record AdvanceReengagementRequest(string? Action = "send");

public interface IRoutingRecoveryService
{
    Task<List<RoutingForm>> ListRoutingFormsAsync(string? q = null, int? campaignId = null, CancellationToken ct = default);
    Task<(bool ok, string msg, RoutingForm? form)> UpsertRoutingFormAsync(UpsertRoutingFormRequest req, CancellationToken ct = default);
    Task<(bool ok, string msg, object? result)> EvaluateRoutingFormAsync(int formId, EvaluateRoutingFormRequest req, CancellationToken ct = default);

    Task<List<AssignmentPolicy>> ListAssignmentPoliciesAsync(string? q = null, CancellationToken ct = default);
    Task<(bool ok, string msg, AssignmentPolicy? policy)> UpsertAssignmentPolicyAsync(UpsertAssignmentPolicyRequest req, CancellationToken ct = default);
    Task<(bool ok, string msg, object? assignment)> PickNextRoundRobinAsync(RoundRobinPickRequest req, CancellationToken ct = default);

    Task<List<PromoBookingAssignment>> ListBookingsAsync(string? q = null, string? status = null, int? campaignId = null, CancellationToken ct = default);
    Task<(bool ok, string msg, PromoBookingAssignment? booking, NoShowRecoveryLog? recovery)> MarkBookingNoShowAsync(int bookingId, MarkNoShowRequest? req, CancellationToken ct = default);
    Task<(bool ok, string msg, PromoBookingAssignment? booking)> MarkBookingRedeemedAsync(int bookingId, CancellationToken ct = default);

    Task<(bool ok, string msg, object? result)> ReengageCampaignNoShowAsync(int campaignId, ReengageNoShowRequest? req, CancellationToken ct = default);
    Task<List<NoShowRecoveryLog>> ListReengagementsAsync(int? campaignId = null, string? status = null, CancellationToken ct = default);
    Task<(bool ok, string msg, NoShowRecoveryLog? item)> AdvanceReengagementAsync(int id, AdvanceReengagementRequest? req, CancellationToken ct = default);
}

public class RoutingRecoveryService(
    AppDbContext db,
    ITenantContext? tenant,
    ILogger<RoutingRecoveryService> logger) : IRoutingRecoveryService
{
    private const string SafeAlphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
    private static readonly JsonSerializerOptions JsonOpts = new(JsonSerializerDefaults.Web);

    private Guid CurrentOrgId => tenant?.OrgId ?? TenantContext.DefaultOrgId;

    private static string GenCode(string prefix, int len = 6)
    {
        Span<char> chars = stackalloc char[len];
        for (var i = 0; i < len; i++) chars[i] = SafeAlphabet[RandomNumberGenerator.GetInt32(SafeAlphabet.Length)];
        return $"{prefix}-{new string(chars)}";
    }

    // ── 1. Pre-Qualification Promo Routing Forms ────────────────────────────
    public async Task<List<RoutingForm>> ListRoutingFormsAsync(string? q = null, int? campaignId = null, CancellationToken ct = default)
    {
        var query = db.RoutingForms.AsNoTracking().AsQueryable();
        if (campaignId.HasValue && campaignId.Value > 0)
            query = query.Where(x => x.CampaignId == campaignId.Value);

        var list = await query.OrderByDescending(x => x.UpdatedAt).ToListAsync(ct);
        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = q.Trim();
            list = list.Where(x =>
                x.FormCode.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                x.FormName.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                x.CampaignCode.Contains(term, StringComparison.OrdinalIgnoreCase)).ToList();
        }
        return list;
    }

    public async Task<(bool ok, string msg, RoutingForm? form)> UpsertRoutingFormAsync(UpsertRoutingFormRequest req, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(req.FormName))
            return (false, "Cần nhập tên Form định tuyến (FormName).", null);

        var campaign = await db.Campaigns.AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == req.CampaignId, ct)
            ?? await db.Campaigns.AsNoTracking().OrderBy(c => c.Id).FirstOrDefaultAsync(ct);

        if (campaign == null)
            return (false, "Chưa có chiến dịch khuyến mãi để liên kết Routing Form.", null);

        var code = string.IsNullOrWhiteSpace(req.FormCode)
            ? GenCode("RF", 5)
            : req.FormCode.Trim().ToUpperInvariant();

        var existing = req.Id.HasValue && req.Id.Value > 0
            ? await db.RoutingForms.FirstOrDefaultAsync(x => x.Id == req.Id.Value, ct)
            : await db.RoutingForms.FirstOrDefaultAsync(x => x.FormCode == code, ct);

        if (existing == null)
        {
            var form = new RoutingForm
            {
                OrgId = CurrentOrgId,
                FormCode = code,
                FormName = req.FormName.Trim(),
                CampaignId = campaign.Id,
                CampaignCode = campaign.Code,
                Description = req.Description?.Trim(),
                Channel = string.IsNullOrWhiteSpace(req.Channel) ? campaign.Channel : req.Channel.Trim(),
                FieldsJson = string.IsNullOrWhiteSpace(req.FieldsJson) ? "[]" : req.FieldsJson.Trim(),
                RulesJson = string.IsNullOrWhiteSpace(req.RulesJson) ? "[]" : req.RulesJson.Trim(),
                DefaultPolicyId = req.DefaultPolicyId,
                IsActive = req.IsActive,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            };
            db.RoutingForms.Add(form);
            await db.SaveChangesAsync(ct);
            return (true, $"Đã tạo Form định tuyến {form.FormCode}.", form);
        }

        existing.FormName = req.FormName.Trim();
        existing.CampaignId = campaign.Id;
        existing.CampaignCode = campaign.Code;
        existing.Description = req.Description?.Trim();
        existing.Channel = string.IsNullOrWhiteSpace(req.Channel) ? campaign.Channel : req.Channel.Trim();
        if (!string.IsNullOrWhiteSpace(req.FieldsJson)) existing.FieldsJson = req.FieldsJson.Trim();
        if (!string.IsNullOrWhiteSpace(req.RulesJson)) existing.RulesJson = req.RulesJson.Trim();
        existing.DefaultPolicyId = req.DefaultPolicyId;
        existing.IsActive = req.IsActive;
        existing.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        return (true, $"Đã cập nhật Form định tuyến {existing.FormCode}.", existing);
    }

    private sealed class RoutingRuleSpec
    {
        public string? Name { get; set; }
        public decimal MinOrderValue { get; set; }
        public int MinQty { get; set; }
        public string? CustomerTier { get; set; }
        public string? Channel { get; set; }
        public int? PolicyId { get; set; }
        public string? QualifiedTier { get; set; }
        public decimal AutoIssueVoucherValue { get; set; }
    }

    public async Task<(bool ok, string msg, object? result)> EvaluateRoutingFormAsync(int formId, EvaluateRoutingFormRequest req, CancellationToken ct = default)
    {
        var form = await db.RoutingForms.FirstOrDefaultAsync(x => x.Id == formId, ct);
        if (form == null)
            return (false, "Không tìm thấy Form định tuyến.", null);
        if (!form.IsActive)
            return (false, $"Form {form.FormCode} đang tạm ngưng hoạt động.", null);

        var customerName = string.IsNullOrWhiteSpace(req.CustomerName) ? "Khách hàng đăng ký" : req.CustomerName.Trim();
        var customerPhone = string.IsNullOrWhiteSpace(req.CustomerPhone) ? "0900000000" : req.CustomerPhone.Trim();
        var tier = string.IsNullOrWhiteSpace(req.CustomerTier) ? "Standard" : req.CustomerTier.Trim();
        var channel = string.IsNullOrWhiteSpace(req.Channel) ? form.Channel : req.Channel.Trim();

        List<RoutingRuleSpec> rules = new();
        try
        {
            if (!string.IsNullOrWhiteSpace(form.RulesJson))
                rules = JsonSerializer.Deserialize<List<RoutingRuleSpec>>(form.RulesJson, JsonOpts) ?? new();
        }
        catch (JsonException ex)
        {
            logger.LogWarning(ex, "Invalid RulesJson on RoutingForm {FormId}", form.Id);
        }

        RoutingRuleSpec? matchedRule = null;
        foreach (var rule in rules)
        {
            var orderOk = req.EstimatedOrderValue >= rule.MinOrderValue;
            var qtyOk = req.Quantity >= Math.Max(0, rule.MinQty);
            var tierOk = string.IsNullOrWhiteSpace(rule.CustomerTier) ||
                         string.Equals(rule.CustomerTier.Trim(), tier, StringComparison.OrdinalIgnoreCase);
            var chOk = string.IsNullOrWhiteSpace(rule.Channel) ||
                       string.Equals(rule.Channel.Trim(), channel, StringComparison.OrdinalIgnoreCase);

            if (orderOk && qtyOk && tierOk && chOk)
            {
                matchedRule = rule;
                break;
            }
        }

        // If no explicit rules exist, fall back to positive order qualification threshold
        var qualified = matchedRule != null || (rules.Count == 0 && req.EstimatedOrderValue > 0);
        var score = CalculateQualificationScore(req.EstimatedOrderValue, req.Quantity, tier, qualified);

        form.SubmissionCount += 1;
        if (qualified) form.QualifiedCount += 1;
        form.UpdatedAt = DateTime.UtcNow;

        var policyId = matchedRule?.PolicyId ?? form.DefaultPolicyId;
        AgentAssignmentPoolMember? pickedAgent = null;
        AssignmentPolicy? usedPolicy = null;

        if (qualified)
        {
            (usedPolicy, pickedAgent) = await PickMemberInternalAsync(policyId, null, ct);
        }

        string? issuedVoucherCode = null;
        if (qualified && matchedRule?.AutoIssueVoucherValue > 0)
        {
            issuedVoucherCode = GenCode(form.CampaignCode.Length >= 3 ? form.CampaignCode[..3].ToUpperInvariant() : "PRM", 5);
            db.Vouchers.Add(new Voucher
            {
                OrgId = CurrentOrgId,
                CampaignId = form.CampaignId,
                Code = issuedVoucherCode,
                DiscountType = VoucherDiscountType.FixedAmount,
                DiscountValue = matchedRule.AutoIssueVoucherValue,
                MinOrderAmount = Math.Max(0m, matchedRule.MinOrderValue * 0.5m),
                IsStackable = true,
                StackingGroup = "VOUCHER",
                Status = VoucherStatus.Unused,
                RedeemedBy = customerName,
                RedeemedPhone = customerPhone,
                ExpiresAt = DateTime.UtcNow.AddDays(14),
                CreatedAt = DateTime.UtcNow
            });
        }

        var booking = new PromoBookingAssignment
        {
            OrgId = CurrentOrgId,
            BookingCode = GenCode("BK", 6),
            CampaignId = form.CampaignId,
            CampaignCode = form.CampaignCode,
            RoutingFormId = form.Id,
            PolicyId = usedPolicy?.Id ?? policyId,
            AssignedMemberId = pickedAgent?.Id,
            AssignedAgentCode = pickedAgent?.AgentCode,
            AssignedAgentName = pickedAgent?.AgentName,
            CustomerName = customerName,
            CustomerPhone = customerPhone,
            CustomerTier = matchedRule?.QualifiedTier ?? tier,
            EstimatedOrderValue = req.EstimatedOrderValue,
            VoucherCode = issuedVoucherCode,
            ScheduledAt = DateTime.UtcNow.AddHours(24),
            Status = qualified ? "Assigned" : "Disqualified",
            QualificationScore = score,
            AnswersJson = JsonSerializer.Serialize(new
            {
                req.EstimatedOrderValue,
                req.Quantity,
                CustomerTier = tier,
                Channel = channel,
                req.Answers
            }, JsonOpts),
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };
        db.PromoBookingAssignments.Add(booking);
        await db.SaveChangesAsync(ct);

        var verdictMsg = qualified
            ? pickedAgent != null
                ? $"Đạt điều kiện ({matchedRule?.Name ?? "Tiêu chuẩn"}) · Phân bổ cho {pickedAgent.AgentName} ({pickedAgent.AgentCode})."
                : $"Đạt điều kiện ({matchedRule?.Name ?? "Tiêu chuẩn"}) · Đã đưa vào hàng đợi phân bổ."
            : "Chưa đạt ngưỡng đơn hàng tối thiểu hoặc điều kiện phân khúc của Form.";

        return (true, verdictMsg, new
        {
            qualified,
            qualificationScore = score,
            matchedRule = matchedRule?.Name,
            qualifiedTier = matchedRule?.QualifiedTier ?? tier,
            formId = form.Id,
            formCode = form.FormCode,
            campaignId = form.CampaignId,
            campaignCode = form.CampaignCode,
            issuedVoucherCode,
            policyCode = usedPolicy?.PolicyCode,
            assignedAgent = pickedAgent == null ? null : new
            {
                pickedAgent.Id,
                pickedAgent.AgentCode,
                pickedAgent.AgentName,
                pickedAgent.TeamName,
                pickedAgent.Weight,
                pickedAgent.AssignedToday,
                pickedAgent.TotalAssigned
            },
            booking = new
            {
                booking.Id,
                booking.BookingCode,
                booking.Status,
                booking.CustomerName,
                booking.CustomerPhone,
                booking.EstimatedOrderValue,
                booking.VoucherCode,
                booking.ScheduledAt
            }
        });
    }

    private static int CalculateQualificationScore(decimal orderValue, int qty, string tier, bool qualified)
    {
        var score = 20;
        if (orderValue >= 10_000_000m) score += 45;
        else if (orderValue >= 2_000_000m) score += 35;
        else if (orderValue >= 500_000m) score += 20;
        if (qty >= 10) score += 15;
        else if (qty >= 3) score += 8;
        if (string.Equals(tier, "VIP", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(tier, "B2B", StringComparison.OrdinalIgnoreCase))
            score += 20;
        if (!qualified) score = Math.Min(score, 45);
        return Math.Clamp(score, 0, 100);
    }

    // ── 2. Weighted Round-Robin Sales Assignment Pool ───────────────────────
    public async Task<List<AssignmentPolicy>> ListAssignmentPoliciesAsync(string? q = null, CancellationToken ct = default)
    {
        var list = await db.AssignmentPolicies.AsNoTracking()
            .Include(p => p.Members)
            .OrderBy(p => p.Id)
            .ToListAsync(ct);

        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = q.Trim();
            list = list.Where(p =>
                p.PolicyCode.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                p.PolicyName.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                p.Members.Any(m => m.AgentName.Contains(term, StringComparison.OrdinalIgnoreCase))).ToList();
        }
        return list;
    }

    public async Task<(bool ok, string msg, AssignmentPolicy? policy)> UpsertAssignmentPolicyAsync(UpsertAssignmentPolicyRequest req, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(req.PolicyName))
            return (false, "Cần nhập tên chính sách phân bổ (PolicyName).", null);

        var code = string.IsNullOrWhiteSpace(req.PolicyCode)
            ? GenCode("RR", 5)
            : req.PolicyCode.Trim().ToUpperInvariant();

        var existing = req.Id.HasValue && req.Id.Value > 0
            ? await db.AssignmentPolicies.Include(p => p.Members).FirstOrDefaultAsync(p => p.Id == req.Id.Value, ct)
            : await db.AssignmentPolicies.Include(p => p.Members).FirstOrDefaultAsync(p => p.PolicyCode == code, ct);

        if (existing == null)
        {
            existing = new AssignmentPolicy
            {
                OrgId = CurrentOrgId,
                PolicyCode = code,
                PolicyName = req.PolicyName.Trim(),
                CampaignId = req.CampaignId,
                Channel = string.IsNullOrWhiteSpace(req.Channel) ? "Omnichannel" : req.Channel.Trim(),
                Strategy = string.IsNullOrWhiteSpace(req.Strategy) ? "WeightedRoundRobin" : req.Strategy.Trim(),
                IsActive = req.IsActive,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            };
            db.AssignmentPolicies.Add(existing);
            await db.SaveChangesAsync(ct);
        }
        else
        {
            existing.PolicyName = req.PolicyName.Trim();
            existing.CampaignId = req.CampaignId;
            existing.Channel = string.IsNullOrWhiteSpace(req.Channel) ? existing.Channel : req.Channel.Trim();
            existing.Strategy = string.IsNullOrWhiteSpace(req.Strategy) ? existing.Strategy : req.Strategy.Trim();
            existing.IsActive = req.IsActive;
            existing.UpdatedAt = DateTime.UtcNow;
        }

        if (req.Members != null)
        {
            var incomingCodes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var m in req.Members)
            {
                if (string.IsNullOrWhiteSpace(m.AgentName)) continue;
                var aCode = string.IsNullOrWhiteSpace(m.AgentCode)
                    ? GenCode("AGT", 4)
                    : m.AgentCode.Trim().ToUpperInvariant();
                incomingCodes.Add(aCode);

                var cur = existing.Members.FirstOrDefault(x => x.AgentCode.Equals(aCode, StringComparison.OrdinalIgnoreCase));
                if (cur == null)
                {
                    existing.Members.Add(new AgentAssignmentPoolMember
                    {
                        OrgId = CurrentOrgId,
                        PolicyId = existing.Id,
                        AgentCode = aCode,
                        AgentName = m.AgentName.Trim(),
                        AgentEmail = m.AgentEmail?.Trim(),
                        TeamName = string.IsNullOrWhiteSpace(m.TeamName) ? "Sales Promo" : m.TeamName.Trim(),
                        Weight = Math.Clamp(m.Weight, 1, 100),
                        MaxDailyCapacity = Math.Clamp(m.MaxDailyCapacity, 1, 1000),
                        IsAvailable = m.IsAvailable
                    });
                }
                else
                {
                    cur.AgentName = m.AgentName.Trim();
                    cur.AgentEmail = m.AgentEmail?.Trim();
                    cur.TeamName = string.IsNullOrWhiteSpace(m.TeamName) ? cur.TeamName : m.TeamName.Trim();
                    cur.Weight = Math.Clamp(m.Weight, 1, 100);
                    cur.MaxDailyCapacity = Math.Clamp(m.MaxDailyCapacity, 1, 1000);
                    cur.IsAvailable = m.IsAvailable;
                }
            }

            if (incomingCodes.Count > 0)
            {
                var toRemove = existing.Members.Where(x => !incomingCodes.Contains(x.AgentCode)).ToList();
                if (toRemove.Count > 0) db.AgentAssignmentPoolMembers.RemoveRange(toRemove);
            }
        }

        await db.SaveChangesAsync(ct);
        return (true, $"Đã lưu chính sách phân bổ {existing.PolicyCode} ({existing.Members.Count} nhân sự).", existing);
    }

    public async Task<(bool ok, string msg, object? assignment)> PickNextRoundRobinAsync(RoundRobinPickRequest req, CancellationToken ct = default)
    {
        var (policy, member) = await PickMemberInternalAsync(req.PolicyId, req.PolicyCode, ct);
        if (policy == null)
            return (false, "Không tìm thấy chính sách Round-Robin phù hợp đang kích hoạt.", null);
        if (member == null)
            return (false, $"Tất cả nhân sự trong pool {policy.PolicyCode} đều đang bận hoặc đã đạt giới hạn công suất ngày.", null);

        PromoBookingAssignment? updatedBooking = null;
        if (req.BookingId.HasValue && req.BookingId.Value > 0)
        {
            updatedBooking = await db.PromoBookingAssignments.FirstOrDefaultAsync(b => b.Id == req.BookingId.Value, ct);
            if (updatedBooking != null)
            {
                updatedBooking.PolicyId = policy.Id;
                updatedBooking.AssignedMemberId = member.Id;
                updatedBooking.AssignedAgentCode = member.AgentCode;
                updatedBooking.AssignedAgentName = member.AgentName;
                updatedBooking.Status = "Assigned";
                updatedBooking.UpdatedAt = DateTime.UtcNow;
            }
        }
        else if (!string.IsNullOrWhiteSpace(req.CustomerName) || !string.IsNullOrWhiteSpace(req.CustomerPhone))
        {
            var campId = policy.CampaignId ?? await db.Campaigns.Select(c => c.Id).FirstOrDefaultAsync(ct);
            var campCode = await db.Campaigns.Where(c => c.Id == campId).Select(c => c.Code).FirstOrDefaultAsync(ct) ?? "MINIPROMO";
            updatedBooking = new PromoBookingAssignment
            {
                OrgId = CurrentOrgId,
                BookingCode = GenCode("BK", 6),
                CampaignId = campId,
                CampaignCode = campCode,
                PolicyId = policy.Id,
                AssignedMemberId = member.Id,
                AssignedAgentCode = member.AgentCode,
                AssignedAgentName = member.AgentName,
                CustomerName = string.IsNullOrWhiteSpace(req.CustomerName) ? "Khách hàng Round-Robin" : req.CustomerName.Trim(),
                CustomerPhone = string.IsNullOrWhiteSpace(req.CustomerPhone) ? "0900000000" : req.CustomerPhone.Trim(),
                CustomerTier = "Standard",
                EstimatedOrderValue = 0m,
                ScheduledAt = DateTime.UtcNow.AddHours(24),
                Status = "Assigned",
                QualificationScore = 70,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            };
            db.PromoBookingAssignments.Add(updatedBooking);
        }

        await db.SaveChangesAsync(ct);

        return (true, $"Đã phân bổ lượt tiếp theo cho {member.AgentName} ({member.AgentCode}, trọng số {member.Weight}).", new
        {
            policyId = policy.Id,
            policyCode = policy.PolicyCode,
            roundRobinCursor = policy.RoundRobinCursor,
            selectedAgent = new
            {
                member.Id,
                member.AgentCode,
                member.AgentName,
                member.TeamName,
                member.Weight,
                member.CurrentWeight,
                member.AssignedToday,
                member.TotalAssigned,
                member.MaxDailyCapacity
            },
            booking = updatedBooking == null ? null : new
            {
                updatedBooking.Id,
                updatedBooking.BookingCode,
                updatedBooking.CustomerName,
                updatedBooking.Status
            }
        });
    }

    private async Task<(AssignmentPolicy? policy, AgentAssignmentPoolMember? picked)> PickMemberInternalAsync(
        int? policyId,
        string? policyCode,
        CancellationToken ct)
    {
        IQueryable<AssignmentPolicy> query = db.AssignmentPolicies.Include(p => p.Members);
        AssignmentPolicy? policy = null;

        if (policyId.HasValue && policyId.Value > 0)
            policy = await query.FirstOrDefaultAsync(p => p.Id == policyId.Value && p.IsActive, ct);
        else if (!string.IsNullOrWhiteSpace(policyCode))
        {
            var code = policyCode.Trim().ToUpperInvariant();
            policy = await query.FirstOrDefaultAsync(p => p.PolicyCode == code && p.IsActive, ct);
        }
        else
            policy = await query.Where(p => p.IsActive).OrderBy(p => p.Id).FirstOrDefaultAsync(ct);

        if (policy == null) return (null, null);

        var eligible = policy.Members
            .Where(m => m.IsAvailable && m.Weight > 0 && (m.MaxDailyCapacity <= 0 || m.AssignedToday < m.MaxDailyCapacity))
            .OrderBy(m => m.Id)
            .ToList();

        if (eligible.Count == 0) return (policy, null);

        if (string.Equals(policy.Strategy, "LeastLoaded", StringComparison.OrdinalIgnoreCase))
        {
            var least = eligible.OrderBy(m => m.AssignedToday).ThenBy(m => m.TotalAssigned).ThenBy(m => m.Id).First();
            least.AssignedToday += 1;
            least.TotalAssigned += 1;
            least.LastAssignedAt = DateTime.UtcNow;
            policy.RoundRobinCursor += 1;
            policy.UpdatedAt = DateTime.UtcNow;
            return (policy, least);
        }

        // Smooth Weighted Round-Robin (deterministic across requests)
        var totalWeight = eligible.Sum(m => m.Weight);
        foreach (var m in eligible)
            m.CurrentWeight += m.Weight;

        var best = eligible
            .OrderByDescending(m => m.CurrentWeight)
            .ThenBy(m => m.TotalAssigned)
            .ThenBy(m => m.Id)
            .First();

        best.CurrentWeight -= totalWeight;
        best.AssignedToday += 1;
        best.TotalAssigned += 1;
        best.LastAssignedAt = DateTime.UtcNow;
        policy.RoundRobinCursor += 1;
        policy.UpdatedAt = DateTime.UtcNow;

        return (policy, best);
    }

    // ── 3. Bookings & No-Show Auto-Recovery / Re-engagement Sequence ────────
    public async Task<List<PromoBookingAssignment>> ListBookingsAsync(string? q = null, string? status = null, int? campaignId = null, CancellationToken ct = default)
    {
        var query = db.PromoBookingAssignments.AsNoTracking().AsQueryable();
        if (campaignId.HasValue && campaignId.Value > 0)
            query = query.Where(x => x.CampaignId == campaignId.Value);
        if (!string.IsNullOrWhiteSpace(status))
        {
            var st = status.Trim();
            query = query.Where(x => x.Status == st);
        }

        var list = await query.OrderByDescending(x => x.CreatedAt).ToListAsync(ct);
        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = q.Trim();
            list = list.Where(x =>
                x.BookingCode.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                x.CustomerName.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                x.CustomerPhone.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                (x.VoucherCode != null && x.VoucherCode.Contains(term, StringComparison.OrdinalIgnoreCase)) ||
                (x.AssignedAgentName != null && x.AssignedAgentName.Contains(term, StringComparison.OrdinalIgnoreCase))).ToList();
        }
        return list;
    }

    public async Task<(bool ok, string msg, PromoBookingAssignment? booking, NoShowRecoveryLog? recovery)> MarkBookingNoShowAsync(
        int bookingId,
        MarkNoShowRequest? req,
        CancellationToken ct = default)
    {
        var booking = await db.PromoBookingAssignments.FirstOrDefaultAsync(b => b.Id == bookingId, ct);
        if (booking == null)
            return (false, "Không tìm thấy lượt đặt hẹn / phân bổ khách hàng.", null, null);

        if (string.Equals(booking.Status, "Redeemed", StringComparison.OrdinalIgnoreCase))
            return (false, $"Lượt {booking.BookingCode} đã đổi ưu đãi, không thể đánh dấu No-Show.", booking, null);

        var now = DateTime.UtcNow;
        booking.Status = "NoShow";
        booking.NoShowReason = string.IsNullOrWhiteSpace(req?.Reason)
            ? "Khách không đến nhận tư vấn / chưa đổi voucher đúng hạn"
            : req!.Reason!.Trim();
        booking.NoShowMarkedAt = now;
        booking.UpdatedAt = now;

        NoShowRecoveryLog? recovery = null;
        if (req?.AutoQueueRecovery ?? true)
        {
            recovery = await db.NoShowRecoveryLogs.FirstOrDefaultAsync(
                r => r.BookingId == booking.Id && r.Status == "Queued", ct);

            if (recovery == null)
            {
                var recoveryCode = GenCode("REC", 5);
                var channel = string.IsNullOrWhiteSpace(req?.Channel) ? "Zalo OA" : req!.Channel!.Trim();
                recovery = new NoShowRecoveryLog
                {
                    OrgId = CurrentOrgId,
                    CampaignId = booking.CampaignId,
                    CampaignCode = booking.CampaignCode,
                    BookingId = booking.Id,
                    VoucherCode = booking.VoucherCode,
                    CustomerName = booking.CustomerName,
                    CustomerPhone = booking.CustomerPhone,
                    AssignedAgentCode = booking.AssignedAgentCode,
                    TriggerReason = "BookingNoShow",
                    SequenceStep = 1,
                    Channel = channel,
                    RecoveryVoucherCode = recoveryCode,
                    Status = "Queued",
                    MessagePreview = $"Chào {booking.CustomerName}, lịch ưu đãi {booking.CampaignCode} vừa quá hạn. Tặng mã khôi phục {recoveryCode} để đặt lại lịch nhận ưu đãi.",
                    ScheduledSendAt = now.AddMinutes(10),
                    CreatedAt = now
                };
                db.NoShowRecoveryLogs.Add(recovery);
            }
        }

        await db.SaveChangesAsync(ct);
        return (true, $"Đã đánh dấu No-Show cho {booking.BookingCode} và đưa vào chuỗi chăm sóc lại.", booking, recovery);
    }

    public async Task<(bool ok, string msg, PromoBookingAssignment? booking)> MarkBookingRedeemedAsync(int bookingId, CancellationToken ct = default)
    {
        var booking = await db.PromoBookingAssignments.FirstOrDefaultAsync(b => b.Id == bookingId, ct);
        if (booking == null)
            return (false, "Không tìm thấy lượt phân bổ.", null);

        var now = DateTime.UtcNow;
        var updated = await db.PromoBookingAssignments.Where(b => b.Id == bookingId && b.Status != "Redeemed")
            .ExecuteUpdateAsync(s => s.SetProperty(b => b.Status, "Redeemed").SetProperty(b => b.UpdatedAt, now), ct);
        if (updated != 1) return (false, $"{booking.BookingCode} đã được đổi ưu đãi trước đó.", booking);
        await db.Entry(booking).ReloadAsync(ct);

        var openLogs = await db.NoShowRecoveryLogs
            .Where(l => l.BookingId == booking.Id && (l.Status == "Queued" || l.Status == "Sent"))
            .ToListAsync(ct);
        foreach (var log in openLogs)
            log.Status = "Converted";

        await db.SaveChangesAsync(ct);
        return (true, $"Đã xác nhận {booking.BookingCode} hoàn tất đổi ưu đãi.", booking);
    }

    public async Task<(bool ok, string msg, object? result)> ReengageCampaignNoShowAsync(
        int campaignId,
        ReengageNoShowRequest? req,
        CancellationToken ct = default)
    {
        var campaign = await db.Campaigns.AsNoTracking().FirstOrDefaultAsync(c => c.Id == campaignId, ct);
        if (campaign == null)
            return (false, "Không tìm thấy chiến dịch khuyến mãi.", null);

        var now = DateTime.UtcNow;
        var channel = string.IsNullOrWhiteSpace(req?.Channel) ? "Zalo OA" : req!.Channel!.Trim();
        var discountVal = req?.RecoveryDiscountValue > 0 ? req.RecoveryDiscountValue : 100_000m;
        var extendDays = Math.Clamp(req?.ExtendDays ?? 7, 1, 60);
        var autoCreateVoucher = req?.AutoCreateRecoveryVoucher ?? true;
        var seqStep = Math.Clamp(req?.SequenceStep ?? 1, 1, 3);

        // 1. Auto-detect overdue Assigned bookings in this campaign -> promote to NoShow
        var overdueBookings = await db.PromoBookingAssignments
            .Where(b => b.CampaignId == campaignId && b.Status == "Assigned" && b.ScheduledAt < now)
            .ToListAsync(ct);
        foreach (var ob in overdueBookings)
        {
            ob.Status = "NoShow";
            ob.NoShowReason = "Tự động đánh dấu No-Show: Quá thời hạn đổi voucher";
            ob.NoShowMarkedAt = now;
            ob.UpdatedAt = now;
        }

        // 2. Collect all NoShow bookings in campaign
        var noShowBookings = await db.PromoBookingAssignments
            .Where(b => b.CampaignId == campaignId && b.Status == "NoShow")
            .ToListAsync(ct);

        // 3. Collect Expired or overdue Unused vouchers in campaign
        var unredeemedVouchers = await db.Vouchers
            .AsNoTracking()
            .Where(v => v.CampaignId == campaignId &&
                        (v.Status == VoucherStatus.Expired || (v.Status == VoucherStatus.Unused && v.ExpiresAt < now)))
            .ToListAsync(ct);

        var existingBookingIds = (await db.NoShowRecoveryLogs.AsNoTracking()
            .Where(l => l.CampaignId == campaignId && l.BookingId != null && l.Status != "Cancelled")
            .Select(l => l.BookingId!.Value)
            .ToListAsync(ct)).ToHashSet();

        var existingVoucherIds = (await db.NoShowRecoveryLogs.AsNoTracking()
            .Where(l => l.CampaignId == campaignId && l.VoucherId != null && l.Status != "Cancelled")
            .Select(l => l.VoucherId!.Value)
            .ToListAsync(ct)).ToHashSet();

        var createdLogs = new List<NoShowRecoveryLog>();

        foreach (var bk in noShowBookings)
        {
            if (existingBookingIds.Contains(bk.Id)) continue;

            var recCode = await CreateRecoveryVoucherIfEnabledAsync(
                autoCreateVoucher, campaign.Id, campaign.Code, discountVal, extendDays, bk.CustomerName, bk.CustomerPhone, ct);

            var log = new NoShowRecoveryLog
            {
                OrgId = CurrentOrgId,
                CampaignId = campaign.Id,
                CampaignCode = campaign.Code,
                BookingId = bk.Id,
                VoucherCode = bk.VoucherCode,
                CustomerName = bk.CustomerName,
                CustomerPhone = bk.CustomerPhone,
                AssignedAgentCode = bk.AssignedAgentCode,
                TriggerReason = "BookingNoShow",
                SequenceStep = seqStep,
                Channel = channel,
                RecoveryVoucherCode = recCode,
                Status = "Queued",
                MessagePreview = $"[Bước {seqStep}] Chào {bk.CustomerName}, ưu đãi {campaign.Name} đang chờ bạn! Dùng mã khôi phục {recCode ?? bk.VoucherCode} (hạn +{extendDays} ngày).",
                ScheduledSendAt = now.AddMinutes(5),
                CreatedAt = now
            };
            bk.Status = "Reengaged";
            bk.UpdatedAt = now;
            db.NoShowRecoveryLogs.Add(log);
            createdLogs.Add(log);
            existingBookingIds.Add(bk.Id);
        }

        foreach (var v in unredeemedVouchers)
        {
            if (existingVoucherIds.Contains(v.Id)) continue;

            var custName = string.IsNullOrWhiteSpace(v.RedeemedBy) ? $"Khách mã {v.Code}" : v.RedeemedBy!;
            var custPhone = string.IsNullOrWhiteSpace(v.RedeemedPhone) ? "0900000000" : v.RedeemedPhone!;
            var recCode = await CreateRecoveryVoucherIfEnabledAsync(
                autoCreateVoucher, campaign.Id, campaign.Code, Math.Max(discountVal, v.DiscountValue), extendDays, custName, custPhone, ct);

            var reason = v.Status == VoucherStatus.Expired ? "ExpiredVoucher" : "UnredeemedNoShow";
            var log = new NoShowRecoveryLog
            {
                OrgId = CurrentOrgId,
                CampaignId = campaign.Id,
                CampaignCode = campaign.Code,
                VoucherId = v.Id,
                VoucherCode = v.Code,
                CustomerName = custName,
                CustomerPhone = custPhone,
                TriggerReason = reason,
                SequenceStep = seqStep,
                Channel = channel,
                RecoveryVoucherCode = recCode,
                Status = "Queued",
                MessagePreview = $"[Bước {seqStep}] Voucher {v.Code} ({campaign.Code}) đã hết hạn/chưa sử dụng. Hệ thống tự động cấp mã gia hạn {recCode ?? v.Code} hiệu lực {extendDays} ngày.",
                ScheduledSendAt = now.AddMinutes(5),
                CreatedAt = now
            };
            db.NoShowRecoveryLogs.Add(log);
            createdLogs.Add(log);
            existingVoucherIds.Add(v.Id);
        }

        await db.SaveChangesAsync(ct);

        var totalQueue = await db.NoShowRecoveryLogs.AsNoTracking()
            .CountAsync(l => l.CampaignId == campaignId, ct);

        return (true,
            createdLogs.Count > 0
                ? $"Đã kích hoạt chuỗi re-engagement cho {createdLogs.Count} trường hợp No-Show / Voucher hết hạn trong chiến dịch {campaign.Code}."
                : $"Không có thêm No-Show / Voucher hết hạn mới cần đưa vào hàng đợi cho {campaign.Code}.",
            new
            {
                campaignId = campaign.Id,
                campaignCode = campaign.Code,
                queuedCount = createdLogs.Count,
                totalRecoveryQueue = totalQueue,
                items = createdLogs.Select(x => new
                {
                    x.Id,
                    x.TriggerReason,
                    x.SequenceStep,
                    x.Channel,
                    x.CustomerName,
                    x.CustomerPhone,
                    x.VoucherCode,
                    x.RecoveryVoucherCode,
                    x.Status,
                    x.MessagePreview
                }).ToList()
            });
    }

    private async Task<string?> CreateRecoveryVoucherIfEnabledAsync(
        bool enabled,
        int campaignId,
        string campaignCode,
        decimal discountValue,
        int extendDays,
        string customerName,
        string customerPhone,
        CancellationToken ct)
    {
        if (!enabled) return null;
        var prefix = campaignCode.Length >= 3 ? campaignCode[..3].ToUpperInvariant() : "PRM";
        var code = GenCode($"REC-{prefix}", 4);
        while (await db.Vouchers.AsNoTracking().AnyAsync(v => v.CampaignId == campaignId && v.Code == code, ct))
        {
            code = GenCode($"REC-{prefix}", 4);
        }

        db.Vouchers.Add(new Voucher
        {
            OrgId = CurrentOrgId,
            CampaignId = campaignId,
            Code = code,
            DiscountType = VoucherDiscountType.FixedAmount,
            DiscountValue = discountValue,
            MinOrderAmount = discountValue * 3m,
            IsStackable = true,
            StackingGroup = "VOUCHER",
            Status = VoucherStatus.Unused,
            RedeemedBy = customerName,
            RedeemedPhone = customerPhone,
            ExpiresAt = DateTime.UtcNow.AddDays(extendDays),
            CreatedAt = DateTime.UtcNow
        });
        return code;
    }

    public async Task<List<NoShowRecoveryLog>> ListReengagementsAsync(int? campaignId = null, string? status = null, CancellationToken ct = default)
    {
        var query = db.NoShowRecoveryLogs.AsNoTracking().AsQueryable();
        if (campaignId.HasValue && campaignId.Value > 0)
            query = query.Where(x => x.CampaignId == campaignId.Value);
        if (!string.IsNullOrWhiteSpace(status))
        {
            var st = status.Trim();
            query = query.Where(x => x.Status == st);
        }
        return await query.OrderByDescending(x => x.CreatedAt).ToListAsync(ct);
    }

    public async Task<(bool ok, string msg, NoShowRecoveryLog? item)> AdvanceReengagementAsync(
        int id,
        AdvanceReengagementRequest? req,
        CancellationToken ct = default)
    {
        var log = await db.NoShowRecoveryLogs.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (log == null)
            return (false, "Không tìm thấy bản ghi chuỗi chăm sóc No-Show.", null);

        var action = (req?.Action ?? "send").Trim().ToLowerInvariant();
        if (action == "convert")
        {
            log.Status = "Converted";
            log.SentAt ??= DateTime.UtcNow;
            if (log.BookingId.HasValue)
            {
                var bk = await db.PromoBookingAssignments.FirstOrDefaultAsync(b => b.Id == log.BookingId.Value, ct);
                if (bk != null)
                {
                    bk.Status = "Recovered";
                    bk.UpdatedAt = DateTime.UtcNow;
                }
            }
            await db.SaveChangesAsync(ct);
            return (true, $"Đã đánh dấu khôi phục thành công khách {log.CustomerName}.", log);
        }

        if (action == "cancel")
        {
            log.Status = "Cancelled";
            await db.SaveChangesAsync(ct);
            return (true, "Đã hủy lượt gửi re-engagement.", log);
        }

        if (log.Status == "Queued")
        {
            log.Status = "Sent";
            log.SentAt = DateTime.UtcNow;
        }
        else if (log.SequenceStep < 3)
        {
            log.SequenceStep += 1;
            log.Channel = log.SequenceStep == 2 ? "SMS + Voucher" : "Sales Callback";
            log.SentAt = DateTime.UtcNow;
            log.MessagePreview = $"[Bước {log.SequenceStep}] Chăm sóc lại {log.CustomerName} ({log.CampaignCode}) qua {log.Channel} · Mã {log.RecoveryVoucherCode ?? log.VoucherCode}.";
        }

        await db.SaveChangesAsync(ct);
        return (true, $"Đã ghi nhận bước {log.SequenceStep} ({log.Channel}) cho {log.CustomerName}. Ứng dụng chưa nối kênh gửi tin, nhân viên cần tự gửi cho khách.", log);
    }
}
