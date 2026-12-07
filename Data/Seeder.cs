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

        await SeedRichEnterpriseDataAsync(db);
    }

    /// <summary>Backfill dữ liệu khuyến mãi đa kênh tiếng Việt — 100% idempotent theo mã nghiệp vụ.</summary>
    public static async Task SeedRichEnterpriseDataAsync(AppDbContext db)
    {
        var orgId = TenantContext.DefaultOrgId;
        var today = DateTime.Today;

        var campaignDefs = new (string Code, string Name, string Desc, int FromDays, int ToDays, CampaignStatus Status, int LoseWeight, decimal BudgetCap)[]
        {
            ("TET2026", "Lì xì Tết 2026", "Quét mã trên tem sản phẩm để quay số trúng thưởng.", -3, 30, CampaignStatus.Running, 60, 100_000_000),
            ("TIKTOK-1212", "Flash Sale TikTok 12.12", "Chiến dịch săn deal livestream TikTok Shop khung giờ vàng 12h & 20h.", -10, 25, CampaignStatus.Running, 40, 80_000_000),
            ("VIETQR-15K", "Voucher giảm 15k đổi COD sang VietQR", "Khuyến khích khách hàng chuyển khoản VietQR khi nhận hàng để giảm chi phí thu hộ COD.", -20, 45, CampaignStatus.Running, 0, 150_000_000),
            ("MINISVC-VIP", "Tri ân Khách bảo dưỡng MiniService", "Ưu đãi dành cho chủ xe hoàn tất lệnh sửa chữa định kỳ tại hệ thống xưởng dịch vụ.", -15, 60, CampaignStatus.Running, 35, 120_000_000),
            ("B2B-CUOINAM", "Khuyến mãi B2B Quà tặng cuối năm", "Chương trình chiết khấu và tặng quà tri ân đại lý, khách hàng doanh nghiệp mua lô.", -25, 40, CampaignStatus.Running, 20, 300_000_000),
            ("SHOWROOM-VIP", "Quay thưởng Khách VIP MiniShowroom", "Vòng quay may mắn tại quầy lễ tân MiniShowroom dành cho khách hàng ký hợp đồng.", -12, 50, CampaignStatus.Running, 50, 200_000_000),
            ("ZALO-OA-NEW", "Ưu đãi Khách hàng mới Zalo OA", "Tặng mã giảm giá cho khách hàng quan tâm Zalo OA và kích hoạt tem điện tử lần đầu.", -18, 60, CampaignStatus.Running, 15, 60_000_000),
            ("SHOPEE-MEGA", "Siêu Hội Thương hiệu Shopee Mall", "Quét mã QR in trên phiếu đóng gói đơn hàng Shopee Mall để nhận quà hoàn xu.", -7, 21, CampaignStatus.Running, 45, 90_000_000),
            ("XAKHO-PHUKIEN", "Xả kho Phụ kiện Chính hãng Quý trước", "Chiến dịch thanh lý phụ kiện, thảm lót sàn và camera hành trình phiên bản tiêu chuẩn.", -65, -5, CampaignStatus.Ended, 55, 50_000_000)
        };

        var campMap = new Dictionary<string, Campaign>(StringComparer.OrdinalIgnoreCase);
        foreach (var cd in campaignDefs)
        {
            var existing = await db.Campaigns.IgnoreQueryFilters().FirstOrDefaultAsync(c => c.Code == cd.Code);
            if (existing == null)
            {
                existing = new Campaign
                {
                    OrgId = orgId,
                    Code = cd.Code,
                    Name = cd.Name,
                    Description = cd.Desc,
                    FromDate = today.AddDays(cd.FromDays),
                    ToDate = today.AddDays(cd.ToDays),
                    Status = cd.Status,
                    LoseWeight = cd.LoseWeight,
                    BudgetCap = cd.BudgetCap
                };
                db.Campaigns.Add(existing);
                await db.SaveChangesAsync();
            }
            campMap[cd.Code] = existing;
        }

        var prizeDefs = new (string CampCode, string Tier, string Name, decimal Value, int Quantity, int Awarded, int Weight)[]
        {
            ("TET2026", "Giải Nhất", "Xe máy Honda", 30_000_000, 1, 0, 1),
            ("TET2026", "Giải Nhì", "Điện thoại", 8_000_000, 5, 1, 5),
            ("TET2026", "Giải Ba", "Voucher 200K", 200_000, 100, 1, 40),

            ("TIKTOK-1212", "Giải Đặc biệt", "Tai nghe Sony WH-1000XM5", 7_500_000, 2, 1, 2),
            ("TIKTOK-1212", "Giải Nhì", "Combo Quà Livestream 500K", 500_000, 30, 6, 15),
            ("TIKTOK-1212", "Giải Khuyến khích", "Mã Freeship & Giảm 50K", 50_000, 500, 42, 60),

            ("VIETQR-15K", "Ưu đãi trực tiếp", "Giảm 15.000đ thanh toán VietQR", 15_000, 5000, 310, 80),
            ("VIETQR-15K", "Quà may mắn", "Hoàn tiền VietQR 100.000đ", 100_000, 100, 12, 10),
            ("VIETQR-15K", "Giải Tháng", "Loa Bluetooth JBL Charge 5", 3_500_000, 3, 0, 2),

            ("MINISVC-VIP", "Giải Nhất", "Gói Bảo dưỡng 1 năm miễn phí", 6_000_000, 5, 1, 3),
            ("MINISVC-VIP", "Giải Nhì", "Thay dầu động cơ & Lọc nhớt", 850_000, 40, 8, 20),
            ("MINISVC-VIP", "Giải Ba", "Voucher Rửa xe & Khử khuẩn 250K", 250_000, 150, 24, 50),

            ("B2B-CUOINAM", "Hạng Kim Cương", "Tặng 1 Tủ mát trưng bày điểm bán", 18_000_000, 3, 1, 2),
            ("B2B-CUOINAM", "Hạng Vàng", "Giỏ quà Tết Doanh nghiệp Cao cấp", 2_500_000, 40, 9, 15),
            ("B2B-CUOINAM", "Hạng Bạc", "Chiết khấu đơn hàng kế tiếp 1.000K", 1_000_000, 120, 18, 40),

            ("SHOWROOM-VIP", "Giải Nhất", "Camera hành trình 4K + Lắp đặt", 5_200_000, 8, 2, 5),
            ("SHOWROOM-VIP", "Giải Nhì", "Phim cách nhiệt gói tiêu chuẩn", 3_800_000, 15, 3, 10),
            ("SHOWROOM-VIP", "Giải Ba", "Bơm lốp điện tử MiniShowroom", 750_000, 60, 14, 35),

            ("ZALO-OA-NEW", "Quà Chào bạn mới", "Voucher 100K đơn từ 499K", 100_000, 300, 55, 65),
            ("ZALO-OA-NEW", "Quà Tương tác", "Bình giữ nhiệt Lock&Lock", 320_000, 50, 9, 20),

            ("SHOPEE-MEGA", "Giải Nhất", "Pin sạc dự phòng Anker 20.000mAh", 1_450_000, 15, 3, 8),
            ("SHOPEE-MEGA", "Giải Ba", "Voucher Shopee Mall 80K", 80_000, 400, 67, 55),

            ("XAKHO-PHUKIEN", "Thanh lý 1", "Thảm lót sàn TPE giảm 50%", 600_000, 50, 38, 40),
            ("XAKHO-PHUKIEN", "Thanh lý 2", "Bộ vệ sinh nội thất 150K", 150_000, 120, 95, 50)
        };

        var prizeMap = new Dictionary<string, Prize>(StringComparer.OrdinalIgnoreCase);
        bool addedPrizes = false;
        foreach (var pd in prizeDefs)
        {
            if (!campMap.TryGetValue(pd.CampCode, out var camp)) continue;
            var existing = await db.Prizes.IgnoreQueryFilters()
                .FirstOrDefaultAsync(p => p.OrgId == camp.OrgId && p.CampaignId == camp.Id && p.Name == pd.Name);
            if (existing == null)
            {
                existing = new Prize
                {
                    OrgId = camp.OrgId,
                    CampaignId = camp.Id,
                    Tier = pd.Tier,
                    Name = pd.Name,
                    Value = pd.Value,
                    Quantity = pd.Quantity,
                    Awarded = pd.Awarded,
                    Weight = pd.Weight
                };
                db.Prizes.Add(existing);
                addedPrizes = true;
            }
            prizeMap[$"{pd.CampCode}::{pd.Name}"] = existing;
        }
        if (addedPrizes) await db.SaveChangesAsync();

        var entryDefs = new (string CampCode, string Code, string CustomerName, string Phone, PlayResult Result, string? PrizeName, ClaimStatus Claim, int DaysAgo)[]
        {
            ("TET2026", "TET-8801", "Nguyễn Hoàng Nam", "0903112233", PlayResult.Win, "Voucher 200K", ClaimStatus.Pending, 2),
            ("TET2026", "TET-8802", "Trần Minh Anh", "0912889900", PlayResult.Win, "Điện thoại", ClaimStatus.Claimed, 2),
            ("TET2026", "TET-8803", "Lê Thị Hương", "0988776655", PlayResult.Lose, null, ClaimStatus.None, 1),

            ("TIKTOK-1212", "TT12-0001", "Phạm Bảo Ngọc", "0934112201", PlayResult.Win, "Tai nghe Sony WH-1000XM5", ClaimStatus.Claimed, 5),
            ("TIKTOK-1212", "TT12-0002", "Đỗ Gia Huy", "0977223344", PlayResult.Win, "Combo Quà Livestream 500K", ClaimStatus.Pending, 3),
            ("TIKTOK-1212", "TT12-0003", "Vũ Thảo Vy", "0908554433", PlayResult.Lose, null, ClaimStatus.None, 2),

            ("VIETQR-15K", "VQR-2601", "Trịnh Quang Hải", "0918445566", PlayResult.Win, "Giảm 15.000đ thanh toán VietQR", ClaimStatus.Claimed, 4),
            ("VIETQR-15K", "VQR-2602", "Ngô Thanh Tâm", "0945778899", PlayResult.Win, "Hoàn tiền VietQR 100.000đ", ClaimStatus.Claimed, 3),

            ("MINISVC-VIP", "SVC-9901", "Hoàng Văn Dũng", "0902334455", PlayResult.Win, "Gói Bảo dưỡng 1 năm miễn phí", ClaimStatus.Claimed, 6),
            ("MINISVC-VIP", "SVC-9902", "Lý Thị Mai", "0919667788", PlayResult.Win, "Thay dầu động cơ & Lọc nhớt", ClaimStatus.Pending, 1),
            ("MINISVC-VIP", "SVC-9903", "Bùi Đức Thịnh", "0963119922", PlayResult.Lose, null, ClaimStatus.None, 1),

            ("B2B-CUOINAM", "B2B-7001", "Công ty TNHH TM Đại Phát", "0901223388", PlayResult.Win, "Tặng 1 Tủ mát trưng bày điểm bán", ClaimStatus.Claimed, 8),
            ("B2B-CUOINAM", "B2B-7002", "Nhà phân phối Minh Long", "0913556699", PlayResult.Win, "Giỏ quà Tết Doanh nghiệp Cao cấp", ClaimStatus.Pending, 2),

            ("SHOWROOM-VIP", "SR-5501", "Nguyễn Tấn Tài", "0982110099", PlayResult.Win, "Camera hành trình 4K + Lắp đặt", ClaimStatus.Claimed, 4),
            ("SHOWROOM-VIP", "SR-5502", "Đặng Thu Trang", "0937998811", PlayResult.Win, "Bơm lốp điện tử MiniShowroom", ClaimStatus.Pending, 1),

            ("ZALO-OA-NEW", "ZLO-3101", "Huỳnh Minh Khôi", "0906771122", PlayResult.Win, "Voucher 100K đơn từ 499K", ClaimStatus.Claimed, 3),
            ("SHOPEE-MEGA", "SPM-4201", "Phan Thị Kim Ngân", "0971443322", PlayResult.Win, "Pin sạc dự phòng Anker 20.000mAh", ClaimStatus.Pending, 2),
            ("XAKHO-PHUKIEN", "XAK-1001", "Tô Quốc Trung", "0909887711", PlayResult.Win, "Thảm lót sàn TPE giảm 50%", ClaimStatus.Claimed, 15)
        };

        bool addedEntries = false;
        foreach (var ed in entryDefs)
        {
            if (!campMap.TryGetValue(ed.CampCode, out var camp)) continue;
            var exists = await db.Entries.IgnoreQueryFilters()
                .AnyAsync(e => e.CampaignId == camp.Id && e.Code == ed.Code);
            if (exists) continue;
            int? prizeId = null;
            if (ed.PrizeName != null && prizeMap.TryGetValue($"{ed.CampCode}::{ed.PrizeName}", out var pz))
                prizeId = pz.Id;

            db.Entries.Add(new Entry
            {
                OrgId = camp.OrgId,
                CampaignId = camp.Id,
                Code = ed.Code,
                CustomerName = ed.CustomerName,
                Phone = ed.Phone,
                Result = ed.Result,
                PrizeId = prizeId,
                PrizeName = ed.PrizeName,
                Claim = ed.Claim,
                CreatedAt = DateTime.UtcNow.AddDays(-ed.DaysAgo)
            });
            addedEntries = true;
        }
        if (addedEntries) await db.SaveChangesAsync();

        var voucherDefs = new (string CampCode, string Code, decimal Value, VoucherStatus Status, string? By, string? Phone, int? RedeemedDaysAgo, int ExpireDays)[]
        {
            ("TET2026", "TET-VCH-001", 200_000, VoucherStatus.Unused, null, null, null, 30),
            ("TET2026", "TET-VCH-002", 200_000, VoucherStatus.Unused, null, null, null, 30),
            ("TET2026", "TET-VCH-003", 500_000, VoucherStatus.Redeemed, "Phạm Quốc Bảo", "0909123456", 1, 30),

            ("TIKTOK-1212", "TT12-VCH-001", 120_000, VoucherStatus.Redeemed, "Nguyễn Thị Hồng Nhung", "0912001122", 3, 25),
            ("TIKTOK-1212", "TT12-VCH-002", 120_000, VoucherStatus.Unused, null, null, null, 25),
            ("TIKTOK-1212", "TT12-VCH-003", 50_000, VoucherStatus.Unused, null, null, null, 25),

            ("VIETQR-15K", "VQR15-0001", 15_000, VoucherStatus.Redeemed, "Lê Văn Tuấn", "0903445566", 2, 45),
            ("VIETQR-15K", "VQR15-0002", 15_000, VoucherStatus.Redeemed, "Trần Mỹ Linh", "0987665544", 1, 45),
            ("VIETQR-15K", "VQR15-0003", 15_000, VoucherStatus.Unused, null, null, null, 45),
            ("VIETQR-15K", "VQR15-0004", 15_000, VoucherStatus.Unused, null, null, null, 45),

            ("MINISVC-VIP", "SVC-VCH-101", 250_000, VoucherStatus.Redeemed, "Hoàng Anh Tú", "0915334455", 4, 60),
            ("MINISVC-VIP", "SVC-VCH-102", 500_000, VoucherStatus.Unused, null, null, null, 60),
            ("MINISVC-VIP", "SVC-VCH-103", 250_000, VoucherStatus.Unused, null, null, null, 60),

            ("B2B-CUOINAM", "B2B-VCH-201", 1_000_000, VoucherStatus.Redeemed, "Công ty CP Cơ khí Á Châu", "0901889977", 5, 40),
            ("B2B-CUOINAM", "B2B-VCH-202", 1_000_000, VoucherStatus.Unused, null, null, null, 40),
            ("B2B-CUOINAM", "B2B-VCH-203", 2_000_000, VoucherStatus.Unused, null, null, null, 40),

            ("SHOWROOM-VIP", "VIP-SR-301", 500_000, VoucherStatus.Redeemed, "Vũ Minh Khang", "0938112299", 2, 50),
            ("SHOWROOM-VIP", "VIP-SR-302", 500_000, VoucherStatus.Unused, null, null, null, 50),

            ("ZALO-OA-NEW", "ZLO-VCH-401", 100_000, VoucherStatus.Redeemed, "Đoàn Ngọc Lan", "0966223311", 1, 60),
            ("ZALO-OA-NEW", "ZLO-VCH-402", 100_000, VoucherStatus.Unused, null, null, null, 60),

            ("SHOPEE-MEGA", "SPM-VCH-501", 80_000, VoucherStatus.Unused, null, null, null, 21),
            ("SHOPEE-MEGA", "SPM-VCH-502", 80_000, VoucherStatus.Redeemed, "Châu Bảo Trâm", "0907556633", 2, 21),

            ("XAKHO-PHUKIEN", "XAK-VCH-901", 300_000, VoucherStatus.Expired, null, null, null, -5),
            ("XAKHO-PHUKIEN", "XAK-VCH-902", 150_000, VoucherStatus.Redeemed, "Nguyễn Thành Đạt", "0914778800", 12, -5)
        };

        bool addedVouchers = false;
        foreach (var vd in voucherDefs)
        {
            if (!campMap.TryGetValue(vd.CampCode, out var camp)) continue;
            var exists = await db.Vouchers.IgnoreQueryFilters()
                .AnyAsync(v => v.CampaignId == camp.Id && v.Code == vd.Code);
            if (exists) continue;
            db.Vouchers.Add(new Voucher
            {
                OrgId = camp.OrgId,
                CampaignId = camp.Id,
                Code = vd.Code,
                DiscountValue = vd.Value,
                Status = vd.Status,
                RedeemedBy = vd.By,
                RedeemedPhone = vd.Phone,
                RedeemedAt = vd.RedeemedDaysAgo.HasValue ? DateTime.UtcNow.AddDays(-vd.RedeemedDaysAgo.Value) : null,
                ExpiresAt = today.AddDays(vd.ExpireDays)
            });
            addedVouchers = true;
        }
        if (addedVouchers) await db.SaveChangesAsync();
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
