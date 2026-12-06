using Microsoft.EntityFrameworkCore;
using MiniPromo.Models;
namespace MiniPromo.Data;

public static class Seeder
{
    public static async Task SeedAsync(AppDbContext db)
    {
        await db.Database.EnsureCreatedAsync();
        await MigrateSqliteAutoAsync(db);
        await MigratePostgresAsync(db);
        if (!await db.Orgs.AnyAsync(o => o.Id == TenantContext.DefaultOrgId))
        { db.Orgs.Add(new Org { Id = TenantContext.DefaultOrgId, Name = "Demo Khuyến mãi", ApiKey = TenantContext.DefaultApiKey }); await db.SaveChangesAsync(); }

        if (!await db.Campaigns.AnyAsync())
        {
            var c = new Campaign
            {
                Code = "TET2026", Name = "Lì xì Tết 2026", Description = "Quét mã trên tem sản phẩm để quay số trúng thưởng.",
                FromDate = DateTime.Today.AddDays(-3), ToDate = DateTime.Today.AddMonths(1),
                Status = CampaignStatus.Running, LoseWeight = 60, BudgetCap = 100_000_000
            };
            db.Campaigns.Add(c); await db.SaveChangesAsync();
            var p1 = new Prize { CampaignId = c.Id, Tier = "Giải Nhất", Name = "Xe máy Honda", Value = 30_000_000, Quantity = 1, Weight = 1 };
            var p2 = new Prize { CampaignId = c.Id, Tier = "Giải Nhì", Name = "Điện thoại", Value = 8_000_000, Quantity = 5, Awarded = 1, Weight = 5 };
            var p3 = new Prize { CampaignId = c.Id, Tier = "Giải Ba", Name = "Voucher 200K", Value = 200_000, Quantity = 100, Awarded = 1, Weight = 40 };
            db.Prizes.AddRange(p1, p2, p3);
            await db.SaveChangesAsync();

            db.Entries.AddRange(
                new Entry { CampaignId = c.Id, Code = "TET-8801", CustomerName = "Nguyễn Hoàng Nam", Phone = "0903112233", Result = PlayResult.Win, PrizeId = p3.Id, PrizeName = p3.Name, Claim = ClaimStatus.Pending },
                new Entry { CampaignId = c.Id, Code = "TET-8802", CustomerName = "Trần Minh Anh", Phone = "0912889900", Result = PlayResult.Win, PrizeId = p2.Id, PrizeName = p2.Name, Claim = ClaimStatus.Claimed },
                new Entry { CampaignId = c.Id, Code = "TET-8803", CustomerName = "Lê Thị Hương", Phone = "0988776655", Result = PlayResult.Lose, Claim = ClaimStatus.None }
            );
            db.Vouchers.AddRange(
                new Voucher { CampaignId = c.Id, Code = "TET-VCH-001", DiscountValue = 200_000, Status = VoucherStatus.Unused, ExpiresAt = DateTime.Today.AddMonths(1) },
                new Voucher { CampaignId = c.Id, Code = "TET-VCH-002", DiscountValue = 200_000, Status = VoucherStatus.Unused, ExpiresAt = DateTime.Today.AddMonths(1) },
                new Voucher { CampaignId = c.Id, Code = "TET-VCH-003", DiscountValue = 500_000, Status = VoucherStatus.Redeemed, RedeemedBy = "Phạm Quốc Bảo", RedeemedPhone = "0909123456", RedeemedAt = DateTime.UtcNow.AddDays(-1), ExpiresAt = DateTime.Today.AddMonths(1) }
            );
            await db.SaveChangesAsync();
        }
    }

    private static async Task MigrateSqliteAutoAsync(AppDbContext db)
    {
        if (!db.Database.IsSqlite()) return;
        var hasBudgetCap = false;
        var conn = db.Database.GetDbConnection();
        var wasOpen = conn.State == System.Data.ConnectionState.Open;
        if (!wasOpen) await conn.OpenAsync();
        try
        {
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "PRAGMA table_info(\"Campaigns\");";
            using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync())
                if (string.Equals(r["name"]?.ToString(), "BudgetCap", StringComparison.OrdinalIgnoreCase))
                    hasBudgetCap = true;
        }
        finally { if (!wasOpen) await conn.CloseAsync(); }

        var sql = new List<string>();
        if (!hasBudgetCap) sql.Add("ALTER TABLE \"Campaigns\" ADD COLUMN \"BudgetCap\" TEXT NOT NULL DEFAULT '0'");
        sql.Add("CREATE TABLE IF NOT EXISTS \"Vouchers\" (\"Id\" INTEGER NOT NULL CONSTRAINT \"PK_Vouchers\" PRIMARY KEY AUTOINCREMENT, \"OrgId\" TEXT NOT NULL, \"CampaignId\" INTEGER NOT NULL, \"Code\" TEXT NOT NULL, \"DiscountValue\" TEXT NOT NULL, \"Status\" INTEGER NOT NULL, \"RedeemedBy\" TEXT NULL, \"RedeemedPhone\" TEXT NULL, \"RedeemedAt\" TEXT NULL, \"ExpiresAt\" TEXT NOT NULL, \"CreatedAt\" TEXT NOT NULL)");
        sql.Add("CREATE UNIQUE INDEX IF NOT EXISTS \"IX_Vouchers_CampaignId_Code\" ON \"Vouchers\" (\"CampaignId\", \"Code\")");

        foreach (var s in sql)
        {
            try { await db.Database.ExecuteSqlRawAsync(s); }
            catch (Exception ex) { Serilog.Log.Debug("MigrateSqliteAutoAsync skipped: {Msg}", ex.Message); }
        }
    }

    private static async Task MigratePostgresAsync(AppDbContext db)
    {
        if (!db.Database.IsNpgsql()) return;
        var def = TenantContext.DefaultOrgId;
        var tables = new[] { "Campaigns", "Prizes", "Entries", "Vouchers" };
        var sql = new List<string> {
            "CREATE TABLE IF NOT EXISTS minipromo.\"Orgs\" (\"Id\" uuid PRIMARY KEY, \"Name\" text NOT NULL DEFAULT '', \"ApiKey\" text NOT NULL DEFAULT '', \"CreatedAt\" timestamp NOT NULL DEFAULT now())",
            "CREATE UNIQUE INDEX IF NOT EXISTS \"IX_Orgs_ApiKey\" ON minipromo.\"Orgs\" (\"ApiKey\")",
            "ALTER TABLE minipromo.\"Campaigns\" ADD COLUMN IF NOT EXISTS \"BudgetCap\" numeric(18,2) NOT NULL DEFAULT 0",
            $"CREATE TABLE IF NOT EXISTS minipromo.\"Vouchers\" (\"Id\" serial PRIMARY KEY, \"OrgId\" uuid NOT NULL DEFAULT '{def}', \"CampaignId\" integer NOT NULL, \"Code\" text NOT NULL DEFAULT '', \"DiscountValue\" numeric(18,2) NOT NULL DEFAULT 0, \"Status\" integer NOT NULL DEFAULT 0, \"RedeemedBy\" text NULL, \"RedeemedPhone\" text NULL, \"RedeemedAt\" timestamp NULL, \"ExpiresAt\" timestamp NOT NULL DEFAULT now(), \"CreatedAt\" timestamp NOT NULL DEFAULT now())",
            "CREATE UNIQUE INDEX IF NOT EXISTS \"IX_Vouchers_CampaignId_Code\" ON minipromo.\"Vouchers\" (\"CampaignId\", \"Code\")"
        };
        foreach (var t in tables) sql.Add($"ALTER TABLE minipromo.\"{t}\" ADD COLUMN IF NOT EXISTS \"OrgId\" uuid NOT NULL DEFAULT '{def}'");
        foreach (var s in sql)
        {
            try { await db.Database.ExecuteSqlRawAsync(s); }
            catch (Exception ex) { Serilog.Log.Debug("MigratePostgresAsync skipped statement: {Msg}", ex.Message); }
        }
    }
}
