using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MiniPromo.Data;
using MiniPromo.Models;
using MiniPromo.Services;
using QRCoder;

namespace MiniPromo.Controllers;

/// <summary>
/// API JSON cho Pure React SPA. Hỗ trợ phân trang 15/25/50, Phê duyệt Chiến dịch,
/// Tự động tạm dừng BudgetCap, Anti-Fraud, Phát hành lô Voucher, Giả lập xếp chồng & Báo cáo ROI BI.
/// </summary>
[Authorize]
[ApiController]
[Route("api/v1")]
[Produces("application/json")]
public class ApiV1Controller(IPromoService svc, ICache cache, ITenantContext tenant) : ControllerBase
{
    [HttpGet("dashboard")]
    public async Task<IActionResult> Dashboard()
    {
        var key = $"promo:dash:{tenant.OrgId}";
        var hit = await cache.GetAsync<DashDto>(key);
        if (hit != null) { Response.Headers["X-Cache"] = "HIT"; return Ok(hit); }
        var d = await svc.DashboardAsync();
        var dto = new DashDto(d.Campaigns, d.Running, d.TotalPlays, d.TotalWins, d.ValueAwarded,
            d.Top.Select(t => new TopDto(t.Campaign.Name, t.Plays, t.Wins, t.ValueAwarded)).ToList(),
            d.PendingApproval, d.Paused, d.BlockedFraudCount);
        await cache.SetAsync(key, dto, TimeSpan.FromSeconds(30));
        Response.Headers["X-Cache"] = "MISS";
        return Ok(dto);
    }

    // ── Campaigns & Approval Workflow ───────────────────────────────────────
    [HttpGet("campaigns")]
    public async Task<IActionResult> Campaigns([FromQuery] string? q = null, [FromQuery] CampaignStatus? status = null, [FromQuery] string? channel = null, [FromQuery] int? page = null, [FromQuery] int? pageSize = null)
    {
        var all = (await svc.CampaignsAsync(q, status, channel)).Select(c =>
        {
            var prizeVal = c.Prizes.Sum(p => p.Value * p.Awarded);
            var used = Math.Max(c.BudgetUsed, prizeVal);
            var burnPct = c.BudgetCap > 0 ? Math.Round(used / c.BudgetCap * 100m, 1) : 0m;
            return new
            {
                c.Id, c.Code, c.Name, c.Description, c.Channel, c.FromDate, c.ToDate,
                c.LoseWeight, c.BudgetCap, budgetUsed = used, burnRatePct = burnPct, c.EstimatedGmv,
                status = (int)c.Status, statusText = Ui.Camp(c.Status).text, statusCss = Ui.Camp(c.Status).css,
                approvalStatus = (int)c.ApprovalStatus, approvalText = Ui.Approval(c.ApprovalStatus).text,
                c.SubmittedBy, c.ApprovedBy, c.RejectReason, c.PauseReason,
                live = c.IsLiveNow, prizes = c.Prizes.Count,
                prizesLeft = c.Prizes.Sum(p => p.Remaining), prizesTotal = c.Prizes.Sum(p => p.Quantity)
            };
        }).ToList();
        return page.HasValue ? Ok(PromoService.Paginate(all, page.Value, pageSize ?? 15)) : Ok(all);
    }

    [HttpGet("campaigns/{id:int}")]
    public async Task<IActionResult> Campaign(int id)
    {
        var c = await svc.GetCampaignAsync(id);
        if (c == null) return NotFound(new { error = "Không tìm thấy chiến dịch." });
        var stat = await svc.StatAsync(id);
        var used = Math.Max(c.BudgetUsed, stat.ValueAwarded + stat.VoucherRedeemedValue);
        return Ok(new
        {
            c.Id, c.Code, c.Name, c.Description, c.Channel, c.FromDate, c.ToDate,
            c.LoseWeight, c.BudgetCap, budgetUsed = used, c.EstimatedGmv,
            burnRatePct = c.BudgetCap > 0 ? Math.Round(used / c.BudgetCap * 100m, 1) : 0m,
            status = (int)c.Status, statusText = Ui.Camp(c.Status).text, statusCss = Ui.Camp(c.Status).css,
            approvalStatus = (int)c.ApprovalStatus, approvalText = Ui.Approval(c.ApprovalStatus).text,
            c.SubmittedBy, c.SubmittedAt, c.ApprovedBy, c.ApprovedAt, c.RejectReason, c.PauseReason,
            c.StackingGroup, c.Priority, live = c.IsLiveNow,
            plays = stat.Plays, wins = stat.Wins, valueAwarded = stat.ValueAwarded, voucherRedeemedValue = stat.VoucherRedeemedValue,
            prizes = c.Prizes.Select(p => new { p.Id, p.Name, p.Tier, p.Value, p.Quantity, p.Awarded, remaining = p.Remaining, p.Weight, p.DailyMaxQuota })
        });
    }

    [AllowAnonymous]
    [HttpGet("campaigns/by-code/{code}")]
    public async Task<IActionResult> CampaignByCode(string code)
    {
        var c = await svc.GetByCodeAsync(code.Trim());
        if (c == null) return NotFound(new { error = $"Không tìm thấy chiến dịch {code}." });
        return Ok(new
        {
            c.Id, c.Code, c.Name, c.Description, c.Channel, c.FromDate, c.ToDate,
            status = (int)c.Status, statusText = Ui.Camp(c.Status).text, statusCss = Ui.Camp(c.Status).css,
            live = c.IsLiveNow, c.PauseReason,
            prizes = c.Prizes.Select(p => new { p.Id, p.Name, p.Tier, p.Value, remaining = p.Remaining, p.Quantity, p.Weight })
        });
    }

    [HttpPost("campaigns")]
    public async Task<IActionResult> CreateCampaign([FromBody] CampaignReq r)
    {
        var (ok, msg, id) = await svc.CreateCampaignAsync(new Campaign
        {
            Code = r.Code ?? "", Name = r.Name, Description = r.Description,
            Channel = string.IsNullOrWhiteSpace(r.Channel) ? "Omnichannel" : r.Channel,
            FromDate = r.FromDate == default ? DateTime.Today : r.FromDate,
            ToDate = r.ToDate == default ? DateTime.Today.AddMonths(1) : r.ToDate,
            LoseWeight = r.LoseWeight < 0 ? 100 : r.LoseWeight,
            BudgetCap = r.BudgetCap < 0 ? 0 : r.BudgetCap,
            EstimatedGmv = r.EstimatedGmv < 0 ? 0 : r.EstimatedGmv,
            StackingGroup = r.StackingGroup ?? "DEFAULT",
            Priority = r.Priority <= 0 ? 100 : r.Priority
        });
        if (ok) await InvalidateDash();
        return ok ? Ok(new { ok, msg, id }) : BadRequest(new { error = msg });
    }

    [HttpPut("campaigns/{id:int}")]
    public async Task<IActionResult> UpdateCampaign(int id, [FromBody] CampaignReq r)
    {
        var (ok, msg) = await svc.UpdateCampaignAsync(id, new Campaign
        {
            Name = r.Name, Description = r.Description,
            Channel = string.IsNullOrWhiteSpace(r.Channel) ? "Omnichannel" : r.Channel,
            FromDate = r.FromDate == default ? DateTime.Today : r.FromDate,
            ToDate = r.ToDate == default ? DateTime.Today.AddMonths(1) : r.ToDate,
            LoseWeight = r.LoseWeight, BudgetCap = r.BudgetCap,
            EstimatedGmv = r.EstimatedGmv, StackingGroup = r.StackingGroup ?? "DEFAULT", Priority = r.Priority
        });
        if (ok) await InvalidateDash();
        return ok ? Ok(new { ok, msg }) : BadRequest(new { error = msg });
    }

    [HttpDelete("campaigns/{id:int}")]
    public async Task<IActionResult> DeleteCampaign(int id)
    {
        var (ok, msg) = await svc.DeleteCampaignAsync(id);
        if (ok) await InvalidateDash();
        return ok ? Ok(new { ok, msg }) : BadRequest(new { error = msg });
    }

    [HttpPost("campaigns/{id:int}/status")]
    public async Task<IActionResult> SetStatus(int id, [FromBody] StatusReq r)
    {
        var (ok, msg) = await svc.SetStatusAsync(id, (CampaignStatus)r.Status);
        if (ok) await InvalidateDash();
        return ok ? Ok(new { ok, msg }) : BadRequest(new { ok, error = msg });
    }

    [HttpPost("campaigns/{id:int}/submit-approval")]
    public async Task<IActionResult> SubmitApproval(int id, [FromBody] ActorReq? r)
    {
        var (ok, msg) = await svc.SubmitApprovalAsync(id, WhoAmI ?? r?.Actor);
        if (ok) await InvalidateDash();
        return ok ? Ok(new { ok, msg }) : BadRequest(new { ok, error = msg });
    }

    [HttpPost("campaigns/{id:int}/approve")]
    public async Task<IActionResult> ApproveCampaign(int id, [FromBody] ActorReq? r)
    {
        var (ok, msg) = await svc.ApproveCampaignAsync(id, WhoAmI ?? r?.Actor);
        if (ok) await InvalidateDash();
        return ok ? Ok(new { ok, msg }) : BadRequest(new { ok, error = msg });
    }

    [HttpPost("campaigns/{id:int}/reject")]
    public async Task<IActionResult> RejectCampaign(int id, [FromBody] ReasonReq? r)
    {
        var (ok, msg) = await svc.RejectCampaignAsync(id, r?.Reason);
        if (ok) await InvalidateDash();
        return ok ? Ok(new { ok, msg }) : BadRequest(new { ok, error = msg });
    }

    [HttpPost("campaigns/{id:int}/pause")]
    public async Task<IActionResult> PauseCampaign(int id, [FromBody] ReasonReq? r)
    {
        var (ok, msg) = await svc.PauseCampaignAsync(id, r?.Reason);
        if (ok) await InvalidateDash();
        return ok ? Ok(new { ok, msg }) : BadRequest(new { ok, error = msg });
    }

    [HttpPost("campaigns/{id:int}/end")]
    public async Task<IActionResult> EndCampaign(int id)
    {
        var (ok, msg) = await svc.EndCampaignAsync(id);
        if (ok) await InvalidateDash();
        return ok ? Ok(new { ok, msg }) : BadRequest(new { ok, error = msg });
    }

    // ── Prizes CRUD ─────────────────────────────────────────────────────────
    [HttpPost("campaigns/{id:int}/prizes")]
    public async Task<IActionResult> AddPrize(int id, [FromBody] PrizeReq r)
    {
        var (ok, msg) = await svc.AddPrizeAsync(new Prize
        {
            CampaignId = id, Name = r.Name, Tier = r.Tier ?? "", Value = r.Value,
            Quantity = r.Quantity, Weight = r.Weight <= 0 ? 1 : r.Weight, DailyMaxQuota = r.DailyMaxQuota
        });
        if (ok) await InvalidateDash();
        return ok ? Ok(new { ok, msg }) : BadRequest(new { error = msg });
    }

    [HttpPut("prizes/{id:int}")]
    public async Task<IActionResult> UpdatePrize(int id, [FromBody] PrizeReq r)
    {
        var (ok, msg) = await svc.UpdatePrizeAsync(id, new Prize
        {
            Name = r.Name, Tier = r.Tier ?? "", Value = r.Value,
            Quantity = r.Quantity, Weight = r.Weight, DailyMaxQuota = r.DailyMaxQuota
        });
        if (ok) await InvalidateDash();
        return ok ? Ok(new { ok, msg }) : BadRequest(new { error = msg });
    }

    [HttpDelete("prizes/{id:int}")]
    public async Task<IActionResult> DeletePrize(int id)
    {
        var (ok, msg) = await svc.DeletePrizeAsync(id);
        if (ok) await InvalidateDash();
        return ok ? Ok(new { ok, msg }) : BadRequest(new { error = msg });
    }

    // ── Entries & Public Play ───────────────────────────────────────────────
    [HttpGet("entries")]
    public async Task<IActionResult> Entries([FromQuery] int? campaignId, [FromQuery] PlayResult? result, [FromQuery] string? q = null, [FromQuery] int? page = null, [FromQuery] int? pageSize = null)
    {
        var all = (await svc.EntriesAsync(campaignId, result, q)).Select(e => new
        {
            e.Id, e.CampaignId, campaign = e.Campaign?.Name, campaignCode = e.Campaign?.Code, e.Code,
            e.CustomerName, e.Phone, e.DeviceFingerprint, e.Channel,
            result = (int)e.Result, win = e.Result == PlayResult.Win, e.PrizeName,
            claim = (int)e.Claim, claimText = Ui.Claim(e.Claim).text, e.ClaimNotes, e.ClaimedAt, e.CreatedAt
        }).ToList();
        return page.HasValue ? Ok(PromoService.Paginate(all, page.Value, pageSize ?? 15)) : Ok(all);
    }

    [HttpPost("entries/{id:int}/claim")]
    public async Task<IActionResult> SetClaim(int id, [FromBody] ClaimReq r)
    {
        var (ok, msg) = await svc.SetClaimAsync(id, (ClaimStatus)r.Status, r.Notes);
        if (ok) await InvalidateDash();
        return ok ? Ok(new { ok, msg }) : BadRequest(new { ok, error = msg });
    }

    [AllowAnonymous]
    [HttpPost("play")]
    public async Task<IActionResult> Play([FromBody] PlayReq r)
    {
        var ip = HttpContext.Connection.RemoteIpAddress?.ToString();
        var o = await svc.PlayAsync(r.CampaignCode ?? "", r.Code ?? "", r.Name, r.Phone, r.DeviceFingerprint, ip, r.Channel);
        if (o.ok) await InvalidateDash();
        return o.ok ? Ok(new { ok = o.ok, msg = o.msg, win = o.win, prize = o.prizeName, value = o.prizeValue })
                    : BadRequest(new { ok = o.ok, error = o.msg });
    }

    // ── Vouchers, Batch Generator & Cart Simulator ──────────────────────────
    [HttpGet("vouchers")]
    public async Task<IActionResult> Vouchers([FromQuery] int? campaignId, [FromQuery] VoucherStatus? status, [FromQuery] string? q = null, [FromQuery] int? page = null, [FromQuery] int? pageSize = null)
    {
        var all = (await svc.VouchersAsync(campaignId, status, q)).Select(v => new
        {
            v.Id, v.CampaignId, campaign = v.Campaign?.Name, campaignCode = v.Campaign?.Code,
            v.BatchId, batchCode = v.Batch?.BatchCode,
            v.Code, discountType = (int)v.DiscountType, v.DiscountValue, v.DiscountPercent, v.MaxDiscountAmount, v.MinOrderAmount, v.IsStackable,
            status = (int)v.Status, statusText = Ui.Voucher(v.Status).text, statusCss = Ui.Voucher(v.Status).css,
            v.RedeemedBy, v.RedeemedPhone, v.RedeemedAt, v.RedeemedOrderRef, v.RedeemedOrderAmount, v.ActualDiscountApplied,
            v.VoidReason, v.ExpiresAt, v.CreatedAt
        }).ToList();
        return page.HasValue ? Ok(PromoService.Paginate(all, page.Value, pageSize ?? 15)) : Ok(all);
    }

    [HttpGet("voucher-batches")]
    public async Task<IActionResult> VoucherBatches([FromQuery] int? campaignId = null, [FromQuery] int? page = null, [FromQuery] int? pageSize = null)
    {
        var all = (await svc.VoucherBatchesAsync(campaignId)).Select(b => new
        {
            b.Id, b.CampaignId, campaign = b.Campaign?.Name, campaignCode = b.Campaign?.Code,
            b.BatchCode, b.BatchName, b.Prefix, discountType = (int)b.DiscountType,
            b.DiscountValue, b.DiscountPercent, b.MaxDiscountAmount, b.MinOrderAmount, b.IsStackable,
            b.TotalGenerated, b.ExpiresAt, b.CreatedBy, b.CreatedAt
        }).ToList();
        return page.HasValue ? Ok(PromoService.Paginate(all, page.Value, pageSize ?? 15)) : Ok(all);
    }

    [HttpPost("voucher-batches/generate")]
    public async Task<IActionResult> GenerateVoucherBatch([FromBody] GenBatchReq r)
    {
        var res = await svc.GenerateVoucherBatchAsync(new VoucherBatchRequest(
            r.CampaignId, r.BatchName, r.Count, r.Prefix,
            (VoucherDiscountType)r.DiscountType, r.DiscountValue, r.DiscountPercent,
            r.MaxDiscountAmount, r.MinOrderAmount, r.IsStackable, r.ExpiresAt, r.CreatedBy));
        if (res.ok) await InvalidateDash();
        return res.ok ? Ok(new { res.ok, res.msg, res.batchId, res.added, res.codes }) : BadRequest(new { res.ok, error = res.msg });
    }

    [HttpPost("campaigns/{id:int}/vouchers/generate")]
    public async Task<IActionResult> GenerateVouchers(int id, [FromBody] GenVoucherReq r)
    {
        var res = await svc.GenerateVoucherBatchAsync(new VoucherBatchRequest(
            id, r.BatchName, r.Count, r.Prefix,
            (VoucherDiscountType)r.DiscountType, r.DiscountValue, r.DiscountPercent,
            r.MaxDiscountAmount, r.MinOrderAmount, r.IsStackable, r.ExpiresAt));
        return res.ok ? Ok(new { res.ok, res.msg, res.added, res.batchId }) : BadRequest(new { res.ok, error = res.msg });
    }

    [HttpPost("vouchers")]
    public async Task<IActionResult> CreateVoucher([FromBody] VoucherReq r)
    {
        var (ok, msg, id) = await svc.CreateVoucherAsync(new Voucher
        {
            CampaignId = r.CampaignId, Code = r.Code ?? "",
            DiscountType = (VoucherDiscountType)r.DiscountType, DiscountValue = r.DiscountValue,
            DiscountPercent = r.DiscountPercent, MaxDiscountAmount = r.MaxDiscountAmount,
            MinOrderAmount = r.MinOrderAmount, IsStackable = r.IsStackable, ExpiresAt = r.ExpiresAt ?? DateTime.Today.AddMonths(1)
        });
        return ok ? Ok(new { ok, msg, id }) : BadRequest(new { error = msg });
    }

    [HttpPut("vouchers/{id:int}")]
    public async Task<IActionResult> UpdateVoucher(int id, [FromBody] VoucherReq r)
    {
        var (ok, msg) = await svc.UpdateVoucherAsync(id, new Voucher
        {
            DiscountType = (VoucherDiscountType)r.DiscountType, DiscountValue = r.DiscountValue,
            DiscountPercent = r.DiscountPercent, MaxDiscountAmount = r.MaxDiscountAmount,
            MinOrderAmount = r.MinOrderAmount, IsStackable = r.IsStackable, ExpiresAt = r.ExpiresAt ?? default
        });
        return ok ? Ok(new { ok, msg }) : BadRequest(new { error = msg });
    }

    [HttpDelete("vouchers/{id:int}")]
    public async Task<IActionResult> DeleteVoucher(int id)
    {
        var (ok, msg) = await svc.DeleteVoucherAsync(id);
        return ok ? Ok(new { ok, msg }) : BadRequest(new { error = msg });
    }

    [HttpPost("vouchers/{id:int}/void")]
    public async Task<IActionResult> VoidVoucher(int id, [FromBody] ReasonReq? r)
    {
        var (ok, msg) = await svc.VoidVoucherAsync(id, r?.Reason);
        if (ok) await InvalidateDash();
        return ok ? Ok(new { ok, msg }) : BadRequest(new { error = msg });
    }

    [HttpPost("vouchers/redeem")]
    public async Task<IActionResult> RedeemVoucher([FromBody] RedeemVoucherReq r)
    {
        var o = await svc.RedeemVoucherAsync(r.CampaignCode ?? "", r.Code ?? "", r.Name, r.Phone, r.OrderAmount, r.OrderRef);
        if (o.ok) await InvalidateDash();
        return o.ok ? Ok(new { o.ok, o.msg, o.code, o.discountValue }) : BadRequest(new { o.ok, error = o.msg });
    }

    [HttpPost("cart/simulate")]
    public async Task<IActionResult> SimulateCart([FromBody] CartSimulateRequest r)
        => Ok(await svc.SimulateCartAsync(r));

    // ── Anti-Fraud Rules & Blocked Logs ─────────────────────────────────────
    [HttpGet("anti-fraud/rules")]
    public async Task<IActionResult> AntiFraudRules([FromQuery] string? q = null, [FromQuery] int? page = null, [FromQuery] int? pageSize = null)
    {
        var all = (await svc.AntiFraudRulesAsync())
            .Where(r => string.IsNullOrWhiteSpace(q) || r.RuleCode.Contains(q, StringComparison.OrdinalIgnoreCase) || r.RuleName.Contains(q, StringComparison.OrdinalIgnoreCase))
            .Select(r => new
            {
                r.Id, r.RuleCode, r.RuleName, ruleType = (int)r.RuleType, ruleTypeText = Ui.FraudType(r.RuleType),
                r.MaxThreshold, r.WindowHours, action = (int)r.Action, actionText = r.Action == AntiFraudAction.Block ? "Chặn (Block)" : "Cảnh báo (Warn)",
                r.IsActive, r.Description, r.UpdatedAt
            }).ToList();
        return page.HasValue ? Ok(PromoService.Paginate(all, page.Value, pageSize ?? 15)) : Ok(all);
    }

    [HttpPost("anti-fraud/rules")]
    public async Task<IActionResult> CreateAntiFraudRule([FromBody] AntiFraudRuleReq r)
    {
        var (ok, msg, id) = await svc.CreateAntiFraudRuleAsync(new AntiFraudRule
        {
            RuleCode = r.RuleCode ?? "", RuleName = r.RuleName ?? "", RuleType = (AntiFraudRuleType)r.RuleType,
            MaxThreshold = r.MaxThreshold, WindowHours = r.WindowHours, Action = (AntiFraudAction)r.Action,
            IsActive = r.IsActive, Description = r.Description
        });
        return ok ? Ok(new { ok, msg, id }) : BadRequest(new { error = msg });
    }

    [HttpPut("anti-fraud/rules/{id:int}")]
    public async Task<IActionResult> UpdateAntiFraudRule(int id, [FromBody] AntiFraudRuleReq r)
    {
        var (ok, msg) = await svc.UpdateAntiFraudRuleAsync(id, new AntiFraudRule
        {
            RuleName = r.RuleName ?? "", RuleType = (AntiFraudRuleType)r.RuleType,
            MaxThreshold = r.MaxThreshold, WindowHours = r.WindowHours, Action = (AntiFraudAction)r.Action,
            IsActive = r.IsActive, Description = r.Description
        });
        return ok ? Ok(new { ok, msg }) : BadRequest(new { error = msg });
    }

    [HttpDelete("anti-fraud/rules/{id:int}")]
    public async Task<IActionResult> DeleteAntiFraudRule(int id)
    {
        var (ok, msg) = await svc.DeleteAntiFraudRuleAsync(id);
        return ok ? Ok(new { ok, msg }) : BadRequest(new { error = msg });
    }

    [HttpGet("anti-fraud/blocked")]
    public async Task<IActionResult> BlockedEntries([FromQuery] string? q = null, [FromQuery] int? page = null, [FromQuery] int? pageSize = null)
    {
        var all = await svc.BlockedEntriesAsync(q);
        return page.HasValue ? Ok(PromoService.Paginate(all, page.Value, pageSize ?? 15)) : Ok(all);
    }

    // ── Orgs Multi-Tenant Switcher & CRUD ───────────────────────────────────
    [HttpGet("orgs")]
    public async Task<IActionResult> Orgs([FromQuery] string? q = null, [FromQuery] int? page = null, [FromQuery] int? pageSize = null)
    {
        var all = (await svc.OrgsAsync())
            .Where(o => AccessRules.IsAdmin(User) || o.Id == tenant.OrgId)
            .Where(o => string.IsNullOrWhiteSpace(q) || o.Name.Contains(q, StringComparison.OrdinalIgnoreCase) || o.Code.Contains(q, StringComparison.OrdinalIgnoreCase))
            .Select(o => new
            {
                o.Id, o.Code, o.Name, o.TaxCode, o.ChannelScope,
                apiKeyMasked = MaskKey(o.ApiKey), o.IsActive, o.CreatedAt, current = o.Id == tenant.OrgId
            }).ToList();
        return page.HasValue ? Ok(PromoService.Paginate(all, page.Value, pageSize ?? 15)) : Ok(new { currentOrgId = tenant.OrgId, items = all });
    }

    [HttpPost("orgs")]
    public async Task<IActionResult> CreateOrg([FromBody] OrgReq r)
    {
        var (ok, msg, org) = await svc.CreateOrgAsync(new Org
        {
            Code = r.Code ?? "", Name = r.Name ?? "", TaxCode = r.TaxCode, ChannelScope = r.ChannelScope
        });
        return ok ? Ok(new { ok, msg, id = org!.Id, apiKeyMasked = MaskKey(org.ApiKey) }) : BadRequest(new { error = msg });
    }

    [HttpPut("orgs/{id:guid}")]
    public async Task<IActionResult> UpdateOrg(Guid id, [FromBody] OrgReq r)
    {
        var (ok, msg, org) = await svc.UpdateOrgAsync(id, new Org
        {
            Code = r.Code ?? "", Name = r.Name ?? "", TaxCode = r.TaxCode, ChannelScope = r.ChannelScope, IsActive = r.IsActive
        });
        return ok ? Ok(new { ok, msg, id = org!.Id }) : BadRequest(new { error = msg });
    }

    [HttpDelete("orgs/{id:guid}")]
    public async Task<IActionResult> DeleteOrg(Guid id)
    {
        var (ok, msg) = await svc.DeleteOrgAsync(id);
        return ok ? Ok(new { ok, msg }) : BadRequest(new { error = msg });
    }

    [HttpPost("orgs/{id:guid}/switch")]
    public async Task<IActionResult> SwitchOrg(Guid id)
    {
        var org = (await svc.OrgsAsync()).FirstOrDefault(o => o.Id == id);
        if (org == null) return NotFound(new { error = "Không tìm thấy tổ chức." });
        var opts = new CookieOptions { IsEssential = true, HttpOnly = false, SameSite = SameSiteMode.Lax, Path = "/", Expires = DateTimeOffset.UtcNow.AddDays(30) };
        Response.Cookies.Append(TenantContext.CookieName, org.ApiKey, opts);
        Response.Cookies.Append("org_name", org.Name, opts);
        return Ok(new { ok = true, msg = $"Đã chuyển sang {org.Name}.", orgId = org.Id, orgName = org.Name });
    }

    [HttpPost("orgs/{id:guid}/rotate-key")]
    public async Task<IActionResult> RotateOrgKey(Guid id)
    {
        var (ok, msg, org) = await svc.RotateOrgKeyAsync(id);
        return ok ? Ok(new { ok, msg, apiKey = org!.ApiKey, apiKeyMasked = MaskKey(org.ApiKey) }) : BadRequest(new { error = msg });
    }

    // ── Reports BI & Public QR ──────────────────────────────────────────────
    [HttpGet("reports/promo-bi")]
    public async Task<IActionResult> PromoBi() => Ok(await svc.PromoBiAsync());

    [AllowAnonymous]
    [HttpGet("public/qr.svg")]
    [Produces("image/svg+xml")]
    public IActionResult QrSvg([FromQuery] string text)
    {
        using var qrGen = new QRCodeGenerator();
        using var qrData = qrGen.CreateQrCode(string.IsNullOrWhiteSpace(text) ? "MINIPROMO" : text, QRCodeGenerator.ECCLevel.M);
        var svg = new SvgQRCode(qrData).GetGraphic(4, "#92400e", "#ffffff", true);
        return Content(svg, "image/svg+xml; charset=utf-8");
    }

    // Tên người duyệt lấy từ phiên đăng nhập, không lấy tên tự khai trong thân yêu cầu.
    private string? WhoAmI => User.FindFirst("name")?.Value ?? User.FindFirst("email")?.Value;

    private Task InvalidateDash() => cache.RemoveByPrefixAsync($"promo:dash:{tenant.OrgId}");
    private static string MaskKey(string key) => string.IsNullOrEmpty(key) ? "" : key.Length <= 8 ? "****" : $"{key[..7]}****{key[^4..]}";
}

public record DashDto(int Campaigns, int Running, int TotalPlays, int TotalWins, decimal ValueAwarded, List<TopDto> Top, int PendingApproval = 0, int Paused = 0, int BlockedFraudCount = 0);
public record TopDto(string Campaign, int Plays, int Wins, decimal ValueAwarded);

public class CampaignReq { public string Name { get; set; } = ""; public string? Code { get; set; } public string? Description { get; set; } public string? Channel { get; set; } public DateTime FromDate { get; set; } public DateTime ToDate { get; set; } public int LoseWeight { get; set; } public decimal BudgetCap { get; set; } public decimal EstimatedGmv { get; set; } public string? StackingGroup { get; set; } public int Priority { get; set; } = 100; }
public class StatusReq { public int Status { get; set; } }
public class ActorReq { public string? Actor { get; set; } }
public class ReasonReq { public string? Reason { get; set; } }
public class PrizeReq { public string Name { get; set; } = ""; public string? Tier { get; set; } public decimal Value { get; set; } public int Quantity { get; set; } public int Weight { get; set; } public int? DailyMaxQuota { get; set; } }
public class ClaimReq { public int Status { get; set; } public string? Notes { get; set; } }
public class PlayReq { public string? CampaignCode { get; set; } public string? Code { get; set; } public string? Name { get; set; } public string? Phone { get; set; } public string? DeviceFingerprint { get; set; } public string? Channel { get; set; } }
public class GenVoucherReq { public string? BatchName { get; set; } public int Count { get; set; } = 10; public string? Prefix { get; set; } public int DiscountType { get; set; } public decimal DiscountValue { get; set; } = 100_000; public decimal DiscountPercent { get; set; } public decimal MaxDiscountAmount { get; set; } public decimal MinOrderAmount { get; set; } public bool IsStackable { get; set; } public DateTime? ExpiresAt { get; set; } }
public class GenBatchReq : GenVoucherReq { public int CampaignId { get; set; } public string? CreatedBy { get; set; } }
public class VoucherReq { public int CampaignId { get; set; } public string? Code { get; set; } public int DiscountType { get; set; } public decimal DiscountValue { get; set; } public decimal DiscountPercent { get; set; } public decimal MaxDiscountAmount { get; set; } public decimal MinOrderAmount { get; set; } public bool IsStackable { get; set; } public DateTime? ExpiresAt { get; set; } }
public class RedeemVoucherReq { public string? CampaignCode { get; set; } public string? Code { get; set; } public string? Name { get; set; } public string? Phone { get; set; } public decimal OrderAmount { get; set; } public string? OrderRef { get; set; } }
public class AntiFraudRuleReq { public string? RuleCode { get; set; } public string? RuleName { get; set; } public int RuleType { get; set; } public int MaxThreshold { get; set; } = 5; public int WindowHours { get; set; } = 24; public int Action { get; set; } public bool IsActive { get; set; } = true; public string? Description { get; set; } }
public class OrgReq { public string? Code { get; set; } public string? Name { get; set; } public string? TaxCode { get; set; } public string? ChannelScope { get; set; } public bool IsActive { get; set; } = true; }
