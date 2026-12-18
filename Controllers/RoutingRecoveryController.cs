using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MiniPromo.Models;
using MiniPromo.Services;
using VinaCore.Core.SavedViews;

namespace MiniPromo.Controllers;

[Authorize]
[ApiController]
[Route("api/v1")]
[Produces("application/json")]
public class RoutingRecoveryController(
    IRoutingRecoveryService svc,
    VinaSavedViewStore savedViewStore) : ControllerBase
{
    // ── Pre-Qualification Promo Routing Forms ───────────────────────────────
    [HttpGet("routing-forms")]
    public async Task<IActionResult> ListRoutingForms(
        [FromQuery] string? q = null,
        [FromQuery] int? campaignId = null,
        [FromQuery] int? page = null,
        [FromQuery] int? pageSize = null,
        CancellationToken ct = default)
    {
        var items = await svc.ListRoutingFormsAsync(q, campaignId, ct);
        return page.HasValue
            ? Ok(PromoService.Paginate(items, page.Value, pageSize ?? 15))
            : Ok(new { items, totalCount = items.Count });
    }

    [HttpPost("routing-forms")]
    public async Task<IActionResult> UpsertRoutingForm([FromBody] UpsertRoutingFormRequest req, CancellationToken ct)
    {
        var (ok, msg, form) = await svc.UpsertRoutingFormAsync(req, ct);
        return ok ? Ok(new { ok, msg, form }) : BadRequest(new { ok, error = msg });
    }

    [HttpPost("routing-forms/{id:int}/evaluate")]
    public async Task<IActionResult> EvaluateRoutingForm(int id, [FromBody] EvaluateRoutingFormRequest req, CancellationToken ct)
    {
        var (ok, msg, result) = await svc.EvaluateRoutingFormAsync(id, req, ct);
        return ok ? Ok(new { ok, msg, result }) : BadRequest(new { ok, error = msg });
    }

    // ── Weighted Round-Robin Assignment Policies & Picker ───────────────────
    [HttpGet("assignment-policies")]
    public async Task<IActionResult> ListAssignmentPolicies(
        [FromQuery] string? q = null,
        [FromQuery] int? page = null,
        [FromQuery] int? pageSize = null,
        CancellationToken ct = default)
    {
        var policies = await svc.ListAssignmentPoliciesAsync(q, ct);
        var items = policies.Select(p => new
        {
            p.Id,
            p.PolicyCode,
            p.PolicyName,
            p.CampaignId,
            p.Channel,
            p.Strategy,
            p.RoundRobinCursor,
            p.IsActive,
            p.UpdatedAt,
            members = p.Members.OrderBy(m => m.Id).Select(m => new
            {
                m.Id,
                m.AgentCode,
                m.AgentName,
                m.AgentEmail,
                m.TeamName,
                m.Weight,
                m.CurrentWeight,
                m.MaxDailyCapacity,
                m.AssignedToday,
                m.TotalAssigned,
                m.IsAvailable,
                m.LastAssignedAt
            }).ToList()
        }).ToList();

        return page.HasValue
            ? Ok(PromoService.Paginate(items, page.Value, pageSize ?? 15))
            : Ok(new { items, totalCount = items.Count });
    }

    [HttpPost("assignment-policies")]
    public async Task<IActionResult> UpsertAssignmentPolicy([FromBody] UpsertAssignmentPolicyRequest req, CancellationToken ct)
    {
        var (ok, msg, policy) = await svc.UpsertAssignmentPolicyAsync(req, ct);
        if (!ok || policy == null) return BadRequest(new { ok, error = msg });

        return Ok(new
        {
            ok,
            msg,
            policy = new
            {
                policy.Id,
                policy.PolicyCode,
                policy.PolicyName,
                policy.CampaignId,
                policy.Channel,
                policy.Strategy,
                policy.RoundRobinCursor,
                policy.IsActive,
                members = policy.Members.OrderBy(m => m.Id).Select(m => new
                {
                    m.Id,
                    m.AgentCode,
                    m.AgentName,
                    m.AgentEmail,
                    m.TeamName,
                    m.Weight,
                    m.CurrentWeight,
                    m.MaxDailyCapacity,
                    m.AssignedToday,
                    m.TotalAssigned,
                    m.IsAvailable
                }).ToList()
            }
        });
    }

    [HttpPost("assignments/round-robin/next")]
    public async Task<IActionResult> PickNextRoundRobin([FromBody] RoundRobinPickRequest req, CancellationToken ct)
    {
        var (ok, msg, assignment) = await svc.PickNextRoundRobinAsync(req, ct);
        return ok ? Ok(new { ok, msg, assignment }) : BadRequest(new { ok, error = msg });
    }

    // ── Assignment Queue & No-Show Auto-Recovery / Re-engagement ────────────
    [HttpGet("bookings")]
    public async Task<IActionResult> ListBookings(
        [FromQuery] string? q = null,
        [FromQuery] string? status = null,
        [FromQuery] int? campaignId = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 15,
        CancellationToken ct = default)
    {
        var all = await svc.ListBookingsAsync(q, status, campaignId, ct);
        return Ok(PromoService.Paginate(all, page, pageSize));
    }

    [HttpPost("bookings/{id:int}/mark-noshow")]
    public async Task<IActionResult> MarkBookingNoShow(int id, [FromBody] MarkNoShowRequest? req, CancellationToken ct)
    {
        var (ok, msg, booking, recovery) = await svc.MarkBookingNoShowAsync(id, req, ct);
        return ok ? Ok(new { ok, msg, booking, recovery }) : BadRequest(new { ok, error = msg });
    }

    [HttpPost("bookings/{id:int}/redeem")]
    public async Task<IActionResult> MarkBookingRedeemed(int id, CancellationToken ct)
    {
        var (ok, msg, booking) = await svc.MarkBookingRedeemedAsync(id, ct);
        return ok ? Ok(new { ok, msg, booking }) : BadRequest(new { ok, error = msg });
    }

    [HttpPost("campaigns/{id:int}/reengage-noshow")]
    public async Task<IActionResult> ReengageCampaignNoShow(int id, [FromBody] ReengageNoShowRequest? req, CancellationToken ct)
    {
        var (ok, msg, result) = await svc.ReengageCampaignNoShowAsync(id, req, ct);
        return ok ? Ok(new { ok, msg, result }) : BadRequest(new { ok, error = msg });
    }

    [HttpGet("reengagements")]
    public async Task<IActionResult> ListReengagements(
        [FromQuery] int? campaignId = null,
        [FromQuery] string? status = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 15,
        CancellationToken ct = default)
    {
        var all = await svc.ListReengagementsAsync(campaignId, status, ct);
        return Ok(PromoService.Paginate(all, page, pageSize));
    }

    [HttpPost("reengagements/{id:int}/advance")]
    public async Task<IActionResult> AdvanceReengagement(int id, [FromBody] AdvanceReengagementRequest? req, CancellationToken ct)
    {
        var (ok, msg, item) = await svc.AdvanceReengagementAsync(id, req, ct);
        return ok ? Ok(new { ok, msg, item }) : BadRequest(new { ok, error = msg });
    }

    // ── SavedView Awareness alongside UseVinaCorePlatform() ───────────────
    [HttpGet("saved-views/catalog")]
    public async Task<IActionResult> SavedViewsCatalog([FromQuery] string? screenKey = null, CancellationToken ct = default)
    {
        var owner = User.FindFirstValue("sub")
            ?? User.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? User.FindFirstValue("email")
            ?? "anonymous";
        var effectiveScreen = string.IsNullOrWhiteSpace(screenKey) ? "campaigns" : screenKey.Trim();
        var userSaved = await savedViewStore.ListAsync(owner, "minipromo", effectiveScreen, ct);
        return Ok(new
        {
            appCode = "minipromo",
            screenKey = effectiveScreen,
            supportedScreens = new[] { "campaigns", "vouchers", "entries", "rules", "routing-forms", "bookings" },
            savedViews = userSaved,
            count = userSaved.Count
        });
    }
}
