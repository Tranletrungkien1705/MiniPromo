using ClosedXML.Excel;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using MiniPromo.Controllers;
using MiniPromo.Data;
using MiniPromo.Models;
using MiniPromo.Services;
using System.Text.Json;
using Xunit;

namespace MiniPromo.Tests;

public class Phase2HWorkflowTests
{
    private static (AppDbContext db, IPromoService svc, IPromoExportService exp, SqliteConnection conn) NewEnv()
    {
        var conn = new SqliteConnection("DataSource=:memory:");
        conn.Open();
        var opt = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(conn).Options;
        var tenant = new TenantContext { OrgId = TenantContext.DefaultOrgId };
        var db = new AppDbContext(opt, tenant);
        db.Database.EnsureCreated();
        db.Orgs.Add(new Org
        {
            Id = TenantContext.DefaultOrgId,
            Code = "VNC-PROMO",
            Name = "Demo Khuyến mãi",
            ApiKey = TenantContext.DefaultApiKey,
            IsActive = true
        });
        db.SaveChanges();
        return (db, new PromoService(db, tenant), new PromoExportService(db, tenant), conn);
    }

    [Fact]
    public async Task CampaignApprovalWorkflow_And_AutoPauseAt100PercentBudgetCap()
    {
        var (db, svc, _, conn) = NewEnv();
        using (conn)
        {
            var (_, _, id) = await svc.CreateCampaignAsync(new Campaign
            {
                Code = "APP26",
                Name = "Chiến dịch Phê duyệt",
                Channel = "TikTok Shop",
                LoseWeight = 0,
                BudgetCap = 200_000,
                FromDate = DateTime.Today.AddDays(-1),
                ToDate = DateTime.Today.AddDays(10)
            });

            await svc.AddPrizeAsync(new Prize { CampaignId = id, Tier = "Nhat", Name = "Quà 200K", Value = 200_000, Quantity = 3, Weight = 10 });

            // 1. Submit -> Reject -> Submit -> Approve -> Live
            var (subOk, _) = await svc.SubmitApprovalAsync(id, "Marketing Lead");
            Assert.True(subOk);
            var camp = await svc.GetCampaignAsync(id);
            Assert.Equal(CampaignStatus.PendingApproval, camp!.Status);

            var (rejOk, _) = await svc.RejectCampaignAsync(id, "Thiếu mô tả thể lệ");
            Assert.True(rejOk);
            camp = await svc.GetCampaignAsync(id);
            Assert.Equal(CampaignStatus.Draft, camp!.Status);
            Assert.Equal(ApprovalStatus.Rejected, camp.ApprovalStatus);

            await svc.SubmitApprovalAsync(id, "Marketing Lead");
            var (appOk, _) = await svc.ApproveCampaignAsync(id, "CFO");
            Assert.True(appOk);
            camp = await svc.GetCampaignAsync(id);
            Assert.Equal(CampaignStatus.Running, camp!.Status);
            Assert.True(camp.IsLiveNow);

            // 2. Win 100% of BudgetCap -> Campaign auto-transitions to Paused
            var p1 = await svc.PlayAsync("APP26", "TEM-CAP-1", "Nguyễn An", "0901000111");
            Assert.True(p1.ok);
            Assert.True(p1.win);

            camp = await svc.GetCampaignAsync(id);
            Assert.Equal(CampaignStatus.Paused, camp!.Status);
            Assert.Equal(200_000m, camp.BudgetUsed);
            Assert.Contains("100%", camp.PauseReason);

            // 3. Subsequent play is immediately blocked because campaign is Paused
            var p2 = await svc.PlayAsync("APP26", "TEM-CAP-2", "Trần Bình", "0902000222");
            Assert.False(p2.ok);
            Assert.False(p2.win);
        }
    }

    [Fact]
    public async Task AntiFraud_EnforcesPhoneAndDeviceLimits_And_LogsBlockedEntries()
    {
        var (db, svc, _, conn) = NewEnv();
        using (conn)
        {
            var (_, _, cid) = await svc.CreateCampaignAsync(new Campaign
            {
                Code = "AF26",
                Name = "Test Anti-Fraud",
                LoseWeight = 100,
                BudgetCap = 50_000_000,
                FromDate = DateTime.Today.AddDays(-1),
                ToDate = DateTime.Today.AddDays(10)
            });
            await svc.AddPrizeAsync(new Prize { CampaignId = cid, Tier = "KK", Name = "Quà 50K", Value = 50_000, Quantity = 100, Weight = 5 });
            await svc.SetStatusAsync(cid, CampaignStatus.Running);

            var (r1Ok, _, r1Id) = await svc.CreateAntiFraudRuleAsync(new AntiFraudRule
            {
                RuleCode = "AF-PHONE-2",
                RuleName = "Tối đa 2 lượt / SĐT",
                RuleType = AntiFraudRuleType.MaxPlaysPerPhone,
                MaxThreshold = 2,
                WindowHours = 24,
                Action = AntiFraudAction.Block,
                IsActive = true
            });
            Assert.True(r1Ok);

            await svc.CreateAntiFraudRuleAsync(new AntiFraudRule
            {
                RuleCode = "AF-DEV-2",
                RuleName = "Tối đa 2 lượt / Thiết bị",
                RuleType = AntiFraudRuleType.MaxPlaysPerDevice,
                MaxThreshold = 2,
                WindowHours = 24,
                Action = AntiFraudAction.Block,
                IsActive = true
            });

            // 2 plays from same phone succeed
            var p1 = await svc.PlayAsync("AF26", "C1", "Khách 1", "0909888777", "DEV-A", "1.1.1.1");
            var p2 = await svc.PlayAsync("AF26", "C2", "Khách 1", "0909888777", "DEV-B", "1.1.1.2");
            Assert.True(p1.ok);
            Assert.True(p2.ok);

            // 3rd play from same phone is blocked by Anti-Fraud
            var p3 = await svc.PlayAsync("AF26", "C3", "Khách 1", "0909888777", "DEV-C", "1.1.1.3");
            Assert.False(p3.ok);
            Assert.Contains("chống gian lận", p3.msg, StringComparison.OrdinalIgnoreCase);

            // 2 plays from different phones on same device DEV-X succeed, 3rd blocked by device rule
            var d1 = await svc.PlayAsync("AF26", "D1", "K2", "0911000001", "DEV-X", "2.2.2.1");
            var d2 = await svc.PlayAsync("AF26", "D2", "K3", "0911000002", "DEV-X", "2.2.2.1");
            var d3 = await svc.PlayAsync("AF26", "D3", "K4", "0911000003", "DEV-X", "2.2.2.1");
            Assert.True(d1.ok);
            Assert.True(d2.ok);
            Assert.False(d3.ok);

            var blocked = await svc.BlockedEntriesAsync();
            Assert.Equal(2, blocked.Count);

            // Update & delete rule CRUD
            var (updOk, _) = await svc.UpdateAntiFraudRuleAsync(r1Id, new AntiFraudRule { RuleName = "Updated", RuleType = AntiFraudRuleType.MaxPlaysPerPhone, MaxThreshold = 5, WindowHours = 24, Action = AntiFraudAction.Warn, IsActive = true });
            Assert.True(updOk);
            var (delOk, _) = await svc.DeleteAntiFraudRuleAsync(r1Id);
            Assert.True(delOk);
        }
    }

    [Fact]
    public async Task VoucherBatchGenerator_And_StackingSimulator_EnforceRulesAccurately()
    {
        var (db, svc, _, conn) = NewEnv();
        using (conn)
        {
            var (_, _, cid) = await svc.CreateCampaignAsync(new Campaign
            {
                Code = "SIM26",
                Name = "Chiến dịch Simulator",
                LoseWeight = 50,
                BudgetCap = 50_000_000,
                FromDate = DateTime.Today.AddDays(-1),
                ToDate = DateTime.Today.AddDays(30)
            });
            await svc.AddPrizeAsync(new Prize { CampaignId = cid, Tier = "KK", Name = "Quà 10K", Value = 10_000, Quantity = 10, Weight = 5 });
            await svc.SetStatusAsync(cid, CampaignStatus.Running);

            // Batch 1: Stackable 10% max 150K, min order 500K
            var b1 = await svc.GenerateVoucherBatchAsync(new VoucherBatchRequest(
                cid, "Lô 10% Stackable", 5, "STK10", VoucherDiscountType.Percent, 0, 10, 150_000, 500_000, true, null));
            Assert.True(b1.ok);
            Assert.Equal(5, b1.added);
            Assert.Equal(5, b1.codes.Distinct().Count());

            // Batch 2: Stackable 50K fixed, min order 200K
            var b2 = await svc.GenerateVoucherBatchAsync(new VoucherBatchRequest(
                cid, "Lô 50K Stackable", 3, "STK50", VoucherDiscountType.FixedAmount, 50_000, 0, 0, 200_000, true, null));
            Assert.True(b2.ok);

            // Batch 3: Exclusive 180K fixed, min order 800K
            var b3 = await svc.GenerateVoucherBatchAsync(new VoucherBatchRequest(
                cid, "Lô 180K Exclusive", 2, "EXC180", VoucherDiscountType.FixedAmount, 180_000, 0, 0, 800_000, false, null));
            Assert.True(b3.ok);

            // Case 1: Order 1,000,000 with 2 stackables (10% = 100K + 50K = 150K) vs Exclusive (180K)
            // Simulator should detect conflict and choose best option (180K exclusive)
            var simConflict = await svc.SimulateCartAsync(new CartSimulateRequest(1_000_000, [b1.codes[0], b2.codes[0], b3.codes[0]]));
            Assert.True(simConflict.HasConflict);
            Assert.Equal(180_000m, simConflict.TotalDiscount);
            Assert.Equal(820_000m, simConflict.FinalAmount);
            Assert.Equal(1, simConflict.Evaluations.Count(e => e.Applied));

            // Case 2: Order 1,200,000 with ONLY 2 stackables (10% = 120K + 50K = 170K) -> Both apply!
            var simStack = await svc.SimulateCartAsync(new CartSimulateRequest(1_200_000, [b1.codes[0], b2.codes[0]]));
            Assert.False(simStack.HasConflict);
            Assert.Equal(170_000m, simStack.TotalDiscount);
            Assert.Equal(1_030_000m, simStack.FinalAmount);
            Assert.Equal(2, simStack.Evaluations.Count(e => e.Applied));

            // Case 3: Order 300,000 -> STK10 fails MinOrder (500K), only STK50 applies (50K)
            var simMin = await svc.SimulateCartAsync(new CartSimulateRequest(300_000, [b1.codes[0], b2.codes[0]]));
            Assert.Equal(50_000m, simMin.TotalDiscount);
            Assert.Equal(1, simMin.Evaluations.Count(e => e.Applied));
        }
    }

    [Fact]
    public async Task PromoBiReport_And_BiExports_And_OrgCrud_WorkEndToEnd()
    {
        var (db, svc, exp, conn) = NewEnv();
        using (conn)
        {
            await Seeder.SeedAsync(db);

            // BI report
            var bi = await svc.PromoBiAsync();
            Assert.NotNull(bi);

            // BI Excel & PDF
            var biXlsx = await exp.ExportBiExcelAsync();
            Assert.Equal(new byte[] { (byte)'P', (byte)'K', 0x03, 0x04 }, biXlsx[..4]);
            using var ms = new MemoryStream(biXlsx);
            using var wb = new XLWorkbook(ms);
            Assert.Equal(2, wb.Worksheets.Count);

            var biPdf = await exp.ExportBiPdfAsync();
            Assert.Equal("%PDF-", System.Text.Encoding.ASCII.GetString(biPdf, 0, 5));

            // Org CRUD
            var (okOrg, _, created) = await svc.CreateOrgAsync(new Org { Code = "ORG-TEST", Name = "Chi nhánh Test", TaxCode = "0102030405" });
            Assert.True(okOrg);
            Assert.NotNull(created);

            var (updOrg, _, _) = await svc.UpdateOrgAsync(created!.Id, new Org { Code = "ORG-TEST", Name = "Chi nhánh Test 2", IsActive = true });
            Assert.True(updOrg);

            var (rotOk, _, rotated) = await svc.RotateOrgKeyAsync(created.Id);
            Assert.True(rotOk);
            Assert.StartsWith("promo_", rotated!.ApiKey);

            var (delOrg, _) = await svc.DeleteOrgAsync(created.Id);
            Assert.True(delOrg);
        }
    }

    [Fact]
    public async Task Wave23_StackingMatrix_FlashSaleLock_Decree81_And_Pit10Claims_Work()
    {
        var (db, _, _, conn) = NewEnv();
        using (conn)
        {
            await Seeder.SeedAsync(db);
            var tc = new TenantContext { OrgId = TenantContext.DefaultOrgId };
            var ctrl = new Wave23Controller(db, tc);

            // 1. Cart Evaluate with StackingMatrix & NĐ 81 50% cap
            var evalRes = Assert.IsType<OkObjectResult>(await ctrl.EvaluateCart(
                new CartEvalReq(2_000_000m, 2, ["TT12-VCH-002", "VQR15-0003"], "VIP", "BestForCustomer", false)));
            var evalJson = JsonSerializer.Serialize(evalRes.Value);
            Assert.Contains("conflictDetected", evalJson);
            Assert.Contains("50", evalJson);

            // 2. FlashSale Lock -> Commit -> Void lifecycle & BudgetLedger entries
            var fsItem = await db.FlashSaleItems.FirstAsync(i => i.SkuCode == "DEN-MAN-HINH-PRO");
            var beforeRem = fsItem.RemainingQty;
            var resLock = Assert.IsType<OkObjectResult>(await ctrl.ReserveFlashSale(
                new ReserveReq(fsItem.SlotId, fsItem.Id, fsItem.SkuCode, 1, "0909555666")));
            var lockDoc = JsonDocument.Parse(JsonSerializer.Serialize(resLock.Value));
            var rsvId = lockDoc.RootElement.GetProperty("reservationId").GetString()!;

            var resCommit = Assert.IsType<OkObjectResult>(await ctrl.CommitReservation(new ReservationActionReq(rsvId, "ORD-TEST-1")));
            Assert.Contains("Committed", JsonSerializer.Serialize(resCommit.Value));

            var resVoid = Assert.IsType<OkObjectResult>(await ctrl.VoidReservation(new ReservationActionReq(rsvId)));
            Assert.Contains("Released", JsonSerializer.Serialize(resVoid.Value));
            await db.Entry(fsItem).ReloadAsync();
            Assert.Equal(beforeRem, fsItem.RemainingQty);

            // 3. Decree 81 Filing: >50% blocked unless ConcentratedProgram; 50% state duty on unclaimed prize
            var badFiling = await ctrl.UpsertFiling(new TradeDeptFiling
            {
                FilingNo = "BAD-81", CampaignCode = "TET2026", TotalPrizeValue = 100_000_000m,
                MaxDiscountPctApplied = 70m, IsConcentratedProgram = false
            });
            Assert.IsType<BadRequestObjectResult>(badFiling);

            var okFiling = Assert.IsType<OkObjectResult>(await ctrl.UpsertFiling(new TradeDeptFiling
            {
                FilingNo = "OK-81-TEST", CampaignCode = "TET2026", TotalPrizeValue = 100_000_000m,
                MaxDiscountPctApplied = 35m, IsConcentratedProgram = false, UnclaimedPrizeValue = 10_000_000m
            }));
            var savedFiling = Assert.IsType<TradeDeptFiling>(okFiling.Value);
            Assert.Equal(5_000_000m, savedFiling.StateDutyPayable50Pct);

            // 4. 10% PIT Calculation on Prize > 10,000,000 VND (30M -> 2M tax -> 28M net)
            var okClaim = Assert.IsType<OkObjectResult>(await ctrl.CreateClaim(new ClaimFulfillment
            {
                CustomerName = "Khách VIP Trúng Xe", Phone = "0908999111", PrizeName = "Xe máy Honda", PrizeValue = 30_000_000m
            }));
            var savedClaim = Assert.IsType<ClaimFulfillment>(okClaim.Value);
            Assert.Equal(2_000_000m, savedClaim.PitTaxAmount);
            Assert.Equal(28_000_000m, savedClaim.NetPrizeValue);

            // 5. Wave 2-3 Excel & PDF Exports
            var rXlsx = Assert.IsType<FileContentResult>(await ctrl.ExportRulesXlsx());
            Assert.Equal((byte)'P', rXlsx.FileContents[0]);
            Assert.Equal((byte)'K', rXlsx.FileContents[1]);

            var fPdf = Assert.IsType<FileContentResult>(await ctrl.ExportFlashSalesPdf());
            Assert.Equal("%PDF-", System.Text.Encoding.ASCII.GetString(fPdf.FileContents, 0, 5));

            var dPdf = Assert.IsType<FileContentResult>(await ctrl.ExportFilingsPdf());
            Assert.Equal("%PDF-", System.Text.Encoding.ASCII.GetString(dPdf.FileContents, 0, 5));
        }
    }
}
