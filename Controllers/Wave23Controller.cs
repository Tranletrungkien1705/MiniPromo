using ClosedXML.Excel;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MiniPromo.Data;
using MiniPromo.Models;
using MiniPromo.Services;
using System.Security.Cryptography;

namespace MiniPromo.Controllers;

[Authorize]
[ApiController]
[Route("api/v1")]
[Produces("application/json")]
public class Wave23Controller(AppDbContext db, ITenantContext tenant) : ControllerBase
{
    private const string SafeAlphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";

    private static string GenSerial(string prefix)
    {
        Span<char> chars = stackalloc char[6];
        for (var i = 0; i < 6; i++) chars[i] = SafeAlphabet[RandomNumberGenerator.GetInt32(SafeAlphabet.Length)];
        return $"{prefix}-{new string(chars)}";
    }

    private static byte[] BuildXlsx(string sheetName, string[] headers, IReadOnlyList<string[]> rows)
    {
        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add(sheetName.Length > 31 ? sheetName[..31] : sheetName);
        for (var c = 0; c < headers.Length; c++)
        {
            var cell = ws.Cell(1, c + 1);
            cell.Value = headers[c];
            cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#B45309");
            cell.Style.Font.FontColor = XLColor.White;
            cell.Style.Font.Bold = true;
            ws.Column(c + 1).Width = Math.Clamp(headers[c].Length + 8, 12, 34);
        }
        for (var r = 0; r < rows.Count; r++)
        {
            for (var c = 0; c < headers.Length; c++)
                ws.Cell(r + 2, c + 1).Value = c < rows[r].Length ? rows[r][c] : "";
        }
        ws.Columns().AdjustToContents(1, 50);
        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    private static byte[] BuildPdf(string title, string subtitle, List<string> headers, List<double> weights, List<IReadOnlyList<string>> rows)
    {
        using var pdf = new LowMemPdfWriter("MINIPROMO ENTERPRISE", title, subtitle, $"Ngày in: {DateTime.Now:dd/MM/yyyy HH:mm}", "MiniPromo · Nghị định 81/2018 & 128/2024", true);
        pdf.AddTable(headers, weights, rows, "Chưa có dữ liệu.");
        return pdf.Finish();
    }

    // =========================================================================
    // 1. PROMOTION RULES + STACKING MATRIX + CART CONFLICT RESOLVER
    // =========================================================================
    [HttpGet("rules")]
    public async Task<IActionResult> ListRules([FromQuery] string? q = null, [FromQuery] int page = 1, [FromQuery] int pageSize = 15)
    {
        var all = await db.PromotionRules.AsNoTracking().OrderByDescending(x => x.Priority).ToListAsync();
        if (!string.IsNullOrWhiteSpace(q))
        {
            var t = q.Trim();
            all = all.Where(x => x.RuleCode.Contains(t, StringComparison.OrdinalIgnoreCase) || x.RuleName.Contains(t, StringComparison.OrdinalIgnoreCase)).ToList();
        }
        return Ok(PromoService.Paginate(all, page, pageSize));
    }

    [HttpPost("rules")]
    public async Task<IActionResult> UpsertRule([FromBody] PromotionRule dto)
    {
        var code = (dto.RuleCode ?? "").Trim().ToUpperInvariant();
        if (string.IsNullOrWhiteSpace(code) || string.IsNullOrWhiteSpace(dto.RuleName))
            return BadRequest(new { error = "Cần RuleCode và RuleName." });
        var existing = await db.PromotionRules.FirstOrDefaultAsync(x => x.RuleCode == code);
        if (existing == null)
        {
            dto.Id = 0;
            dto.RuleCode = code;
            dto.OrgId = tenant.OrgId;
            if (dto.CampaignId <= 0)
                dto.CampaignId = await db.Campaigns.Select(c => c.Id).FirstOrDefaultAsync();
            db.PromotionRules.Add(dto);
            await db.SaveChangesAsync();
            return Ok(dto);
        }
        existing.RuleName = dto.RuleName.Trim();
        existing.TriggerType = dto.TriggerType;
        existing.MinOrderAmount = dto.MinOrderAmount;
        existing.MinQty = Math.Max(1, dto.MinQty);
        existing.TargetTier = dto.TargetTier;
        existing.DiscountType = dto.DiscountType;
        existing.DiscountValue = dto.DiscountValue;
        existing.DiscountPercent = dto.DiscountPercent;
        existing.MaxDiscountAmount = dto.MaxDiscountAmount;
        existing.StackingGroup = dto.StackingGroup;
        existing.StackingPolicy = dto.StackingPolicy;
        existing.Priority = dto.Priority;
        existing.IsConcentratedPromo = dto.IsConcentratedPromo;
        existing.IsActive = dto.IsActive;
        await db.SaveChangesAsync();
        return Ok(existing);
    }

    [HttpDelete("rules/{id:int}")]
    public async Task<IActionResult> DeleteRule(int id)
    {
        var r = await db.PromotionRules.FirstOrDefaultAsync(x => x.Id == id);
        if (r == null) return NotFound();
        db.PromotionRules.Remove(r);
        await db.SaveChangesAsync();
        return Ok(new { ok = true });
    }

    [HttpGet("stacking-matrix")]
    public async Task<IActionResult> ListStackingMatrix() =>
        Ok(await db.StackingMatrices.AsNoTracking().OrderBy(x => x.MatrixCode).ToListAsync());

    [HttpPost("stacking-matrix")]
    public async Task<IActionResult> UpsertStackingMatrix([FromBody] StackingMatrix dto)
    {
        var code = (dto.MatrixCode ?? "").Trim().ToUpperInvariant();
        if (string.IsNullOrWhiteSpace(code)) return BadRequest(new { error = "Cần MatrixCode." });
        var ex = await db.StackingMatrices.FirstOrDefaultAsync(x => x.MatrixCode == code);
        if (ex == null)
        {
            dto.Id = 0; dto.MatrixCode = code; dto.OrgId = tenant.OrgId;
            db.StackingMatrices.Add(dto);
            await db.SaveChangesAsync();
            return Ok(dto);
        }
        ex.PrimaryGroup = dto.PrimaryGroup;
        ex.SecondaryGroup = dto.SecondaryGroup;
        ex.Compatibility = dto.Compatibility;
        ex.Reason = dto.Reason;
        ex.IsActive = dto.IsActive;
        await db.SaveChangesAsync();
        return Ok(ex);
    }

    [HttpDelete("stacking-matrix/{id:int}")]
    public async Task<IActionResult> DeleteStackingMatrix(int id)
    {
        var m = await db.StackingMatrices.FirstOrDefaultAsync(x => x.Id == id);
        if (m == null) return NotFound();
        db.StackingMatrices.Remove(m);
        await db.SaveChangesAsync();
        return Ok(new { ok = true });
    }

    [HttpPost("cart/evaluate")]
    public async Task<IActionResult> EvaluateCart([FromBody] CartEvalReq req)
    {
        var orderAmt = Math.Max(0, req.OrderAmount);
        var qty = Math.Max(1, req.TotalQty);
        var codes = (req.VoucherCodes ?? []).Where(c => !string.IsNullOrWhiteSpace(c)).Select(c => c.Trim().ToUpperInvariant()).Distinct().ToList();
        var vouchers = await db.Vouchers.AsNoTracking().Include(v => v.Campaign).Where(v => codes.Contains(v.Code)).ToListAsync();
        var rules = await db.PromotionRules.AsNoTracking().Where(r => r.IsActive).ToListAsync();
        var matrices = await db.StackingMatrices.AsNoTracking().Where(m => m.IsActive).ToListAsync();
        var capPct = req.IsConcentratedPromo ? 100m : 50m; // NĐ 81/2018 & 128/2024: 50% cap unless concentrated promo

        var candidates = new List<(string Code, string Name, string Group, bool Stackable, int Priority, decimal Discount, string Source)>();
        var rejections = new List<object>();

        foreach (var rule in rules.OrderByDescending(r => r.Priority))
        {
            if (orderAmt < rule.MinOrderAmount || qty < rule.MinQty)
            {
                rejections.Add(new { code = rule.RuleCode, name = rule.RuleName, group = rule.StackingGroup, reason = $"Chưa đạt ngưỡng MinOrder ({rule.MinOrderAmount:N0}đ) hoặc SL ({rule.MinQty})" });
                continue;
            }
            if (!string.IsNullOrWhiteSpace(rule.TargetTier) && !string.Equals(rule.TargetTier, req.CustomerTier, StringComparison.OrdinalIgnoreCase) && req.CustomerTier != "ALL")
            {
                rejections.Add(new { code = rule.RuleCode, name = rule.RuleName, group = rule.StackingGroup, reason = $"Chỉ áp dụng cho hạng {rule.TargetTier}" });
                continue;
            }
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
                rejections.Add(new { code = v.Code, name = v.Campaign?.Name ?? "Voucher", group = v.StackingGroup, reason = $"Không đủ điều kiện hoặc đã dùng/hết hạn" });
                continue;
            }
            var disc = v.DiscountType == VoucherDiscountType.Percent && v.DiscountPercent > 0
                ? Math.Round(orderAmt * v.DiscountPercent / 100m, 0)
                : v.DiscountValue;
            if (v.MaxDiscountAmount > 0) disc = Math.Min(disc, v.MaxDiscountAmount);
            candidates.Add((v.Code, v.Campaign?.Name ?? "Voucher", v.StackingGroup, v.IsStackable, 80, disc, "Voucher"));
        }

        // Resolve StackingMatrix conflicts
        var ordered = req.PolicyMode == "HighestPriority"
            ? candidates.OrderByDescending(c => c.Priority).ThenByDescending(c => c.Discount).ToList()
            : candidates.OrderByDescending(c => c.Discount).ThenByDescending(c => c.Priority).ToList();

        var applied = new List<AppliedPromoDto>();
        var appliedGroups = new List<string>();
        decimal totalDisc = 0m;
        var capLimitVnd = Math.Round(orderAmt * capPct / 100m, 0);
        bool conflictDetected = false;

        foreach (var cand in ordered)
        {
            var blockedByMatrix = matrices.FirstOrDefault(m =>
                m.Compatibility == "Blocked" &&
                ((m.PrimaryGroup == cand.Group && appliedGroups.Contains(m.SecondaryGroup)) ||
                 (m.SecondaryGroup == cand.Group && appliedGroups.Contains(m.PrimaryGroup))));
            if (blockedByMatrix != null)
            {
                conflictDetected = true;
                rejections.Add(new { code = cand.Code, name = cand.Name, group = cand.Group, reason = $"Xung đột StackingMatrix ({blockedByMatrix.MatrixCode}): {blockedByMatrix.Reason}" });
                continue;
            }
            if (!cand.Stackable && applied.Count > 0)
            {
                conflictDetected = true;
                rejections.Add(new { code = cand.Code, name = cand.Name, group = cand.Group, reason = "Chính sách Độc quyền (Exclusive), không cộng dồn thêm." });
                continue;
            }
            if (applied.Count > 0 && ordered.Any(x => applied.Any(a => a.Code == x.Code) && !x.Stackable))
            {
                conflictDetected = true;
                rejections.Add(new { code = cand.Code, name = cand.Name, group = cand.Group, reason = "Đã áp dụng ưu đãi Độc quyền có giá trị cao hơn." });
                continue;
            }

            var remainingCap = Math.Max(0, capLimitVnd - totalDisc);
            var take = Math.Min(remainingCap, cand.Discount);
            if (take <= 0)
            {
                rejections.Add(new { code = cand.Code, name = cand.Name, group = cand.Group, reason = $"Chạm trần khuyến mãi {capPct:0}% theo NĐ 81/2018." });
                continue;
            }
            totalDisc += take;
            appliedGroups.Add(cand.Group);
            applied.Add(new AppliedPromoDto(cand.Code, cand.Name, cand.Group, cand.Source, take, cand.Discount));
        }

        var finalAmt = Math.Max(0, orderAmt - totalDisc);
        var effPct = orderAmt > 0 ? Math.Round(totalDisc / orderAmt * 100m, 2) : 0m;
        return Ok(new
        {
            orderAmount = orderAmt,
            totalDiscount = totalDisc,
            finalAmount = finalAmt,
            effectiveDiscountPct = effPct,
            decree81MaxCapPct = capPct,
            capApplied = effPct >= capPct,
            conflictDetected,
            applied = applied.Select(a => new { code = a.Code, name = a.Name, group = a.Group, source = a.Source, discountApplied = a.DiscountApplied, requestedDiscount = a.RequestedDiscount }).ToList(),
            rejections
        });
    }

    [HttpGet("rules/export.xlsx")]
    public async Task<IActionResult> ExportRulesXlsx()
    {
        var rules = await db.PromotionRules.AsNoTracking().OrderByDescending(x => x.Priority).ToListAsync();
        var rows = rules.Select(r => new[] { r.RuleCode, r.RuleName, r.TriggerType, $"{r.MinOrderAmount:N0}", r.DiscountType == VoucherDiscountType.Percent ? $"{r.DiscountPercent}%" : $"{r.DiscountValue:N0}đ", r.StackingGroup, r.StackingPolicy, r.Priority.ToString() }).ToList();
        return File(BuildXlsx("PromotionRules", new[] { "Mã Rule", "Tên quy tắc", "Điều kiện", "Đơn tối thiểu", "Ưu đãi", "Nhóm Stack", "Chính sách", "Ưu tiên" }, rows),
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"minipromo-rules-{DateTime.Now:yyyyMMdd}.xlsx");
    }

    [HttpGet("rules/export.pdf")]
    public async Task<IActionResult> ExportRulesPdf()
    {
        var rules = await db.PromotionRules.AsNoTracking().OrderByDescending(x => x.Priority).ToListAsync();
        var rows = rules.Select(r => (IReadOnlyList<string>)new[] { r.RuleCode, r.RuleName, r.TriggerType, $"{r.MinOrderAmount:N0}đ", r.DiscountType == VoucherDiscountType.Percent ? $"{r.DiscountPercent}%" : $"{r.DiscountValue:N0}đ", r.StackingGroup, r.StackingPolicy }).ToList();
        return File(BuildPdf("MA TRẬN QUY TẮC & XẾP CHỒNG KHUYẾN MÃI", $"Tổng {rules.Count} Promotion Rules", new() { "Mã Rule", "Tên quy tắc", "Trigger", "Đơn tối thiểu", "Giảm", "Nhóm", "Policy" }, new() { 1.2, 2.5, 1.0, 1.2, 1.0, 1.1, 1.0 }, rows),
            "application/pdf", $"minipromo-rules-{DateTime.Now:yyyyMMdd}.pdf");
    }

    // =========================================================================
    // 2. FLASH SALE INVENTORY LOCK + BUNDLES + SERIAL BATCH GENERATOR
    // =========================================================================
    [HttpGet("flash-sales")]
    public async Task<IActionResult> ListFlashSales()
    {
        var slots = await db.FlashSaleSlots.AsNoTracking().Include(s => s.Items).OrderByDescending(s => s.StartAt).ToListAsync();
        var reservations = await db.StockReservations.AsNoTracking().OrderByDescending(r => r.CreatedAt).Take(50).ToListAsync();
        return Ok(new
        {
            slots = slots.Select(s => new
            {
                s.Id, s.CampaignId, s.SlotCode, s.SlotName, s.StartAt, s.EndAt, s.MaxOrderQtyPerUser, s.Status,
                items = s.Items.Select(i => new { i.Id, i.SlotId, i.SkuCode, i.SkuName, i.OriginalPrice, i.FlashPrice, i.AllocatedQuota, i.SoldQty, i.ReservedQty, remainingQty = i.RemainingQty })
            }),
            reservations
        });
    }

    [HttpPost("flash-sales")]
    public async Task<IActionResult> CreateFlashSaleSlot([FromBody] FlashSaleSlot dto)
    {
        var code = (dto.SlotCode ?? "").Trim().ToUpperInvariant();
        if (string.IsNullOrWhiteSpace(code) || string.IsNullOrWhiteSpace(dto.SlotName))
            return BadRequest(new { error = "Cần SlotCode và SlotName." });
        dto.Id = 0; dto.OrgId = tenant.OrgId; dto.SlotCode = code;
        if (dto.CampaignId <= 0) dto.CampaignId = await db.Campaigns.Select(c => c.Id).FirstOrDefaultAsync();
        db.FlashSaleSlots.Add(dto);
        await db.SaveChangesAsync();
        return Ok(dto);
    }

    [HttpPost("flash-sales/{slotId:int}/items")]
    public async Task<IActionResult> AddFlashSaleItem(int slotId, [FromBody] FlashSaleItem dto)
    {
        var slot = await db.FlashSaleSlots.FirstOrDefaultAsync(x => x.Id == slotId);
        if (slot == null) return NotFound();
        dto.Id = 0; dto.OrgId = tenant.OrgId; dto.SlotId = slotId;
        dto.SkuCode = (dto.SkuCode ?? "").Trim().ToUpperInvariant();
        if (dto.SkuCode == "" || dto.FlashPrice < 0 || dto.OriginalPrice < dto.FlashPrice || dto.AllocatedQuota <= 0)
            return BadRequest(new { error = "Cần mã hàng, số suất lớn hơn 0 và giá flash không cao hơn giá gốc." });
        dto.SoldQty = dto.ReservedQty = 0;
        db.FlashSaleItems.Add(dto);
        await db.SaveChangesAsync();
        return Ok(dto);
    }

    private async Task ExpireReservationAsync(StockReservation rsv, DateTime now)
    {
        rsv.Status = "Expired";
        var expItem = await db.FlashSaleItems.Include(i => i.Slot).FirstOrDefaultAsync(i => i.Id == rsv.ItemId);
        if (expItem != null)
            expItem.ReservedQty = Math.Max(0, expItem.ReservedQty - rsv.Qty);

        var campaignId = expItem?.Slot?.CampaignId
            ?? await db.FlashSaleSlots.Where(s => s.Id == rsv.SlotId).Select(s => (int?)s.CampaignId).FirstOrDefaultAsync();
        if (campaignId.HasValue)
        {
            var expCamp = await db.Campaigns.FirstOrDefaultAsync(c => c.Id == campaignId.Value);
            if (expCamp != null)
            {
                expCamp.BudgetReserved = Math.Max(0, expCamp.BudgetReserved - rsv.DiscountApplied);
                db.BudgetLedgers.Add(new BudgetLedger
                {
                    OrgId = tenant.OrgId,
                    CampaignId = expCamp.Id,
                    CampaignCode = expCamp.Code,
                    EntryType = "Expire",
                    RefCode = rsv.ReservationId,
                    Amount = rsv.DiscountApplied,
                    BalanceAfter = Math.Max(0, expCamp.BudgetCap - expCamp.BudgetUsed - expCamp.BudgetReserved),
                    Note = $"Hết hạn giữ chỗ TTL ({rsv.Qty}x {rsv.SkuCode})",
                    CreatedBy = "checkout-expire",
                    CreatedAt = now
                });
            }
        }
    }

    [HttpPost("checkout/reserve")]
    public async Task<IActionResult> ReserveFlashSale([FromBody] ReserveReq req)
    {
        await using var tx = await db.LockCampaignsAsync(c => c.OrgId == tenant.OrgId);
        var now = DateTime.UtcNow;
        // Release expired locks first
        var expiredLocks = await db.StockReservations.Where(r => r.Status == "Locked" && r.ExpiresAt < now).ToListAsync();
        foreach (var ex in expiredLocks)
        {
            await ExpireReservationAsync(ex, now);
        }

        var item = await db.FlashSaleItems.Include(i => i.Slot).FirstOrDefaultAsync(i => i.Id == req.FlashSaleItemId || (i.SlotId == req.SlotId && i.SkuCode == (req.SkuCode ?? "").ToUpperInvariant()));
        if (item == null) return NotFound(new { error = "Không tìm thấy sản phẩm Flash Sale." });

        var qty = Math.Max(1, req.Qty);
        if (item.Slot != null && qty > item.Slot.MaxOrderQtyPerUser)
            return BadRequest(new { error = $"Vượt giới hạn tối đa {item.Slot.MaxOrderQtyPerUser} SP/khách." });
        if (item.RemainingQty < qty)
            return UnprocessableEntity(new { error = $"Không đủ quota Flash Sale (còn {item.RemainingQty}, yêu cầu {qty})." });

        item.ReservedQty += qty;
        var resId = $"RSV-{now:yyyyMMddHHmm}-{GenSerial("R")}";
        var reserve = new StockReservation
        {
            OrgId = tenant.OrgId,
            ReservationId = resId,
            SlotId = item.SlotId,
            ItemId = item.Id,
            SkuCode = item.SkuCode,
            CustomerPhone = req.CustomerPhone ?? "0900000000",
            Qty = qty,
            VoucherCode = req.VoucherCode,
            DiscountApplied = (item.OriginalPrice - item.FlashPrice) * qty,
            Status = "Locked",
            OrderRef = req.OrderRef ?? $"ORD-{Random.Shared.Next(1000, 9999)}",
            ExpiresAt = now.AddMinutes(15),
            CreatedAt = now
        };
        db.StockReservations.Add(reserve);

        var camp = item.Slot != null ? await db.Campaigns.FirstOrDefaultAsync(c => c.Id == item.Slot.CampaignId) : null;
        if (camp != null)
        {
            camp.BudgetReserved += reserve.DiscountApplied;
            db.BudgetLedgers.Add(new BudgetLedger
            {
                OrgId = tenant.OrgId,
                CampaignId = camp.Id,
                CampaignCode = camp.Code,
                EntryType = "Reserve",
                RefCode = resId,
                Amount = reserve.DiscountApplied,
                BalanceAfter = Math.Max(0, camp.BudgetCap - camp.BudgetUsed - camp.BudgetReserved),
                Note = $"Lock {qty}x {item.SkuCode} trong 15 phút ({reserve.CustomerPhone})",
                CreatedBy = "checkout-lock",
                CreatedAt = now
            });
        }
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return Ok(new { reservationId = resId, status = reserve.Status, expiresAt = reserve.ExpiresAt, remainingAfterLock = item.RemainingQty });
    }

    [HttpPost("checkout/commit")]
    public async Task<IActionResult> CommitReservation([FromBody] ReservationActionReq req)
    {
        await using var tx = await db.LockCampaignsAsync(c => c.OrgId == tenant.OrgId);
        var now = DateTime.UtcNow;
        var rsv = await db.StockReservations.FirstOrDefaultAsync(x => x.ReservationId == req.ReservationId);
        if (rsv == null) return NotFound(new { error = "Không tìm thấy giữ chỗ." });
        if (rsv.Status != "Locked") return BadRequest(new { error = $"Giữ chỗ đang ở trạng thái {rsv.Status}, không thể Commit." });
        if (rsv.ExpiresAt < now)
        {
            await ExpireReservationAsync(rsv, now);
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            return StatusCode(StatusCodes.Status410Gone, new { error = "Giữ chỗ đã hết hạn TTL (15 phút), vui lòng giữ chỗ lại.", reservationId = rsv.ReservationId, status = rsv.Status });
        }

        var item = await db.FlashSaleItems.Include(i => i.Slot).FirstOrDefaultAsync(i => i.Id == rsv.ItemId);
        if (item != null)
        {
            item.ReservedQty = Math.Max(0, item.ReservedQty - rsv.Qty);
            item.SoldQty += rsv.Qty;
        }
        rsv.Status = "Committed";
        if (!string.IsNullOrWhiteSpace(req.OrderRef)) rsv.OrderRef = req.OrderRef;

        var camp = item?.Slot != null ? await db.Campaigns.FirstOrDefaultAsync(c => c.Id == item.Slot.CampaignId) : null;
        if (camp != null)
        {
            camp.BudgetReserved = Math.Max(0, camp.BudgetReserved - rsv.DiscountApplied);
            camp.BudgetUsed += rsv.DiscountApplied;
            db.BudgetLedgers.Add(new BudgetLedger
            {
                OrgId = tenant.OrgId,
                CampaignId = camp.Id,
                CampaignCode = camp.Code,
                EntryType = "Commit",
                RefCode = rsv.ReservationId,
                Amount = rsv.DiscountApplied,
                BalanceAfter = Math.Max(0, camp.BudgetCap - camp.BudgetUsed - camp.BudgetReserved),
                Note = $"Chốt đơn {rsv.OrderRef} ({rsv.Qty}x {rsv.SkuCode})",
                CreatedBy = "checkout-commit",
                CreatedAt = DateTime.UtcNow
            });
        }
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return Ok(new { rsv.ReservationId, rsv.Status, soldQty = item?.SoldQty, remainingQty = item?.RemainingQty });
    }

    [HttpPost("checkout/void")]
    public async Task<IActionResult> VoidReservation([FromBody] ReservationActionReq req)
    {
        await using var tx = await db.LockCampaignsAsync(c => c.OrgId == tenant.OrgId);
        var rsv = await db.StockReservations.FirstOrDefaultAsync(x => x.ReservationId == req.ReservationId);
        if (rsv == null) return NotFound();
        if (rsv.Status is "Released" or "Expired") return BadRequest(new { error = "Giữ chỗ đã giải phóng trước đó." });

        var item = await db.FlashSaleItems.Include(i => i.Slot).FirstOrDefaultAsync(i => i.Id == rsv.ItemId);
        if (item != null)
        {
            if (rsv.Status == "Locked") item.ReservedQty = Math.Max(0, item.ReservedQty - rsv.Qty);
            else if (rsv.Status == "Committed") item.SoldQty = Math.Max(0, item.SoldQty - rsv.Qty);
        }
        var prev = rsv.Status;
        rsv.Status = "Released";

        var camp = item?.Slot != null ? await db.Campaigns.FirstOrDefaultAsync(c => c.Id == item.Slot.CampaignId) : null;
        if (camp != null)
        {
            if (prev == "Locked") camp.BudgetReserved = Math.Max(0, camp.BudgetReserved - rsv.DiscountApplied);
            else if (prev == "Committed") { camp.BudgetUsed = Math.Max(0, camp.BudgetUsed - rsv.DiscountApplied); camp.BudgetRefunded += rsv.DiscountApplied; }

            db.BudgetLedgers.Add(new BudgetLedger
            {
                OrgId = tenant.OrgId,
                CampaignId = camp.Id,
                CampaignCode = camp.Code,
                EntryType = "Refund",
                RefCode = rsv.ReservationId,
                Amount = rsv.DiscountApplied,
                BalanceAfter = Math.Max(0, camp.BudgetCap - camp.BudgetUsed - camp.BudgetReserved),
                Note = $"Hoàn kho & hoàn ngân sách đơn hủy {rsv.OrderRef}",
                CreatedBy = "checkout-void",
                CreatedAt = DateTime.UtcNow
            });
        }
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return Ok(new { rsv.ReservationId, rsv.Status, remainingQty = item?.RemainingQty });
    }

    [HttpGet("bundles")]
    public async Task<IActionResult> ListBundles([FromQuery] int page = 1, [FromQuery] int pageSize = 15) =>
        Ok(PromoService.Paginate(await db.Bundles.AsNoTracking().OrderBy(x => x.BundleCode).ToListAsync(), page, pageSize));

    [HttpPost("bundles")]
    public async Task<IActionResult> UpsertBundle([FromBody] Bundle dto)
    {
        var code = (dto.BundleCode ?? "").Trim().ToUpperInvariant();
        if (string.IsNullOrWhiteSpace(code) || string.IsNullOrWhiteSpace(dto.BundleName))
            return BadRequest(new { error = "Cần BundleCode và BundleName." });
        var ex = await db.Bundles.FirstOrDefaultAsync(x => x.BundleCode == code);
        if (ex == null)
        {
            dto.Id = 0; dto.OrgId = tenant.OrgId; dto.BundleCode = code;
            if (dto.CampaignId <= 0) dto.CampaignId = await db.Campaigns.Select(c => c.Id).FirstOrDefaultAsync();
            db.Bundles.Add(dto);
            await db.SaveChangesAsync();
            return Ok(dto);
        }
        ex.BundleName = dto.BundleName;
        ex.RegularPriceTotal = dto.RegularPriceTotal;
        ex.BundlePrice = dto.BundlePrice;
        ex.SkuSummary = dto.SkuSummary;
        ex.StockQty = dto.StockQty;
        ex.IsActive = dto.IsActive;
        await db.SaveChangesAsync();
        return Ok(ex);
    }

    [HttpDelete("bundles/{id:int}")]
    public async Task<IActionResult> DeleteBundle(int id)
    {
        var b = await db.Bundles.FirstOrDefaultAsync(x => x.Id == id);
        if (b == null) return NotFound();
        db.Bundles.Remove(b);
        await db.SaveChangesAsync();
        return Ok(new { ok = true });
    }

    [HttpGet("serial-batches")]
    public async Task<IActionResult> ListSerialBatches([FromQuery] int page = 1, [FromQuery] int pageSize = 15)
    {
        var batches = await db.SerialBatches.AsNoTracking().OrderByDescending(x => x.CreatedAt).ToListAsync();
        var recentCodes = await db.SerialCodes.AsNoTracking().OrderByDescending(x => x.Id).Take(50).ToListAsync();
        return Ok(new { paged = PromoService.Paginate(batches, page, pageSize), recentCodes });
    }

    [HttpPost("serial-batches")]
    public async Task<IActionResult> CreateSerialBatch([FromBody] CreateSerialBatchReq req)
    {
        var count = Math.Clamp(req.Count, 1, 200);
        var prefix = string.IsNullOrWhiteSpace(req.Prefix) ? "SER26" : req.Prefix.Trim().ToUpperInvariant();
        var campId = req.CampaignId > 0 ? req.CampaignId : await db.Campaigns.Select(c => c.Id).FirstOrDefaultAsync();
        var batch = new SerialBatch
        {
            OrgId = tenant.OrgId,
            CampaignId = campId,
            BatchCode = string.IsNullOrWhiteSpace(req.BatchCode) ? $"SB-{DateTime.UtcNow:MMddHHmm}-{Random.Shared.Next(10, 99)}" : req.BatchCode.Trim().ToUpperInvariant(),
            BatchName = string.IsNullOrWhiteSpace(req.BatchName) ? $"Lô tem QR {prefix}" : req.BatchName.Trim(),
            Prefix = prefix,
            Channel = string.IsNullOrWhiteSpace(req.Channel) ? "Tem cào QR" : req.Channel,
            TotalCount = count,
            IssuedCount = 0,
            ScannedCount = 0,
            Status = "Active"
        };
        db.SerialBatches.Add(batch);
        await db.SaveChangesAsync();

        var generated = new List<string>();
        for (var i = 0; i < count; i++)
        {
            var sn = GenSerial(prefix);
            generated.Add(sn);
            db.SerialCodes.Add(new SerialCode { OrgId = tenant.OrgId, BatchId = batch.Id, CampaignId = campId, SerialNumber = sn, Status = "Generated" });
        }
        await db.SaveChangesAsync();
        return Ok(new { batch, generated });
    }

    [HttpPost("serial-batches/{batchId:int}/issue")]
    public async Task<IActionResult> IssueSerialCode(int batchId, [FromBody] IssueSerialReq req)
    {
        await using var tx = await db.LockCampaignsAsync(c => c.OrgId == tenant.OrgId);
        var batch = await db.SerialBatches.FirstOrDefaultAsync(x => x.Id == batchId);
        if (batch == null) return NotFound();
        var code = await db.SerialCodes.FirstOrDefaultAsync(c => c.BatchId == batchId && c.Status == "Generated");
        if (code == null) return BadRequest(new { error = "Lô đã phát hành hết Serial khả dụng." });
        code.Status = "Issued";
        code.IssuedToPhone = req.Phone ?? "0900000000";
        code.IssuedAt = DateTime.UtcNow;
        batch.IssuedCount++;
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return Ok(code);
    }

    [HttpGet("flash-sales/export.xlsx")]
    public async Task<IActionResult> ExportFlashSalesXlsx()
    {
        var items = await db.FlashSaleItems.AsNoTracking().Include(i => i.Slot).ToListAsync();
        var rows = items.Select(i => new[] { i.Slot?.SlotCode ?? "-", i.SkuCode, i.SkuName, $"{i.OriginalPrice:N0}", $"{i.FlashPrice:N0}", i.AllocatedQuota.ToString(), i.SoldQty.ToString(), i.ReservedQty.ToString(), i.RemainingQty.ToString() }).ToList();
        return File(BuildXlsx("FlashSales", new[] { "Khung giờ", "SKU", "Tên SP", "Giá gốc", "Giá Flash", "Quota", "Đã bán", "Đang giữ", "Còn lại" }, rows),
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"minipromo-flashsales-{DateTime.Now:yyyyMMdd}.xlsx");
    }

    [HttpGet("flash-sales/export.pdf")]
    public async Task<IActionResult> ExportFlashSalesPdf()
    {
        var items = await db.FlashSaleItems.AsNoTracking().Include(i => i.Slot).ToListAsync();
        var rows = items.Select(i => (IReadOnlyList<string>)new[] { i.Slot?.SlotCode ?? "-", i.SkuCode, i.SkuName, $"{i.FlashPrice:N0}đ", i.AllocatedQuota.ToString(), i.SoldQty.ToString(), i.ReservedQty.ToString(), i.RemainingQty.ToString() }).ToList();
        return File(BuildPdf("BẢNG PHÂN BỔ QUOTA & TỒN KHO GIỮ CHỖ FLASH SALE", $"Tổng {items.Count} SKU Flash Sale", new() { "Khung giờ", "SKU", "Tên SP", "Giá Flash", "Quota", "Bán", "Lock", "Còn" }, new() { 1.3, 1.3, 2.5, 1.1, 0.7, 0.7, 0.7, 0.7 }, rows),
            "application/pdf", $"minipromo-flashsales-{DateTime.Now:yyyyMMdd}.pdf");
    }

    // =========================================================================
    // 3. BUDGET LEDGERS & DEEP ROI FUNNEL
    // =========================================================================
    [HttpGet("budget-ledgers")]
    public async Task<IActionResult> ListBudgetLedgers([FromQuery] string? q = null, [FromQuery] int page = 1, [FromQuery] int pageSize = 15)
    {
        var all = await db.BudgetLedgers.AsNoTracking().OrderByDescending(x => x.CreatedAt).ToListAsync();
        if (!string.IsNullOrWhiteSpace(q))
        {
            var t = q.Trim();
            all = all.Where(x => x.CampaignCode.Contains(t, StringComparison.OrdinalIgnoreCase) || x.RefCode.Contains(t, StringComparison.OrdinalIgnoreCase) || x.Note.Contains(t, StringComparison.OrdinalIgnoreCase)).ToList();
        }
        return Ok(PromoService.Paginate(all, page, pageSize));
    }

    [HttpGet("reports/promo-bi-deep")]
    public async Task<IActionResult> DeepBiFunnel()
    {
        var vouchers = await db.Vouchers.AsNoTracking().ToListAsync();
        var serials = await db.SerialCodes.AsNoTracking().ToListAsync();
        var slots = await db.FlashSaleItems.AsNoTracking().ToListAsync();
        var camps = await db.Campaigns.AsNoTracking().ToListAsync();

        var totalAllocated = slots.Sum(s => s.AllocatedQuota);
        var totalSold = slots.Sum(s => s.SoldQty);
        var funnel = new
        {
            voucherGenerated = vouchers.Count,
            voucherRedeemed = vouchers.Count(v => v.Status == VoucherStatus.Redeemed),
            voucherVoided = vouchers.Count(v => v.Status == VoucherStatus.Voided),
            voucherUnused = vouchers.Count(v => v.Status == VoucherStatus.Unused),
            serialGenerated = serials.Count,
            serialIssued = serials.Count(s => s.Status is "Issued" or "Scanned"),
            serialScanned = serials.Count(s => s.Status == "Scanned"),
            flashSaleSellThroughPct = totalAllocated > 0 ? Math.Round(totalSold / (decimal)totalAllocated * 100m, 1) : 0m
        };

        var burnAlerts = camps.Where(c => c.BudgetCap > 0).Select(c =>
        {
            var burnPct = Math.Round(c.BudgetUsed / c.BudgetCap * 100m, 1);
            var daysElapsed = Math.Max(1, (DateTime.Today - c.FromDate.Date).Days + 1);
            var dailyBurn = Math.Round(c.BudgetUsed / daysElapsed, 0);
            var remaining = Math.Max(0, c.BudgetCap - c.BudgetUsed);
            var daysLeftEst = dailyBurn > 0 ? Math.Round(remaining / dailyBurn, 1) : 999m;
            return new { c.Code, c.Name, c.BudgetCap, c.BudgetUsed, c.BudgetReserved, burnPct, dailyBurnVnd = dailyBurn, estimatedDaysLeft = daysLeftEst };
        }).OrderByDescending(x => x.burnPct).ToList();

        return Ok(new { funnel, burnAlerts });
    }

    [HttpGet("budget-ledgers/export.xlsx")]
    public async Task<IActionResult> ExportBudgetXlsx()
    {
        var all = await db.BudgetLedgers.AsNoTracking().OrderByDescending(x => x.CreatedAt).ToListAsync();
        var rows = all.Select(b => new[] { b.CreatedAt.ToString("dd/MM/yyyy HH:mm"), b.CampaignCode, b.EntryType, b.RefCode, $"{b.Amount:N0}", $"{b.BalanceAfter:N0}", b.Note }).ToList();
        return File(BuildXlsx("BudgetLedger", new[] { "Thời điểm", "Chiến dịch", "Loại bút toán", "Mã tham chiếu", "Số tiền (đ)", "Số dư còn", "Diễn giải" }, rows),
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"minipromo-budget-ledger-{DateTime.Now:yyyyMMdd}.xlsx");
    }

    [HttpGet("budget-ledgers/export.pdf")]
    public async Task<IActionResult> ExportBudgetPdf()
    {
        var all = await db.BudgetLedgers.AsNoTracking().OrderByDescending(x => x.CreatedAt).ToListAsync();
        var rows = all.Select(b => (IReadOnlyList<string>)new[] { b.CreatedAt.ToString("dd/MM HH:mm"), b.CampaignCode, b.EntryType, b.RefCode, $"{b.Amount:N0}đ", $"{b.BalanceAfter:N0}đ", b.Note }).ToList();
        return File(BuildPdf("SỔ CÁI BIẾN ĐỘNG NGÂN SÁCH KHUYẾN MÃI (BUDGET LEDGER)", $"Tổng {all.Count} bút toán", new() { "Thời điểm", "Chiến dịch", "Loại", "Tham chiếu", "Số tiền", "Số dư", "Diễn giải" }, new() { 1.1, 1.2, 0.9, 1.1, 1.1, 1.1, 2.5 }, rows),
            "application/pdf", $"minipromo-budget-ledger-{DateTime.Now:yyyyMMdd}.pdf");
    }

    // =========================================================================
    // 4. LEGAL DECREE 81 GOV NOTIFICATION TRACKER & 10% PIT CLAIM FULFILLMENT
    // =========================================================================
    [HttpGet("trade-filings")]
    public async Task<IActionResult> ListFilings([FromQuery] int page = 1, [FromQuery] int pageSize = 15) =>
        Ok(PromoService.Paginate(await db.TradeDeptFilings.AsNoTracking().OrderByDescending(x => x.RegisteredAt).ToListAsync(), page, pageSize));

    [HttpPost("trade-filings")]
    public async Task<IActionResult> UpsertFiling([FromBody] TradeDeptFiling dto)
    {
        var no = (dto.FilingNo ?? "").Trim().ToUpperInvariant();
        if (string.IsNullOrWhiteSpace(no)) return BadRequest(new { error = "Cần Số văn bản Sở Công Thương / Bộ Công Thương." });
        if (dto.MaxDiscountPctApplied > 50m && !dto.IsConcentratedProgram)
            return BadRequest(new { error = "Vi phạm Nghị định 81/2018 & 128/2024: Không được giảm giá vượt 50% trừ khi đánh dấu Chương trình Khuyến mãi Tập trung." });

        var stateDuty = Math.Round(dto.UnclaimedPrizeValue * 0.50m, 0);
        var ex = await db.TradeDeptFilings.FirstOrDefaultAsync(x => x.FilingNo == no);
        if (ex == null)
        {
            dto.Id = 0; dto.OrgId = tenant.OrgId; dto.FilingNo = no;
            dto.StateDutyPayable50Pct = stateDuty;
            if (dto.CampaignId <= 0) dto.CampaignId = await db.Campaigns.Select(c => c.Id).FirstOrDefaultAsync();
            if (string.IsNullOrWhiteSpace(dto.CampaignCode))
                dto.CampaignCode = await db.Campaigns.Where(c => c.Id == dto.CampaignId).Select(c => c.Code).FirstOrDefaultAsync() ?? "PROMO";
            db.TradeDeptFilings.Add(dto);
            await db.SaveChangesAsync();
            return Ok(dto);
        }
        ex.AuthorityName = dto.AuthorityName;
        ex.PromoForm = dto.PromoForm;
        ex.TotalPrizeValue = dto.TotalPrizeValue;
        ex.MaxDiscountPctApplied = dto.MaxDiscountPctApplied;
        ex.IsConcentratedProgram = dto.IsConcentratedProgram;
        ex.UnclaimedPrizeValue = dto.UnclaimedPrizeValue;
        ex.StateDutyPayable50Pct = stateDuty;
        ex.FilingStatus = dto.FilingStatus;
        ex.Notes = dto.Notes;
        await db.SaveChangesAsync();
        return Ok(ex);
    }

    [HttpDelete("trade-filings/{id:int}")]
    public async Task<IActionResult> DeleteFiling(int id)
    {
        var f = await db.TradeDeptFilings.FirstOrDefaultAsync(x => x.Id == id);
        if (f == null) return NotFound();
        db.TradeDeptFilings.Remove(f);
        await db.SaveChangesAsync();
        return Ok(new { ok = true });
    }

    [HttpGet("claims")]
    public async Task<IActionResult> ListClaims([FromQuery] int page = 1, [FromQuery] int pageSize = 15) =>
        Ok(PromoService.Paginate(await db.ClaimFulfillments.AsNoTracking().OrderByDescending(x => x.CreatedAt).ToListAsync(), page, pageSize));

    [HttpPost("claims")]
    public async Task<IActionResult> CreateClaim([FromBody] ClaimFulfillment dto)
    {
        if (string.IsNullOrWhiteSpace(dto.CustomerName) || dto.PrizeValue <= 0)
            return BadRequest(new { error = "Cần Tên khách hàng và Giá trị giải thưởng." });
        var pit = dto.PrizeValue > 10_000_000m ? Math.Round((dto.PrizeValue - 10_000_000m) * 0.10m, 0) : 0m;
        dto.Id = 0; dto.OrgId = tenant.OrgId;
        dto.PitTaxAmount = pit;
        dto.NetPrizeValue = dto.PrizeValue - pit;
        dto.DeliveryStatus = pit > 0 ? "TaxWithheld" : "PendingDocs";
        dto.CreatedAt = DateTime.UtcNow;
        if (dto.CampaignId <= 0) dto.CampaignId = await db.Campaigns.Select(c => c.Id).FirstOrDefaultAsync();
        if (string.IsNullOrWhiteSpace(dto.CampaignCode))
            dto.CampaignCode = await db.Campaigns.Where(c => c.Id == dto.CampaignId).Select(c => c.Code).FirstOrDefaultAsync() ?? "PROMO";
        db.ClaimFulfillments.Add(dto);
        await db.SaveChangesAsync();
        return Ok(dto);
    }

    [HttpPost("claims/{id:int}/withhold-tax")]
    public async Task<IActionResult> WithholdTaxAndDeliver(int id, [FromBody] ClaimDeliverReq? req)
    {
        var c = await db.ClaimFulfillments.FirstOrDefaultAsync(x => x.Id == id);
        if (c == null) return NotFound();
        if (!string.IsNullOrWhiteSpace(req?.IdCardNo)) c.IdCardNo = req.IdCardNo.Trim();
        if (!string.IsNullOrWhiteSpace(req?.TaxCode)) c.TaxCode = req.TaxCode.Trim();
        if (!string.IsNullOrWhiteSpace(req?.TrackingCode)) c.TrackingCode = req.TrackingCode.Trim();

        c.PitTaxAmount = c.PrizeValue > 10_000_000m ? Math.Round((c.PrizeValue - 10_000_000m) * 0.10m, 0) : 0m;
        c.NetPrizeValue = c.PrizeValue - c.PitTaxAmount;
        c.DeliveryStatus = req?.MarkDelivered == true ? "Delivered" : "TaxWithheld";
        if (c.DeliveryStatus == "Delivered") c.DeliveredAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        return Ok(c);
    }

    [HttpGet("trade-filings/export.xlsx")]
    public async Task<IActionResult> ExportFilingsXlsx()
    {
        var all = await db.TradeDeptFilings.AsNoTracking().OrderByDescending(x => x.RegisteredAt).ToListAsync();
        var rows = all.Select(f => new[] { f.FilingNo, f.CampaignCode, f.AuthorityName, f.PromoForm, $"{f.TotalPrizeValue:N0}", $"{f.MaxDiscountPctApplied:0}%", f.IsConcentratedProgram ? "KM Tập trung" : "Chuẩn 50%", $"{f.UnclaimedPrizeValue:N0}", $"{f.StateDutyPayable50Pct:N0}", f.FilingStatus }).ToList();
        return File(BuildXlsx("HoSoNghidinh81", new[] { "Số văn bản", "Chiến dịch", "Cơ quan tiếp nhận", "Hình thức", "Tổng GT giải", "Mức giảm max%", "Chương trình", "Giải không người nhận", "Nộp NSNN 50%", "Trạng thái" }, rows),
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"minipromo-nd81-{DateTime.Now:yyyyMMdd}.xlsx");
    }

    [HttpGet("trade-filings/export.pdf")]
    public async Task<IActionResult> ExportFilingsPdf()
    {
        var all = await db.TradeDeptFilings.AsNoTracking().OrderByDescending(x => x.RegisteredAt).ToListAsync();
        var rows = all.Select(f => (IReadOnlyList<string>)new[] { f.FilingNo, f.CampaignCode, f.AuthorityName, $"{f.TotalPrizeValue:N0}đ", $"{f.MaxDiscountPctApplied:0}%", $"{f.UnclaimedPrizeValue:N0}đ", $"{f.StateDutyPayable50Pct:N0}đ", f.FilingStatus }).ToList();
        return File(BuildPdf("HỒ SƠ CÔNG BỐ SỞ CÔNG THƯƠNG & NGHỊ ĐỊNH 81/2018", $"Tổng {all.Count} hồ sơ pháp lý", new() { "Số văn bản", "Chiến dịch", "Cơ quan", "Tổng giải", "Max%", "Giải tồn", "Nộp NS 50%", "Trạng thái" }, new() { 1.4, 1.0, 1.8, 1.1, 0.7, 1.1, 1.1, 0.9 }, rows),
            "application/pdf", $"minipromo-nd81-{DateTime.Now:yyyyMMdd}.pdf");
    }
}

public record CartEvalReq(decimal OrderAmount, int TotalQty = 1, List<string>? VoucherCodes = null, string CustomerTier = "ALL", string PolicyMode = "BestForCustomer", bool IsConcentratedPromo = false);
public record ReserveReq(int SlotId = 0, int FlashSaleItemId = 0, string? SkuCode = null, int Qty = 1, string? CustomerPhone = null, string? VoucherCode = null, string? OrderRef = null);
public record ReservationActionReq(string ReservationId, string? OrderRef = null);
public record CreateSerialBatchReq(int CampaignId = 0, string? BatchCode = null, string? BatchName = null, string? Prefix = null, string? Channel = null, int Count = 10);
public record IssueSerialReq(string? Phone = null);
public record ClaimDeliverReq(string? IdCardNo = null, string? TaxCode = null, string? TrackingCode = null, bool MarkDelivered = false);
public sealed record AppliedPromoDto(string Code, string Name, string Group, string Source, decimal DiscountApplied, decimal RequestedDiscount);
