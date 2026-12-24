using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using MiniPromo.Data;
using MiniPromo.Models;
using MiniPromo.Services;
using Xunit;

namespace MiniPromo.Tests;

/// <summary>Test quay thưởng: chỉ chơi khi Running, 1 mã tem chơi 1 lần, giải 100% trúng, hết suất, guard chạy cần giải.</summary>
public class PromoServiceTests
{
    private static (AppDbContext db, IPromoService svc, SqliteConnection conn) NewSvc()
    {
        var conn = new SqliteConnection("DataSource=:memory:"); conn.Open();
        var opt = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(conn).Options;
        var db = new AppDbContext(opt, new TenantContext { OrgId = TenantContext.DefaultOrgId });
        db.Database.EnsureCreated();
        return (db, new PromoService(db), conn);
    }

    // Tạo chiến dịch chắc-chắn-trúng: loseWeight=0, 1 giải nhiều suất.
    private static async Task<Campaign> RunningCampaign(AppDbContext db, IPromoService svc, int prizeQty = 10, int loseWeight = 0)
    {
        var (_, _, id) = await svc.CreateCampaignAsync(new Campaign { Code = "TET", Name = "Tết", LoseWeight = loseWeight, FromDate = DateTime.Today.AddDays(-1), ToDate = DateTime.Today.AddDays(10) });
        await svc.AddPrizeAsync(new Prize { CampaignId = id, Name = "Voucher", Tier = "KK", Value = 50000, Quantity = prizeQty, Weight = 100 });
        await svc.SetStatusAsync(id, CampaignStatus.Running);
        return (await svc.GetCampaignAsync(id))!;
    }

    [Fact]
    public async Task Play_Draft_Rejected()
    {
        var (db, svc, conn) = NewSvc(); using (conn)
        {
            var (_, _, id) = await svc.CreateCampaignAsync(new Campaign { Code = "X", Name = "X" });
            var o = await svc.PlayAsync("X", "TEM1", null, null);
            Assert.False(o.ok);
        }
    }

    [Fact]
    public async Task Play_GuaranteedWin_WhenNoLoseWeight()
    {
        var (db, svc, conn) = NewSvc(); using (conn)
        {
            var c = await RunningCampaign(db, svc);
            var o = await svc.PlayAsync(c.Code, "TEM1", "A", "090");
            Assert.True(o.ok);
            Assert.True(o.win);
            Assert.Equal("Voucher", o.prizeName);
        }
    }

    [Fact]
    public async Task Play_SameCode_Twice_Blocked()
    {
        var (db, svc, conn) = NewSvc(); using (conn)
        {
            var c = await RunningCampaign(db, svc);
            await svc.PlayAsync(c.Code, "TEM1", null, null);
            var o2 = await svc.PlayAsync(c.Code, "TEM1", null, null);
            Assert.False(o2.ok);  // 1 mã chơi 1 lần
        }
    }

    [Fact]
    public async Task Play_DecrementsPrizeStock()
    {
        var (db, svc, conn) = NewSvc(); using (conn)
        {
            var c = await RunningCampaign(db, svc, prizeQty: 2);
            await svc.PlayAsync(c.Code, "T1", null, null);
            await svc.PlayAsync(c.Code, "T2", null, null);
            var stat = await svc.StatAsync(c.Id);
            Assert.Equal(2, stat.Wins);
            Assert.Equal(0, stat.PrizesLeft);
            // Hết suất → lượt sau trượt (không có giải còn suất, loseWeight=0 nhưng không giải nào còn)
            var o3 = await svc.PlayAsync(c.Code, "T3", null, null);
            Assert.True(o3.ok);
            Assert.False(o3.win);
        }
    }

    [Fact]
    public async Task SetStatus_RunningNeedsPrize()
    {
        var (db, svc, conn) = NewSvc(); using (conn)
        {
            var (_, _, id) = await svc.CreateCampaignAsync(new Campaign { Code = "Y", Name = "Y" });
            var (ok, _) = await svc.SetStatusAsync(id, CampaignStatus.Running);  // chưa có giải
            Assert.False(ok);
        }
    }

    [Fact]
    public async Task Claim_WinningEntry()
    {
        var (db, svc, conn) = NewSvc(); using (conn)
        {
            var c = await RunningCampaign(db, svc);
            await svc.PlayAsync(c.Code, "T1", null, null);
            var entry = (await svc.EntriesAsync(c.Id, PlayResult.Win)).First();
            var (ok, _) = await svc.SetClaimAsync(entry.Id, ClaimStatus.Claimed);
            Assert.True(ok);
        }
    }

    [Fact]
    public async Task BudgetCap_BlocksOverCapPrize_And_VouchersEnforceEligibility()
    {
        var (db, svc, conn) = NewSvc(); using (conn)
        {
            var (_, _, id) = await svc.CreateCampaignAsync(new Campaign
            {
                Code = "CAP26", Name = "Giới hạn ngân sách", LoseWeight = 0,
                BudgetCap = 100_000, FromDate = DateTime.Today.AddDays(-1), ToDate = DateTime.Today.AddDays(10)
            });
            await svc.AddPrizeAsync(new Prize { CampaignId = id, Name = "Giải 100K", Tier = "Nhat", Value = 100_000, Quantity = 5, Weight = 10 });
            await svc.SetStatusAsync(id, CampaignStatus.Running);

            var p1 = await svc.PlayAsync("CAP26", "PLAY1", "A", "090");
            Assert.True(p1.win);
            var p2 = await svc.PlayAsync("CAP26", "PLAY2", "B", "091");
            Assert.False(p2.win); // Đã chạm BudgetCap 100,000 -> không trao thêm giải 100,000

            // Test Voucher generation + redeem + double redeem block
            var (gOk, _, added) = await svc.GenerateVouchersAsync(id, 3, "VCH", 50_000, null);
            Assert.True(gOk);
            Assert.Equal(3, added);
            var vCode = (await svc.VouchersAsync(id, VoucherStatus.Unused)).First().Code;
            var r1 = await svc.RedeemVoucherAsync("CAP26", vCode, "Khach 1", "090");
            Assert.False(r1.ok); // Vì BudgetCap đã đầy 100,000!
        }
    }

    [Fact]
    public async Task Voucher_RedeemOnce_BlocksSecondUse()
    {
        var (db, svc, conn) = NewSvc(); using (conn)
        {
            var c = await RunningCampaign(db, svc);
            await svc.GenerateVouchersAsync(c.Id, 2, "VIP", 150_000, null);
            var vCode = (await svc.VouchersAsync(c.Id, VoucherStatus.Unused)).First().Code;
            var r1 = await svc.RedeemVoucherAsync(c.Code, vCode, "An", "0901");
            Assert.True(r1.ok);
            var r2 = await svc.RedeemVoucherAsync(c.Code, vCode, "Binh", "0902");
            Assert.False(r2.ok);
        }
    }

    [Fact]
    public async Task Seeder_Backfill_IsIdempotent_And_PopulatesRichData()
    {
        var (db, _, conn) = NewSvc(); using (conn)
        {
            await Seeder.SeedAsync(db);
            var camps1 = await db.Campaigns.CountAsync();
            var prizes1 = await db.Prizes.CountAsync();
            var entries1 = await db.Entries.CountAsync();
            var vouchers1 = await db.Vouchers.CountAsync();

            Assert.True(camps1 >= 9);
            Assert.True(prizes1 >= 24);
            Assert.True(entries1 >= 18);
            Assert.True(vouchers1 >= 24);

            await Seeder.SeedAsync(db);
            Assert.Equal(camps1, await db.Campaigns.CountAsync());
            Assert.Equal(prizes1, await db.Prizes.CountAsync());
            Assert.Equal(entries1, await db.Entries.CountAsync());
            Assert.Equal(vouchers1, await db.Vouchers.CountAsync());
        }
    }

    [Fact]
    public async Task OrgId_FromTheCaller_IsIgnored_ButPublicPlayGoesToTheCampaignOwner()
    {
        var (db, svc, conn) = NewSvc(); using (conn)
        {
            var other = Guid.NewGuid();
            await RunningCampaign(db, svc);
            db.Campaigns.Add(new Campaign { Code = "FAKE", Name = "Giả", OrgId = other });
            await db.SaveChangesAsync();
            var fake = await db.Campaigns.SingleAsync(c => c.Code == "FAKE");
            fake.OrgId = other;
            await db.SaveChangesAsync();
            Assert.Equal(TenantContext.DefaultOrgId, fake.OrgId);

            var guest = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(conn).Options, new TenantContext { OrgId = other });
            Assert.True((await new PromoService(guest).PlayAsync("TET", "TEM-X", null, null)).ok);
            Assert.Equal(TenantContext.DefaultOrgId, (await db.Entries.IgnoreQueryFilters().SingleAsync()).OrgId);
            Assert.False((await new PromoService(guest).RedeemVoucherAsync("TET", "V1", null, null)).ok);
        }
    }

    [Fact]
    public async Task Prize_IsHandedOverOnce()
    {
        var (db, svc, conn) = NewSvc(); using (conn)
        {
            await RunningCampaign(db, svc);
            await svc.PlayAsync("TET", "TEM1", null, null);
            var id = (await db.Entries.SingleAsync()).Id;
            Assert.True((await svc.SetClaimAsync(id, ClaimStatus.Claimed)).ok);
            Assert.False((await svc.SetClaimAsync(id, ClaimStatus.Claimed)).ok);
        }
    }

    [Fact]
    public async Task DailyQuota_StopsThePrizeForToday()
    {
        var (db, svc, conn) = NewSvc(); using (conn)
        {
            var c = await RunningCampaign(db, svc);
            (await db.Prizes.SingleAsync(p => p.CampaignId == c.Id)).DailyMaxQuota = 1;
            await db.SaveChangesAsync();
            Assert.True((await svc.PlayAsync("TET", "A", null, null)).win);
            Assert.False((await svc.PlayAsync("TET", "B", null, null)).win);
        }
    }

    [Theory]
    [InlineData("service", null, true)]
    [InlineData("VaiLa", null, true)]
    [InlineData("User", "CHUA-GAN", true)]
    [InlineData("User", "VINACORE", false)]
    [InlineData("Warehouse", null, false)]
    public void UnknownRoles_AndUnassignedAccounts_AreExternal(string role, string? tenant, bool external)
    {
        var id = new System.Security.Claims.ClaimsIdentity([new("role", role)], "test");
        if (tenant != null) id.AddClaim(new("tenant", tenant));
        Assert.Equal(external, AccessRules.IsExternal(new(id)));
    }

    [Theory]
    [InlineData("Customer", true)]
    [InlineData("Dealer,Guest", true)]
    [InlineData("Dealer,Admin", false)]
    [InlineData("User", false)]
    public void OnlyOutsideRoles_AreExternal(string roles, bool external) =>
        Assert.Equal(external, AccessRules.IsExternal(new System.Security.Claims.ClaimsPrincipal(new System.Security.Claims.ClaimsIdentity([new("role", roles)], "t"))));
}
