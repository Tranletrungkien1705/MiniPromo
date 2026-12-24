using Microsoft.EntityFrameworkCore;
using MiniPromo.Models;

namespace MiniPromo.Data;

public static class Seeder
{
    public static async Task SeedAsync(AppDbContext db)
    {
        // Hai tiến trình khởi động cùng lúc (rolling deploy) phải lần lượt tạo bảng và nạp dữ liệu
        await using var startupLock = await VinaCore.Core.Data.VinaSafeMigrator.LockStartupAsync(Microsoft.EntityFrameworkCore.RelationalDatabaseFacadeExtensions.GetConnectionString(db.Database) ?? "", "minipromo");
        db.Seeding = true; // dữ liệu mẫu tạo cho nhiều tổ chức cùng lúc
        try { await SeedCoreAsync(db); } finally { db.Seeding = false; }
    }

    private static async Task SeedCoreAsync(AppDbContext db)
    {
        await db.Database.EnsureCreatedAsync();
        await VinaCore.Data.VinaEfSchemaHealer.EnsureSchemaAsync(db);
        await MigrateSqliteAutoAsync(db);
        await MigratePostgresAsync(db);

        var defOrg = await db.Orgs.FirstOrDefaultAsync(o => o.Id == TenantContext.DefaultOrgId);
        if (defOrg == null)
        {
            db.Orgs.Add(new Org
            {
                Id = TenantContext.DefaultOrgId,
                Code = "VNC-PROMO",
                Name = "Demo Khuyến mãi",
                TaxCode = "0108998877",
                ChannelScope = "Omnichannel",
                ApiKey = TenantContext.DefaultApiKey,
                IsActive = true
            });
            await db.SaveChangesAsync();
        }
        else if (string.IsNullOrWhiteSpace(defOrg.Code))
        {
            defOrg.Code = "VNC-PROMO";
            defOrg.TaxCode ??= "0108998877";
            defOrg.ChannelScope ??= "Omnichannel";
            defOrg.IsActive = true;
            await db.SaveChangesAsync();
        }

        if (!await db.Orgs.AnyAsync(o => o.Code == "VNC-NORTH"))
        {
            db.Orgs.Add(new Org
            {
                Id = new Guid("aaaaaaaa-0000-4000-8000-000000000002"),
                Code = "VNC-NORTH",
                Name = "Bán lẻ & Showroom Miền Bắc",
                TaxCode = "0109887766",
                ChannelScope = "Showroom · B2B",
                ApiKey = "promo-north-2026",
                IsActive = true
            });
            await db.SaveChangesAsync();
        }

        await SeedRichEnterpriseDataAsync(db);
        await SeedWave23Async(db);
    }

    /// <summary>Backfill dữ liệu khuyến mãi đa kênh tiếng Việt — 100% idempotent theo mã nghiệp vụ.</summary>
    public static async Task SeedRichEnterpriseDataAsync(AppDbContext db)
    {
        var orgId = TenantContext.DefaultOrgId;
        var today = DateTime.Today;

        var campaignDefs = new (string Code, string Name, string Desc, string Channel, int FromDays, int ToDays, CampaignStatus Status, ApprovalStatus AppStatus, int LoseWeight, decimal BudgetCap, decimal EstGmv, string? PauseReason)[]
        {
            ("TET2026", "Lì xì Tết 2026", "Quét mã trên tem sản phẩm để quay số trúng thưởng.", "Omnichannel", -3, 30, CampaignStatus.Running, ApprovalStatus.Approved, 60, 100_000_000, 680_000_000, null),
            ("TIKTOK-1212", "Flash Sale TikTok 12.12", "Chiến dịch săn deal livestream TikTok Shop khung giờ vàng 12h & 20h.", "TikTok Shop", -10, 25, CampaignStatus.Running, ApprovalStatus.Approved, 40, 80_000_000, 520_000_000, null),
            ("VIETQR-15K", "Voucher giảm 15k đổi COD sang VietQR", "Khuyến khích khách hàng chuyển khoản VietQR khi nhận hàng để giảm chi phí thu hộ COD.", "VietQR POS", -20, 45, CampaignStatus.Running, ApprovalStatus.Approved, 0, 150_000_000, 940_000_000, null),
            ("MINISVC-VIP", "Tri ân Khách bảo dưỡng MiniService", "Ưu đãi dành cho chủ xe hoàn tất lệnh sửa chữa định kỳ tại hệ thống xưởng dịch vụ.", "Showroom", -15, 60, CampaignStatus.Running, ApprovalStatus.Approved, 35, 120_000_000, 790_000_000, null),
            ("B2B-CUOINAM", "Khuyến mãi B2B Quà tặng cuối năm", "Chương trình chiết khấu và tặng quà tri ân đại lý, khách hàng doanh nghiệp mua lô.", "B2B", -25, 40, CampaignStatus.Running, ApprovalStatus.Approved, 20, 300_000_000, 2_150_000_000, null),
            ("SHOWROOM-VIP", "Quay thưởng Khách VIP MiniShowroom", "Vòng quay may mắn tại quầy lễ tân MiniShowroom dành cho khách hàng ký hợp đồng.", "Showroom", -12, 50, CampaignStatus.Running, ApprovalStatus.Approved, 50, 200_000_000, 1_420_000_000, null),
            ("ZALO-OA-NEW", "Ưu đãi Khách hàng mới Zalo OA", "Tặng mã giảm giá cho khách hàng quan tâm Zalo OA và kích hoạt tem điện tử lần đầu.", "Zalo OA", -18, 60, CampaignStatus.Running, ApprovalStatus.Approved, 15, 60_000_000, 360_000_000, null),
            ("SHOPEE-MEGA", "Siêu Hội Thương hiệu Shopee Mall", "Quét mã QR in trên phiếu đóng gói đơn hàng Shopee Mall để nhận quà hoàn xu.", "Shopee Mall", -7, 21, CampaignStatus.Running, ApprovalStatus.Approved, 45, 90_000_000, 610_000_000, null),
            ("XAKHO-PHUKIEN", "Xả kho Phụ kiện Chính hãng Quý trước", "Chiến dịch thanh lý phụ kiện, thảm lót sàn và camera hành trình phiên bản tiêu chuẩn.", "Omnichannel", -65, -5, CampaignStatus.Ended, ApprovalStatus.Approved, 55, 50_000_000, 410_000_000, null),
            ("Q3-VIP-PENDING", "Ưu đãi Đối tác Chiến lược Q3", "Gói voucher chiết khấu B2B và quà tặng doanh nghiệp đang chờ Giám đốc Tài chính phê duyệt.", "B2B", 1, 45, CampaignStatus.PendingApproval, ApprovalStatus.Pending, 30, 120_000_000, 0, null),
            ("FLASH-ZERO-CAP", "Flash Sale Giới hạn Ngân sách 5Tr", "Chiến dịch thử nghiệm cơ chế tự động tạm dừng khi tiêu thụ đủ 100% trần ngân sách.", "TikTok Shop", -14, 15, CampaignStatus.Paused, ApprovalStatus.Approved, 25, 5_000_000, 82_000_000, "Tự động tạm dừng: Đã đạt 100% trần ngân sách (BudgetCap)")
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
                    Channel = cd.Channel,
                    FromDate = today.AddDays(cd.FromDays),
                    ToDate = today.AddDays(cd.ToDays),
                    Status = cd.Status,
                    ApprovalStatus = cd.AppStatus,
                    SubmittedBy = "Nguyễn Minh Anh",
                    SubmittedAt = DateTime.UtcNow.AddDays(-5),
                    ApprovedBy = cd.AppStatus == ApprovalStatus.Approved ? "Trần Bảo Ngọc (CFO)" : null,
                    ApprovedAt = cd.AppStatus == ApprovalStatus.Approved ? DateTime.UtcNow.AddDays(-4) : null,
                    PauseReason = cd.PauseReason,
                    LoseWeight = cd.LoseWeight,
                    BudgetCap = cd.BudgetCap,
                    EstimatedGmv = cd.EstGmv
                };
                db.Campaigns.Add(existing);
                await db.SaveChangesAsync();
            }
            else if (string.IsNullOrWhiteSpace(existing.Channel) || existing.Channel == "Omnichannel" && cd.Channel != "Omnichannel")
            {
                existing.Channel = cd.Channel;
                existing.ApprovalStatus = existing.ApprovalStatus == ApprovalStatus.None ? cd.AppStatus : existing.ApprovalStatus;
                existing.ApprovedBy ??= cd.AppStatus == ApprovalStatus.Approved ? "Trần Bảo Ngọc (CFO)" : null;
                if (existing.EstimatedGmv == 0 && cd.EstGmv > 0) existing.EstimatedGmv = cd.EstGmv;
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
            ("XAKHO-PHUKIEN", "Thanh lý 2", "Bộ vệ sinh nội thất 150K", 150_000, 120, 95, 50),

            ("Q3-VIP-PENDING", "Hạng Vàng", "Gói quà Đối tác Chiến lược 5Tr", 5_000_000, 10, 0, 10),
            ("Q3-VIP-PENDING", "Hạng Bạc", "Voucher B2B 1.000K", 1_000_000, 50, 0, 30),

            ("FLASH-ZERO-CAP", "Flash Deal", "Tai nghe TWS Flash Sale", 500_000, 10, 10, 50)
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
                Channel = camp.Channel,
                DeviceFingerprint = $"DEV-{Math.Abs(ed.Phone.GetHashCode()) % 9000 + 1000}",
                IpAddress = "113.190.42.18",
                Result = ed.Result,
                PrizeId = prizeId,
                PrizeName = ed.PrizeName,
                Claim = ed.Claim,
                ClaimedAt = ed.Claim == ClaimStatus.Claimed ? DateTime.UtcNow.AddDays(-1) : null,
                CreatedAt = DateTime.UtcNow.AddDays(-ed.DaysAgo)
            });
            addedEntries = true;
        }
        if (addedEntries) await db.SaveChangesAsync();

        // Seed Voucher Batches (idempotent)
        var batchDefs = new (string BatchCode, string CampCode, string Name, string Prefix, VoucherDiscountType Type, decimal Val, decimal Pct, decimal MaxCap, decimal MinOrder, bool Stackable)[]
        {
            ("BATCH-TET-200K", "TET2026", "Lô Lì xì Tết 200K (Đơn từ 500K)", "TET-VCH", VoucherDiscountType.FixedAmount, 200_000, 0, 0, 500_000, false),
            ("BATCH-VQR-15K", "VIETQR-15K", "Lô VietQR 15K (Cộng dồn)", "VQR15", VoucherDiscountType.FixedAmount, 15_000, 0, 0, 100_000, true),
            ("BATCH-TT12-10P", "TIKTOK-1212", "Lô TikTok Giảm 10% (Tối đa 150K)", "TT12", VoucherDiscountType.Percent, 120_000, 10, 150_000, 400_000, true),
            ("BATCH-B2B-VIP", "B2B-CUOINAM", "Lô B2B Cuối năm (Đơn từ 5Tr)", "B2B-VCH", VoucherDiscountType.FixedAmount, 1_000_000, 0, 0, 5_000_000, false)
        };
        var batchMap = new Dictionary<string, VoucherBatch>(StringComparer.OrdinalIgnoreCase);
        foreach (var bd in batchDefs)
        {
            if (!campMap.TryGetValue(bd.CampCode, out var camp)) continue;
            var b = await db.VoucherBatches.IgnoreQueryFilters().FirstOrDefaultAsync(x => x.OrgId == orgId && x.BatchCode == bd.BatchCode);
            if (b == null)
            {
                b = new VoucherBatch
                {
                    OrgId = orgId, CampaignId = camp.Id, BatchCode = bd.BatchCode, BatchName = bd.Name,
                    Prefix = bd.Prefix, DiscountType = bd.Type, DiscountValue = bd.Val, DiscountPercent = bd.Pct,
                    MaxDiscountAmount = bd.MaxCap, MinOrderAmount = bd.MinOrder, IsStackable = bd.Stackable,
                    TotalGenerated = 3, ExpiresAt = camp.ToDate, CreatedBy = "Nguyễn Minh Anh"
                };
                db.VoucherBatches.Add(b);
                await db.SaveChangesAsync();
            }
            batchMap[bd.BatchCode] = b;
        }

        var voucherDefs = new (string CampCode, string Code, decimal Value, VoucherStatus Status, string? By, string? Phone, int? RedeemedDaysAgo, int ExpireDays, string? BatchCode, VoucherDiscountType DType, decimal DPct, decimal MaxCap, decimal MinOrder, bool Stackable)[]
        {
            ("TET2026", "TET-VCH-001", 200_000, VoucherStatus.Unused, null, null, null, 30, "BATCH-TET-200K", VoucherDiscountType.FixedAmount, 0, 0, 500_000, false),
            ("TET2026", "TET-VCH-002", 200_000, VoucherStatus.Unused, null, null, null, 30, "BATCH-TET-200K", VoucherDiscountType.FixedAmount, 0, 0, 500_000, false),
            ("TET2026", "TET-VCH-003", 500_000, VoucherStatus.Redeemed, "Phạm Quốc Bảo", "0909123456", 1, 30, "BATCH-TET-200K", VoucherDiscountType.FixedAmount, 0, 0, 500_000, false),

            ("TIKTOK-1212", "TT12-VCH-001", 120_000, VoucherStatus.Redeemed, "Nguyễn Thị Hồng Nhung", "0912001122", 3, 25, "BATCH-TT12-10P", VoucherDiscountType.Percent, 10, 150_000, 400_000, true),
            ("TIKTOK-1212", "TT12-VCH-002", 120_000, VoucherStatus.Unused, null, null, null, 25, "BATCH-TT12-10P", VoucherDiscountType.Percent, 10, 150_000, 400_000, true),
            ("TIKTOK-1212", "TT12-VCH-003", 50_000, VoucherStatus.Unused, null, null, null, 25, null, VoucherDiscountType.FixedAmount, 0, 0, 200_000, true),

            ("VIETQR-15K", "VQR15-0001", 15_000, VoucherStatus.Redeemed, "Lê Văn Tuấn", "0903445566", 2, 45, "BATCH-VQR-15K", VoucherDiscountType.FixedAmount, 0, 0, 100_000, true),
            ("VIETQR-15K", "VQR15-0002", 15_000, VoucherStatus.Redeemed, "Trần Mỹ Linh", "0987665544", 1, 45, "BATCH-VQR-15K", VoucherDiscountType.FixedAmount, 0, 0, 100_000, true),
            ("VIETQR-15K", "VQR15-0003", 15_000, VoucherStatus.Unused, null, null, null, 45, "BATCH-VQR-15K", VoucherDiscountType.FixedAmount, 0, 0, 100_000, true),
            ("VIETQR-15K", "VQR15-0004", 15_000, VoucherStatus.Unused, null, null, null, 45, "BATCH-VQR-15K", VoucherDiscountType.FixedAmount, 0, 0, 100_000, true),

            ("MINISVC-VIP", "SVC-VCH-101", 250_000, VoucherStatus.Redeemed, "Hoàng Anh Tú", "0915334455", 4, 60, null, VoucherDiscountType.FixedAmount, 0, 0, 800_000, false),
            ("MINISVC-VIP", "SVC-VCH-102", 500_000, VoucherStatus.Unused, null, null, null, 60, null, VoucherDiscountType.FixedAmount, 0, 0, 1_500_000, false),
            ("MINISVC-VIP", "SVC-VCH-103", 250_000, VoucherStatus.Unused, null, null, null, 60, null, VoucherDiscountType.FixedAmount, 0, 0, 500_000, true),

            ("B2B-CUOINAM", "B2B-VCH-201", 1_000_000, VoucherStatus.Redeemed, "Công ty CP Cơ khí Á Châu", "0901889977", 5, 40, "BATCH-B2B-VIP", VoucherDiscountType.FixedAmount, 0, 0, 5_000_000, false),
            ("B2B-CUOINAM", "B2B-VCH-202", 1_000_000, VoucherStatus.Unused, null, null, null, 40, "BATCH-B2B-VIP", VoucherDiscountType.FixedAmount, 0, 0, 5_000_000, false),
            ("B2B-CUOINAM", "B2B-VCH-203", 2_000_000, VoucherStatus.Unused, null, null, null, 40, "BATCH-B2B-VIP", VoucherDiscountType.FixedAmount, 0, 0, 10_000_000, false),

            ("SHOWROOM-VIP", "VIP-SR-301", 500_000, VoucherStatus.Redeemed, "Vũ Minh Khang", "0938112299", 2, 50, null, VoucherDiscountType.FixedAmount, 0, 0, 2_000_000, false),
            ("SHOWROOM-VIP", "VIP-SR-302", 500_000, VoucherStatus.Unused, null, null, null, 50, null, VoucherDiscountType.FixedAmount, 0, 0, 2_000_000, false),

            ("ZALO-OA-NEW", "ZLO-VCH-401", 100_000, VoucherStatus.Redeemed, "Đoàn Ngọc Lan", "0966223311", 1, 60, null, VoucherDiscountType.FixedAmount, 0, 0, 499_000, true),
            ("ZALO-OA-NEW", "ZLO-VCH-402", 100_000, VoucherStatus.Unused, null, null, null, 60, null, VoucherDiscountType.FixedAmount, 0, 0, 499_000, true),

            ("SHOPEE-MEGA", "SPM-VCH-501", 80_000, VoucherStatus.Unused, null, null, null, 21, null, VoucherDiscountType.FixedAmount, 0, 0, 300_000, true),
            ("SHOPEE-MEGA", "SPM-VCH-502", 80_000, VoucherStatus.Redeemed, "Châu Bảo Trâm", "0907556633", 2, 21, null, VoucherDiscountType.FixedAmount, 0, 0, 300_000, true),

            ("XAKHO-PHUKIEN", "XAK-VCH-901", 300_000, VoucherStatus.Expired, null, null, null, -5, null, VoucherDiscountType.FixedAmount, 0, 0, 0, false),
            ("XAKHO-PHUKIEN", "XAK-VCH-902", 150_000, VoucherStatus.Redeemed, "Nguyễn Thành Đạt", "0914778800", 12, -5, null, VoucherDiscountType.FixedAmount, 0, 0, 0, false)
        };

        bool addedVouchers = false;
        foreach (var vd in voucherDefs)
        {
            if (!campMap.TryGetValue(vd.CampCode, out var camp)) continue;
            var existingV = await db.Vouchers.IgnoreQueryFilters()
                .FirstOrDefaultAsync(v => v.CampaignId == camp.Id && v.Code == vd.Code);
            int? batchId = vd.BatchCode != null && batchMap.TryGetValue(vd.BatchCode, out var b) ? b.Id : null;
            if (existingV == null)
            {
                db.Vouchers.Add(new Voucher
                {
                    OrgId = camp.OrgId,
                    CampaignId = camp.Id,
                    BatchId = batchId,
                    Code = vd.Code,
                    DiscountType = vd.DType,
                    DiscountValue = vd.Value,
                    DiscountPercent = vd.DPct,
                    MaxDiscountAmount = vd.MaxCap,
                    MinOrderAmount = vd.MinOrder,
                    IsStackable = vd.Stackable,
                    Status = vd.Status,
                    RedeemedBy = vd.By,
                    RedeemedPhone = vd.Phone,
                    RedeemedAt = vd.RedeemedDaysAgo.HasValue ? DateTime.UtcNow.AddDays(-vd.RedeemedDaysAgo.Value) : null,
                    ActualDiscountApplied = vd.Status == VoucherStatus.Redeemed ? vd.Value : null,
                    ExpiresAt = today.AddDays(vd.ExpireDays)
                });
                addedVouchers = true;
            }
            else if (existingV.MinOrderAmount == 0 && vd.MinOrder > 0)
            {
                existingV.BatchId ??= batchId;
                existingV.DiscountType = vd.DType;
                existingV.DiscountPercent = vd.DPct;
                existingV.MaxDiscountAmount = vd.MaxCap;
                existingV.MinOrderAmount = vd.MinOrder;
                existingV.IsStackable = vd.Stackable;
                addedVouchers = true;
            }
        }
        if (addedVouchers) await db.SaveChangesAsync();

        // Sync Campaign BudgetUsed based on awarded prizes + redeemed vouchers (if not yet populated)
        bool syncedBudget = false;
        foreach (var camp in campMap.Values)
        {
            if (camp.BudgetUsed == 0)
            {
                var pSum = await db.Prizes.IgnoreQueryFilters()
                    .Where(p => p.CampaignId == camp.Id)
                    .Select(p => p.Value * p.Awarded).ToListAsync();
                var vSum = await db.Vouchers.IgnoreQueryFilters()
                    .Where(v => v.CampaignId == camp.Id && v.Status == VoucherStatus.Redeemed)
                    .Select(v => v.ActualDiscountApplied ?? v.DiscountValue).ToListAsync();
                var totalUsed = pSum.Sum() + vSum.Sum();
                if (totalUsed > 0)
                {
                    camp.BudgetUsed = totalUsed;
                    syncedBudget = true;
                }
            }
        }
        if (syncedBudget) await db.SaveChangesAsync();

        // Seed Anti-Fraud Rules
        var ruleDefs = new (string Code, string Name, AntiFraudRuleType Type, int Max, int WinHrs, AntiFraudAction Act, string Desc)[]
        {
            ("AF-PHONE-DAY", "Giới hạn lượt quay theo SĐT (24h)", AntiFraudRuleType.MaxPlaysPerPhone, 5, 24, AntiFraudAction.Block, "Chặn mỗi số điện thoại tối đa 5 lượt quay/24 giờ để chống săn thưởng tự động."),
            ("AF-DEVICE-DAY", "Giới hạn lượt quay theo Thiết bị (24h)", AntiFraudRuleType.MaxPlaysPerDevice, 8, 24, AntiFraudAction.Block, "Chặn thiết bị có cùng Device Fingerprint quay vượt 8 lượt/ngày."),
            ("AF-REDEEM-DAY", "Giới hạn đổi Voucher theo SĐT (24h)", AntiFraudRuleType.MaxRedemptionsPerPhone, 3, 24, AntiFraudAction.Block, "Mỗi SĐT chỉ được áp dụng tối đa 3 mã voucher/24 giờ."),
            ("AF-COOLDOWN-1H", "Kiểm soát tần suất quay liên tục (1h)", AntiFraudRuleType.DailyCooldown, 3, 1, AntiFraudAction.Warn, "Cảnh báo khi cùng SĐT quay vượt 3 lần trong vòng 1 giờ.")
        };
        bool addedRules = false;
        foreach (var rd in ruleDefs)
        {
            if (await db.AntiFraudRules.IgnoreQueryFilters().AnyAsync(r => r.OrgId == orgId && r.RuleCode == rd.Code)) continue;
            db.AntiFraudRules.Add(new AntiFraudRule
            {
                OrgId = orgId, RuleCode = rd.Code, RuleName = rd.Name, RuleType = rd.Type,
                MaxThreshold = rd.Max, WindowHours = rd.WinHrs, Action = rd.Act, IsActive = true, Description = rd.Desc
            });
            addedRules = true;
        }
        if (addedRules) await db.SaveChangesAsync();

        // Seed BlockedEntries history
        if (!await db.BlockedEntries.IgnoreQueryFilters().AnyAsync(b => b.OrgId == orgId))
        {
            db.BlockedEntries.AddRange(
                new BlockedEntry { OrgId = orgId, CampaignCode = "TET2026", EntryCode = "BOT-9981", Phone = "0909000111", DeviceFingerprint = "DEV-FARM-88", IpAddress = "42.118.14.9", RuleCode = "AF-PHONE-DAY", RuleName = "Giới hạn lượt quay theo SĐT (24h)", ActionTaken = "Blocked", Reason = "SĐT 0909000111 vượt ngưỡng 5 lượt/24h", EstimatedSavedValue = 8_000_000, CreatedAt = DateTime.UtcNow.AddDays(-2) },
                new BlockedEntry { OrgId = orgId, CampaignCode = "TIKTOK-1212", EntryCode = "TT-SPAM-02", Phone = "0911222333", DeviceFingerprint = "EMU-X86-12", IpAddress = "14.161.22.5", RuleCode = "AF-DEVICE-DAY", RuleName = "Giới hạn lượt quay theo Thiết bị (24h)", ActionTaken = "Blocked", Reason = "Thiết bị EMU-X86-12 vượt ngưỡng 8 lượt/24h", EstimatedSavedValue = 7_500_000, CreatedAt = DateTime.UtcNow.AddDays(-1) },
                new BlockedEntry { OrgId = orgId, CampaignCode = "VIETQR-15K", EntryCode = "VQR15-BULK", Phone = "0988111222", DeviceFingerprint = "DEV-POS-03", IpAddress = "113.190.12.7", RuleCode = "AF-REDEEM-DAY", RuleName = "Giới hạn đổi Voucher theo SĐT (24h)", ActionTaken = "Blocked", Reason = "SĐT 0988111222 vượt 3 lần đổi voucher/24h", EstimatedSavedValue = 150_000, CreatedAt = DateTime.UtcNow.AddHours(-16) },
                new BlockedEntry { OrgId = orgId, CampaignCode = "SHOWROOM-VIP", EntryCode = "SR-BOT-09", Phone = "0933444555", DeviceFingerprint = "DEV-CLONE-07", IpAddress = "27.72.88.19", RuleCode = "AF-DEVICE-DAY", RuleName = "Giới hạn lượt quay theo Thiết bị (24h)", ActionTaken = "Blocked", Reason = "Nghi vấn giả lập thiết bị quay thưởng Showroom", EstimatedSavedValue = 5_200_000, CreatedAt = DateTime.UtcNow.AddHours(-6) },
                new BlockedEntry { OrgId = orgId, CampaignCode = "SHOPEE-MEGA", EntryCode = "SPM-DUP-77", Phone = "0977888999", DeviceFingerprint = "DEV-9021", IpAddress = "171.244.10.3", RuleCode = "AF-COOLDOWN-1H", RuleName = "Kiểm soát tần suất quay liên tục (1h)", ActionTaken = "Warned", Reason = "Tần suất quay nhanh bất thường trong 1 giờ", EstimatedSavedValue = 1_450_000, CreatedAt = DateTime.UtcNow.AddHours(-2) }
            );
            await db.SaveChangesAsync();
        }
    }

    private static async Task MigrateSqliteAutoAsync(AppDbContext db)
    {
        if (!db.Database.IsSqlite()) return;
        var sql = new List<string>
        {
            "ALTER TABLE \"Orgs\" ADD COLUMN \"Code\" TEXT NOT NULL DEFAULT ''",
            "ALTER TABLE \"Orgs\" ADD COLUMN \"TaxCode\" TEXT NULL",
            "ALTER TABLE \"Orgs\" ADD COLUMN \"ChannelScope\" TEXT NULL",
            "ALTER TABLE \"Orgs\" ADD COLUMN \"IsActive\" INTEGER NOT NULL DEFAULT 1",
            "ALTER TABLE \"Campaigns\" ADD COLUMN \"BudgetCap\" TEXT NOT NULL DEFAULT '0'",
            "ALTER TABLE \"Campaigns\" ADD COLUMN \"BudgetReserved\" TEXT NOT NULL DEFAULT '0'",
            "ALTER TABLE \"Campaigns\" ADD COLUMN \"BudgetUsed\" TEXT NOT NULL DEFAULT '0'",
            "ALTER TABLE \"Campaigns\" ADD COLUMN \"BudgetRefunded\" TEXT NOT NULL DEFAULT '0'",
            "ALTER TABLE \"Campaigns\" ADD COLUMN \"EstimatedGmv\" TEXT NOT NULL DEFAULT '0'",
            "ALTER TABLE \"Campaigns\" ADD COLUMN \"Channel\" TEXT NOT NULL DEFAULT 'Omnichannel'",
            "ALTER TABLE \"Campaigns\" ADD COLUMN \"ApprovalStatus\" INTEGER NOT NULL DEFAULT 0",
            "ALTER TABLE \"Campaigns\" ADD COLUMN \"SubmittedBy\" TEXT NULL",
            "ALTER TABLE \"Campaigns\" ADD COLUMN \"SubmittedAt\" TEXT NULL",
            "ALTER TABLE \"Campaigns\" ADD COLUMN \"ApprovedBy\" TEXT NULL",
            "ALTER TABLE \"Campaigns\" ADD COLUMN \"ApprovedAt\" TEXT NULL",
            "ALTER TABLE \"Campaigns\" ADD COLUMN \"RejectReason\" TEXT NULL",
            "ALTER TABLE \"Campaigns\" ADD COLUMN \"PauseReason\" TEXT NULL",
            "ALTER TABLE \"Campaigns\" ADD COLUMN \"StackingGroup\" TEXT NOT NULL DEFAULT 'DEFAULT'",
            "ALTER TABLE \"Campaigns\" ADD COLUMN \"Priority\" INTEGER NOT NULL DEFAULT 100",
            "ALTER TABLE \"Campaigns\" ADD COLUMN \"TradeDeptNotificationNo\" TEXT NULL",
            "ALTER TABLE \"Campaigns\" ADD COLUMN \"IsConcentratedPromo\" INTEGER NOT NULL DEFAULT 0",
            "ALTER TABLE \"Campaigns\" ADD COLUMN \"UpdatedAt\" TEXT NOT NULL DEFAULT '2026-01-01'",
            "ALTER TABLE \"Prizes\" ADD COLUMN \"DailyMaxQuota\" INTEGER NULL",
            "ALTER TABLE \"Prizes\" ADD COLUMN \"ColorHex\" TEXT NULL",
            "ALTER TABLE \"Prizes\" ADD COLUMN \"UpdatedAt\" TEXT NOT NULL DEFAULT '2026-01-01'",
            "ALTER TABLE \"Entries\" ADD COLUMN \"DeviceFingerprint\" TEXT NULL",
            "ALTER TABLE \"Entries\" ADD COLUMN \"IpAddress\" TEXT NULL",
            "ALTER TABLE \"Entries\" ADD COLUMN \"Channel\" TEXT NULL",
            "ALTER TABLE \"Entries\" ADD COLUMN \"ClaimNotes\" TEXT NULL",
            "ALTER TABLE \"Entries\" ADD COLUMN \"ClaimedAt\" TEXT NULL",
            "CREATE TABLE IF NOT EXISTS \"VoucherBatches\" (\"Id\" INTEGER NOT NULL CONSTRAINT \"PK_VoucherBatches\" PRIMARY KEY AUTOINCREMENT, \"OrgId\" TEXT NOT NULL, \"CampaignId\" INTEGER NOT NULL, \"BatchCode\" TEXT NOT NULL, \"BatchName\" TEXT NOT NULL, \"Prefix\" TEXT NOT NULL, \"DiscountType\" INTEGER NOT NULL DEFAULT 0, \"DiscountValue\" TEXT NOT NULL DEFAULT '0', \"DiscountPercent\" TEXT NOT NULL DEFAULT '0', \"MaxDiscountAmount\" TEXT NOT NULL DEFAULT '0', \"MinOrderAmount\" TEXT NOT NULL DEFAULT '0', \"IsStackable\" INTEGER NOT NULL DEFAULT 0, \"StackingGroup\" TEXT NOT NULL DEFAULT 'VOUCHER', \"TotalGenerated\" INTEGER NOT NULL DEFAULT 0, \"ExpiresAt\" TEXT NOT NULL, \"CreatedBy\" TEXT NULL, \"CreatedAt\" TEXT NOT NULL)",
            "CREATE UNIQUE INDEX IF NOT EXISTS \"IX_VoucherBatches_OrgId_BatchCode\" ON \"VoucherBatches\" (\"OrgId\", \"BatchCode\")",
            "CREATE TABLE IF NOT EXISTS \"Vouchers\" (\"Id\" INTEGER NOT NULL CONSTRAINT \"PK_Vouchers\" PRIMARY KEY AUTOINCREMENT, \"OrgId\" TEXT NOT NULL, \"CampaignId\" INTEGER NOT NULL, \"Code\" TEXT NOT NULL, \"DiscountValue\" TEXT NOT NULL, \"Status\" INTEGER NOT NULL, \"RedeemedBy\" TEXT NULL, \"RedeemedPhone\" TEXT NULL, \"RedeemedAt\" TEXT NULL, \"ExpiresAt\" TEXT NOT NULL, \"CreatedAt\" TEXT NOT NULL)",
            "CREATE UNIQUE INDEX IF NOT EXISTS \"IX_Vouchers_CampaignId_Code\" ON \"Vouchers\" (\"CampaignId\", \"Code\")",
            "ALTER TABLE \"Vouchers\" ADD COLUMN \"BatchId\" INTEGER NULL",
            "ALTER TABLE \"Vouchers\" ADD COLUMN \"DiscountType\" INTEGER NOT NULL DEFAULT 0",
            "ALTER TABLE \"Vouchers\" ADD COLUMN \"DiscountPercent\" TEXT NOT NULL DEFAULT '0'",
            "ALTER TABLE \"Vouchers\" ADD COLUMN \"MaxDiscountAmount\" TEXT NOT NULL DEFAULT '0'",
            "ALTER TABLE \"Vouchers\" ADD COLUMN \"MinOrderAmount\" TEXT NOT NULL DEFAULT '0'",
            "ALTER TABLE \"Vouchers\" ADD COLUMN \"IsStackable\" INTEGER NOT NULL DEFAULT 0",
            "ALTER TABLE \"Vouchers\" ADD COLUMN \"StackingGroup\" TEXT NOT NULL DEFAULT 'VOUCHER'",
            "ALTER TABLE \"Vouchers\" ADD COLUMN \"RedeemedOrderRef\" TEXT NULL",
            "ALTER TABLE \"Vouchers\" ADD COLUMN \"RedeemedOrderAmount\" TEXT NULL",
            "ALTER TABLE \"Vouchers\" ADD COLUMN \"ActualDiscountApplied\" TEXT NULL",
            "ALTER TABLE \"Vouchers\" ADD COLUMN \"VoidReason\" TEXT NULL",
            "CREATE TABLE IF NOT EXISTS \"AntiFraudRules\" (\"Id\" INTEGER NOT NULL CONSTRAINT \"PK_AntiFraudRules\" PRIMARY KEY AUTOINCREMENT, \"OrgId\" TEXT NOT NULL, \"RuleCode\" TEXT NOT NULL, \"RuleName\" TEXT NOT NULL, \"RuleType\" INTEGER NOT NULL, \"MaxThreshold\" INTEGER NOT NULL DEFAULT 5, \"WindowHours\" INTEGER NOT NULL DEFAULT 24, \"Action\" INTEGER NOT NULL DEFAULT 0, \"IsActive\" INTEGER NOT NULL DEFAULT 1, \"Description\" TEXT NULL, \"CreatedAt\" TEXT NOT NULL, \"UpdatedAt\" TEXT NOT NULL)",
            "CREATE UNIQUE INDEX IF NOT EXISTS \"IX_AntiFraudRules_OrgId_RuleCode\" ON \"AntiFraudRules\" (\"OrgId\", \"RuleCode\")",
            "CREATE TABLE IF NOT EXISTS \"BlockedEntries\" (\"Id\" INTEGER NOT NULL CONSTRAINT \"PK_BlockedEntries\" PRIMARY KEY AUTOINCREMENT, \"OrgId\" TEXT NOT NULL, \"CampaignId\" INTEGER NULL, \"CampaignCode\" TEXT NULL, \"EntryCode\" TEXT NULL, \"Phone\" TEXT NULL, \"DeviceFingerprint\" TEXT NULL, \"IpAddress\" TEXT NULL, \"RuleCode\" TEXT NOT NULL, \"RuleName\" TEXT NOT NULL, \"ActionTaken\" TEXT NOT NULL, \"Reason\" TEXT NOT NULL, \"EstimatedSavedValue\" TEXT NOT NULL DEFAULT '0', \"CreatedAt\" TEXT NOT NULL)",
            "CREATE TABLE IF NOT EXISTS \"PromotionRules\" (\"Id\" INTEGER NOT NULL CONSTRAINT \"PK_PromotionRules\" PRIMARY KEY AUTOINCREMENT, \"OrgId\" TEXT NOT NULL, \"CampaignId\" INTEGER NOT NULL, \"RuleCode\" TEXT NOT NULL, \"RuleName\" TEXT NOT NULL, \"TriggerType\" TEXT NOT NULL, \"MinOrderAmount\" TEXT NOT NULL, \"MinQty\" INTEGER NOT NULL, \"TargetTier\" TEXT NULL, \"DiscountType\" INTEGER NOT NULL, \"DiscountValue\" TEXT NOT NULL, \"DiscountPercent\" TEXT NOT NULL, \"MaxDiscountAmount\" TEXT NOT NULL, \"StackingGroup\" TEXT NOT NULL, \"StackingPolicy\" TEXT NOT NULL, \"Priority\" INTEGER NOT NULL, \"IsConcentratedPromo\" INTEGER NOT NULL, \"IsActive\" INTEGER NOT NULL, \"CreatedAt\" TEXT NOT NULL)",
            "CREATE TABLE IF NOT EXISTS \"StackingMatrices\" (\"Id\" INTEGER NOT NULL CONSTRAINT \"PK_StackingMatrices\" PRIMARY KEY AUTOINCREMENT, \"OrgId\" TEXT NOT NULL, \"MatrixCode\" TEXT NOT NULL, \"PrimaryGroup\" TEXT NOT NULL, \"SecondaryGroup\" TEXT NOT NULL, \"Compatibility\" TEXT NOT NULL, \"Reason\" TEXT NOT NULL, \"IsActive\" INTEGER NOT NULL)",
            "CREATE TABLE IF NOT EXISTS \"FlashSaleSlots\" (\"Id\" INTEGER NOT NULL CONSTRAINT \"PK_FlashSaleSlots\" PRIMARY KEY AUTOINCREMENT, \"OrgId\" TEXT NOT NULL, \"CampaignId\" INTEGER NOT NULL, \"SlotCode\" TEXT NOT NULL, \"SlotName\" TEXT NOT NULL, \"StartAt\" TEXT NOT NULL, \"EndAt\" TEXT NOT NULL, \"MaxOrderQtyPerUser\" INTEGER NOT NULL, \"Status\" TEXT NOT NULL)",
            "CREATE TABLE IF NOT EXISTS \"FlashSaleItems\" (\"Id\" INTEGER NOT NULL CONSTRAINT \"PK_FlashSaleItems\" PRIMARY KEY AUTOINCREMENT, \"OrgId\" TEXT NOT NULL, \"SlotId\" INTEGER NOT NULL, \"SkuCode\" TEXT NOT NULL, \"SkuName\" TEXT NOT NULL, \"OriginalPrice\" TEXT NOT NULL, \"FlashPrice\" TEXT NOT NULL, \"AllocatedQuota\" INTEGER NOT NULL, \"SoldQty\" INTEGER NOT NULL, \"ReservedQty\" INTEGER NOT NULL)",
            "CREATE TABLE IF NOT EXISTS \"StockReservations\" (\"Id\" INTEGER NOT NULL CONSTRAINT \"PK_StockReservations\" PRIMARY KEY AUTOINCREMENT, \"OrgId\" TEXT NOT NULL, \"ReservationId\" TEXT NOT NULL, \"SlotId\" INTEGER NOT NULL, \"ItemId\" INTEGER NOT NULL, \"SkuCode\" TEXT NOT NULL, \"CustomerPhone\" TEXT NOT NULL, \"Qty\" INTEGER NOT NULL, \"VoucherCode\" TEXT NULL, \"DiscountApplied\" TEXT NOT NULL, \"Status\" TEXT NOT NULL, \"OrderRef\" TEXT NULL, \"ExpiresAt\" TEXT NOT NULL, \"CreatedAt\" TEXT NOT NULL)",
            "CREATE TABLE IF NOT EXISTS \"Bundles\" (\"Id\" INTEGER NOT NULL CONSTRAINT \"PK_Bundles\" PRIMARY KEY AUTOINCREMENT, \"OrgId\" TEXT NOT NULL, \"CampaignId\" INTEGER NOT NULL, \"BundleCode\" TEXT NOT NULL, \"BundleName\" TEXT NOT NULL, \"RegularPriceTotal\" TEXT NOT NULL, \"BundlePrice\" TEXT NOT NULL, \"SkuSummary\" TEXT NOT NULL, \"StockQty\" INTEGER NOT NULL, \"SoldQty\" INTEGER NOT NULL, \"IsActive\" INTEGER NOT NULL)",
            "CREATE TABLE IF NOT EXISTS \"SerialBatches\" (\"Id\" INTEGER NOT NULL CONSTRAINT \"PK_SerialBatches\" PRIMARY KEY AUTOINCREMENT, \"OrgId\" TEXT NOT NULL, \"CampaignId\" INTEGER NOT NULL, \"BatchCode\" TEXT NOT NULL, \"BatchName\" TEXT NOT NULL, \"Prefix\" TEXT NOT NULL, \"Channel\" TEXT NOT NULL, \"TotalCount\" INTEGER NOT NULL, \"IssuedCount\" INTEGER NOT NULL, \"ScannedCount\" INTEGER NOT NULL, \"Status\" TEXT NOT NULL, \"CreatedAt\" TEXT NOT NULL)",
            "CREATE TABLE IF NOT EXISTS \"SerialCodes\" (\"Id\" INTEGER NOT NULL CONSTRAINT \"PK_SerialCodes\" PRIMARY KEY AUTOINCREMENT, \"OrgId\" TEXT NOT NULL, \"BatchId\" INTEGER NOT NULL, \"CampaignId\" INTEGER NOT NULL, \"SerialNumber\" TEXT NOT NULL, \"Status\" TEXT NOT NULL, \"IssuedToPhone\" TEXT NULL, \"IssuedAt\" TEXT NULL, \"ScannedAt\" TEXT NULL)",
            "CREATE TABLE IF NOT EXISTS \"BudgetLedgers\" (\"Id\" INTEGER NOT NULL CONSTRAINT \"PK_BudgetLedgers\" PRIMARY KEY AUTOINCREMENT, \"OrgId\" TEXT NOT NULL, \"CampaignId\" INTEGER NOT NULL, \"CampaignCode\" TEXT NOT NULL, \"EntryType\" TEXT NOT NULL, \"RefCode\" TEXT NOT NULL, \"Amount\" TEXT NOT NULL, \"BalanceAfter\" TEXT NOT NULL, \"Note\" TEXT NOT NULL, \"CreatedBy\" TEXT NOT NULL, \"CreatedAt\" TEXT NOT NULL)",
            "CREATE TABLE IF NOT EXISTS \"TradeDeptFilings\" (\"Id\" INTEGER NOT NULL CONSTRAINT \"PK_TradeDeptFilings\" PRIMARY KEY AUTOINCREMENT, \"OrgId\" TEXT NOT NULL, \"CampaignId\" INTEGER NOT NULL, \"CampaignCode\" TEXT NOT NULL, \"FilingNo\" TEXT NOT NULL, \"AuthorityName\" TEXT NOT NULL, \"PromoForm\" TEXT NOT NULL, \"RegisteredAt\" TEXT NOT NULL, \"TotalPrizeValue\" TEXT NOT NULL, \"MaxDiscountPctApplied\" TEXT NOT NULL, \"IsConcentratedProgram\" INTEGER NOT NULL, \"UnclaimedPrizeValue\" TEXT NOT NULL, \"StateDutyPayable50Pct\" TEXT NOT NULL, \"FilingStatus\" TEXT NOT NULL, \"ResultReportDueAt\" TEXT NOT NULL, \"Notes\" TEXT NULL)",
            "CREATE TABLE IF NOT EXISTS \"ClaimFulfillments\" (\"Id\" INTEGER NOT NULL CONSTRAINT \"PK_ClaimFulfillments\" PRIMARY KEY AUTOINCREMENT, \"OrgId\" TEXT NOT NULL, \"EntryId\" INTEGER NOT NULL, \"CampaignId\" INTEGER NOT NULL, \"CampaignCode\" TEXT NOT NULL, \"CustomerName\" TEXT NOT NULL, \"Phone\" TEXT NOT NULL, \"IdCardNo\" TEXT NOT NULL, \"TaxCode\" TEXT NOT NULL, \"PrizeName\" TEXT NOT NULL, \"PrizeValue\" TEXT NOT NULL, \"PitTaxAmount\" TEXT NOT NULL, \"NetPrizeValue\" TEXT NOT NULL, \"DeliveryStatus\" TEXT NOT NULL, \"TrackingCode\" TEXT NULL, \"DeliveredAt\" TEXT NULL, \"CreatedAt\" TEXT NOT NULL)",
            "CREATE TABLE IF NOT EXISTS \"RoutingForms\" (\"Id\" INTEGER NOT NULL CONSTRAINT \"PK_RoutingForms\" PRIMARY KEY AUTOINCREMENT, \"OrgId\" TEXT NOT NULL, \"FormCode\" TEXT NOT NULL, \"FormName\" TEXT NOT NULL, \"CampaignId\" INTEGER NOT NULL, \"CampaignCode\" TEXT NOT NULL, \"Description\" TEXT NULL, \"Channel\" TEXT NOT NULL, \"FieldsJson\" TEXT NOT NULL, \"RulesJson\" TEXT NOT NULL, \"DefaultPolicyId\" INTEGER NULL, \"SubmissionCount\" INTEGER NOT NULL DEFAULT 0, \"QualifiedCount\" INTEGER NOT NULL DEFAULT 0, \"IsActive\" INTEGER NOT NULL DEFAULT 1, \"CreatedAt\" TEXT NOT NULL, \"UpdatedAt\" TEXT NOT NULL)",
            "CREATE UNIQUE INDEX IF NOT EXISTS \"IX_RoutingForms_OrgId_FormCode\" ON \"RoutingForms\" (\"OrgId\", \"FormCode\")",
            "CREATE TABLE IF NOT EXISTS \"AssignmentPolicies\" (\"Id\" INTEGER NOT NULL CONSTRAINT \"PK_AssignmentPolicies\" PRIMARY KEY AUTOINCREMENT, \"OrgId\" TEXT NOT NULL, \"PolicyCode\" TEXT NOT NULL, \"PolicyName\" TEXT NOT NULL, \"CampaignId\" INTEGER NULL, \"Channel\" TEXT NOT NULL, \"Strategy\" TEXT NOT NULL, \"RoundRobinCursor\" INTEGER NOT NULL DEFAULT 0, \"IsActive\" INTEGER NOT NULL DEFAULT 1, \"CreatedAt\" TEXT NOT NULL, \"UpdatedAt\" TEXT NOT NULL)",
            "CREATE UNIQUE INDEX IF NOT EXISTS \"IX_AssignmentPolicies_OrgId_PolicyCode\" ON \"AssignmentPolicies\" (\"OrgId\", \"PolicyCode\")",
            "CREATE TABLE IF NOT EXISTS \"AgentAssignmentPoolMembers\" (\"Id\" INTEGER NOT NULL CONSTRAINT \"PK_AgentAssignmentPoolMembers\" PRIMARY KEY AUTOINCREMENT, \"OrgId\" TEXT NOT NULL, \"PolicyId\" INTEGER NOT NULL, \"AgentCode\" TEXT NOT NULL, \"AgentName\" TEXT NOT NULL, \"AgentEmail\" TEXT NULL, \"TeamName\" TEXT NOT NULL, \"Weight\" INTEGER NOT NULL DEFAULT 1, \"CurrentWeight\" INTEGER NOT NULL DEFAULT 0, \"MaxDailyCapacity\" INTEGER NOT NULL DEFAULT 50, \"AssignedToday\" INTEGER NOT NULL DEFAULT 0, \"TotalAssigned\" INTEGER NOT NULL DEFAULT 0, \"IsAvailable\" INTEGER NOT NULL DEFAULT 1, \"LastAssignedAt\" TEXT NULL)",
            "CREATE UNIQUE INDEX IF NOT EXISTS \"IX_AgentAssignmentPoolMembers_PolicyId_AgentCode\" ON \"AgentAssignmentPoolMembers\" (\"PolicyId\", \"AgentCode\")",
            "CREATE TABLE IF NOT EXISTS \"PromoBookingAssignments\" (\"Id\" INTEGER NOT NULL CONSTRAINT \"PK_PromoBookingAssignments\" PRIMARY KEY AUTOINCREMENT, \"OrgId\" TEXT NOT NULL, \"BookingCode\" TEXT NOT NULL, \"CampaignId\" INTEGER NOT NULL, \"CampaignCode\" TEXT NOT NULL, \"RoutingFormId\" INTEGER NULL, \"PolicyId\" INTEGER NULL, \"AssignedMemberId\" INTEGER NULL, \"AssignedAgentCode\" TEXT NULL, \"AssignedAgentName\" TEXT NULL, \"CustomerName\" TEXT NOT NULL, \"CustomerPhone\" TEXT NOT NULL, \"CustomerTier\" TEXT NOT NULL, \"EstimatedOrderValue\" TEXT NOT NULL DEFAULT '0', \"VoucherCode\" TEXT NULL, \"ScheduledAt\" TEXT NOT NULL, \"Status\" TEXT NOT NULL, \"QualificationScore\" INTEGER NOT NULL DEFAULT 0, \"AnswersJson\" TEXT NOT NULL DEFAULT '{}', \"NoShowReason\" TEXT NULL, \"NoShowMarkedAt\" TEXT NULL, \"CreatedAt\" TEXT NOT NULL, \"UpdatedAt\" TEXT NOT NULL)",
            "CREATE UNIQUE INDEX IF NOT EXISTS \"IX_PromoBookingAssignments_OrgId_BookingCode\" ON \"PromoBookingAssignments\" (\"OrgId\", \"BookingCode\")",
            "CREATE TABLE IF NOT EXISTS \"NoShowRecoveryLogs\" (\"Id\" INTEGER NOT NULL CONSTRAINT \"PK_NoShowRecoveryLogs\" PRIMARY KEY AUTOINCREMENT, \"OrgId\" TEXT NOT NULL, \"CampaignId\" INTEGER NOT NULL, \"CampaignCode\" TEXT NOT NULL, \"BookingId\" INTEGER NULL, \"VoucherId\" INTEGER NULL, \"VoucherCode\" TEXT NULL, \"CustomerName\" TEXT NOT NULL, \"CustomerPhone\" TEXT NOT NULL, \"AssignedAgentCode\" TEXT NULL, \"TriggerReason\" TEXT NOT NULL, \"SequenceStep\" INTEGER NOT NULL DEFAULT 1, \"Channel\" TEXT NOT NULL, \"RecoveryVoucherCode\" TEXT NULL, \"Status\" TEXT NOT NULL, \"MessagePreview\" TEXT NOT NULL, \"ScheduledSendAt\" TEXT NOT NULL, \"SentAt\" TEXT NULL, \"CreatedAt\" TEXT NOT NULL)"
        };
        await ExecuteDdlListIgnoreErrorsAsync(db, sql, "MigrateSqliteAutoAsync");
    }

    private static async Task MigratePostgresAsync(AppDbContext db)
    {
        if (!db.Database.IsNpgsql()) return;
        var def = TenantContext.DefaultOrgId;
        var tables = new[] { "Campaigns", "Prizes", "Entries", "VoucherBatches", "Vouchers", "AntiFraudRules", "BlockedEntries" };
        var sql = new List<string>
        {
            "CREATE TABLE IF NOT EXISTS minipromo.\"Orgs\" (\"Id\" uuid PRIMARY KEY, \"Code\" text NOT NULL DEFAULT '', \"Name\" text NOT NULL DEFAULT '', \"TaxCode\" text NULL, \"ChannelScope\" text NULL, \"ApiKey\" text NOT NULL DEFAULT '', \"IsActive\" boolean NOT NULL DEFAULT true, \"CreatedAt\" timestamp NOT NULL DEFAULT now())",
            "ALTER TABLE minipromo.\"Orgs\" ADD COLUMN IF NOT EXISTS \"Code\" text NOT NULL DEFAULT ''",
            "ALTER TABLE minipromo.\"Orgs\" ADD COLUMN IF NOT EXISTS \"TaxCode\" text NULL",
            "ALTER TABLE minipromo.\"Orgs\" ADD COLUMN IF NOT EXISTS \"ChannelScope\" text NULL",
            "ALTER TABLE minipromo.\"Orgs\" ADD COLUMN IF NOT EXISTS \"IsActive\" boolean NOT NULL DEFAULT true",
            "CREATE UNIQUE INDEX IF NOT EXISTS \"IX_Orgs_ApiKey\" ON minipromo.\"Orgs\" (\"ApiKey\")",

            "ALTER TABLE minipromo.\"Campaigns\" ADD COLUMN IF NOT EXISTS \"BudgetCap\" numeric(18,2) NOT NULL DEFAULT 0",
            "ALTER TABLE minipromo.\"Campaigns\" ADD COLUMN IF NOT EXISTS \"BudgetReserved\" numeric(18,2) NOT NULL DEFAULT 0",
            "ALTER TABLE minipromo.\"Campaigns\" ADD COLUMN IF NOT EXISTS \"BudgetUsed\" numeric(18,2) NOT NULL DEFAULT 0",
            "ALTER TABLE minipromo.\"Campaigns\" ADD COLUMN IF NOT EXISTS \"BudgetRefunded\" numeric(18,2) NOT NULL DEFAULT 0",
            "ALTER TABLE minipromo.\"Campaigns\" ADD COLUMN IF NOT EXISTS \"EstimatedGmv\" numeric(18,2) NOT NULL DEFAULT 0",
            "ALTER TABLE minipromo.\"Campaigns\" ADD COLUMN IF NOT EXISTS \"Channel\" text NOT NULL DEFAULT 'Omnichannel'",
            "ALTER TABLE minipromo.\"Campaigns\" ADD COLUMN IF NOT EXISTS \"ApprovalStatus\" integer NOT NULL DEFAULT 0",
            "ALTER TABLE minipromo.\"Campaigns\" ADD COLUMN IF NOT EXISTS \"SubmittedBy\" text NULL",
            "ALTER TABLE minipromo.\"Campaigns\" ADD COLUMN IF NOT EXISTS \"SubmittedAt\" timestamp NULL",
            "ALTER TABLE minipromo.\"Campaigns\" ADD COLUMN IF NOT EXISTS \"ApprovedBy\" text NULL",
            "ALTER TABLE minipromo.\"Campaigns\" ADD COLUMN IF NOT EXISTS \"ApprovedAt\" timestamp NULL",
            "ALTER TABLE minipromo.\"Campaigns\" ADD COLUMN IF NOT EXISTS \"RejectReason\" text NULL",
            "ALTER TABLE minipromo.\"Campaigns\" ADD COLUMN IF NOT EXISTS \"PauseReason\" text NULL",
            "ALTER TABLE minipromo.\"Campaigns\" ADD COLUMN IF NOT EXISTS \"StackingGroup\" text NOT NULL DEFAULT 'DEFAULT'",
            "ALTER TABLE minipromo.\"Campaigns\" ADD COLUMN IF NOT EXISTS \"Priority\" integer NOT NULL DEFAULT 100",
            "ALTER TABLE minipromo.\"Campaigns\" ADD COLUMN IF NOT EXISTS \"TradeDeptNotificationNo\" text NULL",
            "ALTER TABLE minipromo.\"Campaigns\" ADD COLUMN IF NOT EXISTS \"IsConcentratedPromo\" boolean NOT NULL DEFAULT false",
            "ALTER TABLE minipromo.\"Campaigns\" ADD COLUMN IF NOT EXISTS \"UpdatedAt\" timestamp NOT NULL DEFAULT now()",

            "ALTER TABLE minipromo.\"Prizes\" ADD COLUMN IF NOT EXISTS \"DailyMaxQuota\" integer NULL",
            "ALTER TABLE minipromo.\"Prizes\" ADD COLUMN IF NOT EXISTS \"ColorHex\" text NULL",
            "ALTER TABLE minipromo.\"Prizes\" ADD COLUMN IF NOT EXISTS \"UpdatedAt\" timestamp NOT NULL DEFAULT now()",

            "ALTER TABLE minipromo.\"Entries\" ADD COLUMN IF NOT EXISTS \"DeviceFingerprint\" text NULL",
            "ALTER TABLE minipromo.\"Entries\" ADD COLUMN IF NOT EXISTS \"IpAddress\" text NULL",
            "ALTER TABLE minipromo.\"Entries\" ADD COLUMN IF NOT EXISTS \"Channel\" text NULL",
            "ALTER TABLE minipromo.\"Entries\" ADD COLUMN IF NOT EXISTS \"ClaimNotes\" text NULL",
            "ALTER TABLE minipromo.\"Entries\" ADD COLUMN IF NOT EXISTS \"ClaimedAt\" timestamp NULL",

            $"CREATE TABLE IF NOT EXISTS minipromo.\"VoucherBatches\" (\"Id\" serial PRIMARY KEY, \"OrgId\" uuid NOT NULL DEFAULT '{def}', \"CampaignId\" integer NOT NULL, \"BatchCode\" text NOT NULL DEFAULT '', \"BatchName\" text NOT NULL DEFAULT '', \"Prefix\" text NOT NULL DEFAULT '', \"DiscountType\" integer NOT NULL DEFAULT 0, \"DiscountValue\" numeric(18,2) NOT NULL DEFAULT 0, \"DiscountPercent\" numeric(5,2) NOT NULL DEFAULT 0, \"MaxDiscountAmount\" numeric(18,2) NOT NULL DEFAULT 0, \"MinOrderAmount\" numeric(18,2) NOT NULL DEFAULT 0, \"IsStackable\" boolean NOT NULL DEFAULT false, \"StackingGroup\" text NOT NULL DEFAULT 'VOUCHER', \"TotalGenerated\" integer NOT NULL DEFAULT 0, \"ExpiresAt\" timestamp NOT NULL DEFAULT now(), \"CreatedBy\" text NULL, \"CreatedAt\" timestamp NOT NULL DEFAULT now())",
            "CREATE UNIQUE INDEX IF NOT EXISTS \"IX_VoucherBatches_OrgId_BatchCode\" ON minipromo.\"VoucherBatches\" (\"OrgId\", \"BatchCode\")",

            $"CREATE TABLE IF NOT EXISTS minipromo.\"Vouchers\" (\"Id\" serial PRIMARY KEY, \"OrgId\" uuid NOT NULL DEFAULT '{def}', \"CampaignId\" integer NOT NULL, \"Code\" text NOT NULL DEFAULT '', \"DiscountValue\" numeric(18,2) NOT NULL DEFAULT 0, \"Status\" integer NOT NULL DEFAULT 0, \"RedeemedBy\" text NULL, \"RedeemedPhone\" text NULL, \"RedeemedAt\" timestamp NULL, \"ExpiresAt\" timestamp NOT NULL DEFAULT now(), \"CreatedAt\" timestamp NOT NULL DEFAULT now())",
            "CREATE UNIQUE INDEX IF NOT EXISTS \"IX_Vouchers_CampaignId_Code\" ON minipromo.\"Vouchers\" (\"CampaignId\", \"Code\")",
            "ALTER TABLE minipromo.\"Vouchers\" ADD COLUMN IF NOT EXISTS \"BatchId\" integer NULL",
            "ALTER TABLE minipromo.\"Vouchers\" ADD COLUMN IF NOT EXISTS \"DiscountType\" integer NOT NULL DEFAULT 0",
            "ALTER TABLE minipromo.\"Vouchers\" ADD COLUMN IF NOT EXISTS \"DiscountPercent\" numeric(5,2) NOT NULL DEFAULT 0",
            "ALTER TABLE minipromo.\"Vouchers\" ADD COLUMN IF NOT EXISTS \"MaxDiscountAmount\" numeric(18,2) NOT NULL DEFAULT 0",
            "ALTER TABLE minipromo.\"Vouchers\" ADD COLUMN IF NOT EXISTS \"MinOrderAmount\" numeric(18,2) NOT NULL DEFAULT 0",
            "ALTER TABLE minipromo.\"Vouchers\" ADD COLUMN IF NOT EXISTS \"IsStackable\" boolean NOT NULL DEFAULT false",
            "ALTER TABLE minipromo.\"Vouchers\" ADD COLUMN IF NOT EXISTS \"StackingGroup\" text NOT NULL DEFAULT 'VOUCHER'",
            "ALTER TABLE minipromo.\"Vouchers\" ADD COLUMN IF NOT EXISTS \"RedeemedOrderRef\" text NULL",
            "ALTER TABLE minipromo.\"Vouchers\" ADD COLUMN IF NOT EXISTS \"RedeemedOrderAmount\" numeric(18,2) NULL",
            "ALTER TABLE minipromo.\"Vouchers\" ADD COLUMN IF NOT EXISTS \"ActualDiscountApplied\" numeric(18,2) NULL",
            "ALTER TABLE minipromo.\"Vouchers\" ADD COLUMN IF NOT EXISTS \"VoidReason\" text NULL",

            $"CREATE TABLE IF NOT EXISTS minipromo.\"AntiFraudRules\" (\"Id\" serial PRIMARY KEY, \"OrgId\" uuid NOT NULL DEFAULT '{def}', \"RuleCode\" text NOT NULL DEFAULT '', \"RuleName\" text NOT NULL DEFAULT '', \"RuleType\" integer NOT NULL DEFAULT 0, \"MaxThreshold\" integer NOT NULL DEFAULT 5, \"WindowHours\" integer NOT NULL DEFAULT 24, \"Action\" integer NOT NULL DEFAULT 0, \"IsActive\" boolean NOT NULL DEFAULT true, \"Description\" text NULL, \"CreatedAt\" timestamp NOT NULL DEFAULT now(), \"UpdatedAt\" timestamp NOT NULL DEFAULT now())",
            "CREATE UNIQUE INDEX IF NOT EXISTS \"IX_AntiFraudRules_OrgId_RuleCode\" ON minipromo.\"AntiFraudRules\" (\"OrgId\", \"RuleCode\")",

            $"CREATE TABLE IF NOT EXISTS minipromo.\"BlockedEntries\" (\"Id\" serial PRIMARY KEY, \"OrgId\" uuid NOT NULL DEFAULT '{def}', \"CampaignId\" integer NULL, \"CampaignCode\" text NULL, \"EntryCode\" text NULL, \"Phone\" text NULL, \"DeviceFingerprint\" text NULL, \"IpAddress\" text NULL, \"RuleCode\" text NOT NULL DEFAULT '', \"RuleName\" text NOT NULL DEFAULT '', \"ActionTaken\" text NOT NULL DEFAULT 'Blocked', \"Reason\" text NOT NULL DEFAULT '', \"EstimatedSavedValue\" numeric(18,2) NOT NULL DEFAULT 0, \"CreatedAt\" timestamp NOT NULL DEFAULT now())",

            $"CREATE TABLE IF NOT EXISTS minipromo.\"PromotionRules\" (\"Id\" serial PRIMARY KEY, \"OrgId\" uuid NOT NULL DEFAULT '{def}', \"CampaignId\" integer NOT NULL DEFAULT 0, \"RuleCode\" text NOT NULL DEFAULT '', \"RuleName\" text NOT NULL DEFAULT '', \"TriggerType\" text NOT NULL DEFAULT 'CartTotal', \"MinOrderAmount\" numeric(18,2) NOT NULL DEFAULT 0, \"MinQty\" integer NOT NULL DEFAULT 1, \"TargetTier\" text NULL, \"DiscountType\" integer NOT NULL DEFAULT 1, \"DiscountValue\" numeric(18,2) NOT NULL DEFAULT 0, \"DiscountPercent\" numeric(5,2) NOT NULL DEFAULT 0, \"MaxDiscountAmount\" numeric(18,2) NOT NULL DEFAULT 0, \"StackingGroup\" text NOT NULL DEFAULT 'CART_RULE', \"StackingPolicy\" text NOT NULL DEFAULT 'Stackable', \"Priority\" integer NOT NULL DEFAULT 100, \"IsConcentratedPromo\" boolean NOT NULL DEFAULT false, \"IsActive\" boolean NOT NULL DEFAULT true, \"CreatedAt\" timestamp NOT NULL DEFAULT now())",
            $"CREATE TABLE IF NOT EXISTS minipromo.\"StackingMatrices\" (\"Id\" serial PRIMARY KEY, \"OrgId\" uuid NOT NULL DEFAULT '{def}', \"MatrixCode\" text NOT NULL DEFAULT '', \"PrimaryGroup\" text NOT NULL DEFAULT '', \"SecondaryGroup\" text NOT NULL DEFAULT '', \"Compatibility\" text NOT NULL DEFAULT 'Blocked', \"Reason\" text NOT NULL DEFAULT '', \"IsActive\" boolean NOT NULL DEFAULT true)",
            $"CREATE TABLE IF NOT EXISTS minipromo.\"FlashSaleSlots\" (\"Id\" serial PRIMARY KEY, \"OrgId\" uuid NOT NULL DEFAULT '{def}', \"CampaignId\" integer NOT NULL DEFAULT 0, \"SlotCode\" text NOT NULL DEFAULT '', \"SlotName\" text NOT NULL DEFAULT '', \"StartAt\" timestamp NOT NULL DEFAULT now(), \"EndAt\" timestamp NOT NULL DEFAULT now(), \"MaxOrderQtyPerUser\" integer NOT NULL DEFAULT 2, \"Status\" text NOT NULL DEFAULT 'Active')",
            $"CREATE TABLE IF NOT EXISTS minipromo.\"FlashSaleItems\" (\"Id\" serial PRIMARY KEY, \"OrgId\" uuid NOT NULL DEFAULT '{def}', \"SlotId\" integer NOT NULL DEFAULT 0, \"SkuCode\" text NOT NULL DEFAULT '', \"SkuName\" text NOT NULL DEFAULT '', \"OriginalPrice\" numeric(18,2) NOT NULL DEFAULT 0, \"FlashPrice\" numeric(18,2) NOT NULL DEFAULT 0, \"AllocatedQuota\" integer NOT NULL DEFAULT 0, \"SoldQty\" integer NOT NULL DEFAULT 0, \"ReservedQty\" integer NOT NULL DEFAULT 0)",
            $"CREATE TABLE IF NOT EXISTS minipromo.\"StockReservations\" (\"Id\" serial PRIMARY KEY, \"OrgId\" uuid NOT NULL DEFAULT '{def}', \"ReservationId\" text NOT NULL DEFAULT '', \"SlotId\" integer NOT NULL DEFAULT 0, \"ItemId\" integer NOT NULL DEFAULT 0, \"SkuCode\" text NOT NULL DEFAULT '', \"CustomerPhone\" text NOT NULL DEFAULT '', \"Qty\" integer NOT NULL DEFAULT 1, \"VoucherCode\" text NULL, \"DiscountApplied\" numeric(18,2) NOT NULL DEFAULT 0, \"Status\" text NOT NULL DEFAULT 'Locked', \"OrderRef\" text NULL, \"ExpiresAt\" timestamp NOT NULL DEFAULT now(), \"CreatedAt\" timestamp NOT NULL DEFAULT now())",
            $"CREATE TABLE IF NOT EXISTS minipromo.\"Bundles\" (\"Id\" serial PRIMARY KEY, \"OrgId\" uuid NOT NULL DEFAULT '{def}', \"CampaignId\" integer NOT NULL DEFAULT 0, \"BundleCode\" text NOT NULL DEFAULT '', \"BundleName\" text NOT NULL DEFAULT '', \"RegularPriceTotal\" numeric(18,2) NOT NULL DEFAULT 0, \"BundlePrice\" numeric(18,2) NOT NULL DEFAULT 0, \"SkuSummary\" text NOT NULL DEFAULT '', \"StockQty\" integer NOT NULL DEFAULT 50, \"SoldQty\" integer NOT NULL DEFAULT 0, \"IsActive\" boolean NOT NULL DEFAULT true)",
            $"CREATE TABLE IF NOT EXISTS minipromo.\"SerialBatches\" (\"Id\" serial PRIMARY KEY, \"OrgId\" uuid NOT NULL DEFAULT '{def}', \"CampaignId\" integer NOT NULL DEFAULT 0, \"BatchCode\" text NOT NULL DEFAULT '', \"BatchName\" text NOT NULL DEFAULT '', \"Prefix\" text NOT NULL DEFAULT 'SER', \"Channel\" text NOT NULL DEFAULT 'Tem cào QR', \"TotalCount\" integer NOT NULL DEFAULT 0, \"IssuedCount\" integer NOT NULL DEFAULT 0, \"ScannedCount\" integer NOT NULL DEFAULT 0, \"Status\" text NOT NULL DEFAULT 'Active', \"CreatedAt\" timestamp NOT NULL DEFAULT now())",
            $"CREATE TABLE IF NOT EXISTS minipromo.\"SerialCodes\" (\"Id\" serial PRIMARY KEY, \"OrgId\" uuid NOT NULL DEFAULT '{def}', \"BatchId\" integer NOT NULL DEFAULT 0, \"CampaignId\" integer NOT NULL DEFAULT 0, \"SerialNumber\" text NOT NULL DEFAULT '', \"Status\" text NOT NULL DEFAULT 'Generated', \"IssuedToPhone\" text NULL, \"IssuedAt\" timestamp NULL, \"ScannedAt\" timestamp NULL)",
            $"CREATE TABLE IF NOT EXISTS minipromo.\"BudgetLedgers\" (\"Id\" serial PRIMARY KEY, \"OrgId\" uuid NOT NULL DEFAULT '{def}', \"CampaignId\" integer NOT NULL DEFAULT 0, \"CampaignCode\" text NOT NULL DEFAULT '', \"EntryType\" text NOT NULL DEFAULT 'Commit', \"RefCode\" text NOT NULL DEFAULT '', \"Amount\" numeric(18,2) NOT NULL DEFAULT 0, \"BalanceAfter\" numeric(18,2) NOT NULL DEFAULT 0, \"Note\" text NOT NULL DEFAULT '', \"CreatedBy\" text NOT NULL DEFAULT 'system', \"CreatedAt\" timestamp NOT NULL DEFAULT now())",
            $"CREATE TABLE IF NOT EXISTS minipromo.\"TradeDeptFilings\" (\"Id\" serial PRIMARY KEY, \"OrgId\" uuid NOT NULL DEFAULT '{def}', \"CampaignId\" integer NOT NULL DEFAULT 0, \"CampaignCode\" text NOT NULL DEFAULT '', \"FilingNo\" text NOT NULL DEFAULT '', \"AuthorityName\" text NOT NULL DEFAULT '', \"PromoForm\" text NOT NULL DEFAULT '', \"RegisteredAt\" timestamp NOT NULL DEFAULT now(), \"TotalPrizeValue\" numeric(18,2) NOT NULL DEFAULT 0, \"MaxDiscountPctApplied\" numeric(5,2) NOT NULL DEFAULT 30, \"IsConcentratedProgram\" boolean NOT NULL DEFAULT false, \"UnclaimedPrizeValue\" numeric(18,2) NOT NULL DEFAULT 0, \"StateDutyPayable50Pct\" numeric(18,2) NOT NULL DEFAULT 0, \"FilingStatus\" text NOT NULL DEFAULT 'ApprovedGov', \"ResultReportDueAt\" timestamp NOT NULL DEFAULT now(), \"Notes\" text NULL)",
            $"CREATE TABLE IF NOT EXISTS minipromo.\"ClaimFulfillments\" (\"Id\" serial PRIMARY KEY, \"OrgId\" uuid NOT NULL DEFAULT '{def}', \"EntryId\" integer NOT NULL DEFAULT 0, \"CampaignId\" integer NOT NULL DEFAULT 0, \"CampaignCode\" text NOT NULL DEFAULT '', \"CustomerName\" text NOT NULL DEFAULT '', \"Phone\" text NOT NULL DEFAULT '', \"IdCardNo\" text NOT NULL DEFAULT '', \"TaxCode\" text NOT NULL DEFAULT '', \"PrizeName\" text NOT NULL DEFAULT '', \"PrizeValue\" numeric(18,2) NOT NULL DEFAULT 0, \"PitTaxAmount\" numeric(18,2) NOT NULL DEFAULT 0, \"NetPrizeValue\" numeric(18,2) NOT NULL DEFAULT 0, \"DeliveryStatus\" text NOT NULL DEFAULT 'PendingDocs', \"TrackingCode\" text NULL, \"DeliveredAt\" timestamp NULL, \"CreatedAt\" timestamp NOT NULL DEFAULT now())",
            $"CREATE TABLE IF NOT EXISTS minipromo.\"RoutingForms\" (\"Id\" serial PRIMARY KEY, \"OrgId\" uuid NOT NULL DEFAULT '{def}', \"FormCode\" text NOT NULL DEFAULT '', \"FormName\" text NOT NULL DEFAULT '', \"CampaignId\" integer NOT NULL DEFAULT 0, \"CampaignCode\" text NOT NULL DEFAULT '', \"Description\" text NULL, \"Channel\" text NOT NULL DEFAULT 'Omnichannel', \"FieldsJson\" text NOT NULL DEFAULT '[]', \"RulesJson\" text NOT NULL DEFAULT '[]', \"DefaultPolicyId\" integer NULL, \"SubmissionCount\" integer NOT NULL DEFAULT 0, \"QualifiedCount\" integer NOT NULL DEFAULT 0, \"IsActive\" boolean NOT NULL DEFAULT true, \"CreatedAt\" timestamp NOT NULL DEFAULT now(), \"UpdatedAt\" timestamp NOT NULL DEFAULT now())",
            "CREATE UNIQUE INDEX IF NOT EXISTS \"IX_RoutingForms_OrgId_FormCode\" ON minipromo.\"RoutingForms\" (\"OrgId\", \"FormCode\")",
            $"CREATE TABLE IF NOT EXISTS minipromo.\"AssignmentPolicies\" (\"Id\" serial PRIMARY KEY, \"OrgId\" uuid NOT NULL DEFAULT '{def}', \"PolicyCode\" text NOT NULL DEFAULT '', \"PolicyName\" text NOT NULL DEFAULT '', \"CampaignId\" integer NULL, \"Channel\" text NOT NULL DEFAULT 'Omnichannel', \"Strategy\" text NOT NULL DEFAULT 'WeightedRoundRobin', \"RoundRobinCursor\" integer NOT NULL DEFAULT 0, \"IsActive\" boolean NOT NULL DEFAULT true, \"CreatedAt\" timestamp NOT NULL DEFAULT now(), \"UpdatedAt\" timestamp NOT NULL DEFAULT now())",
            "CREATE UNIQUE INDEX IF NOT EXISTS \"IX_AssignmentPolicies_OrgId_PolicyCode\" ON minipromo.\"AssignmentPolicies\" (\"OrgId\", \"PolicyCode\")",
            $"CREATE TABLE IF NOT EXISTS minipromo.\"AgentAssignmentPoolMembers\" (\"Id\" serial PRIMARY KEY, \"OrgId\" uuid NOT NULL DEFAULT '{def}', \"PolicyId\" integer NOT NULL DEFAULT 0, \"AgentCode\" text NOT NULL DEFAULT '', \"AgentName\" text NOT NULL DEFAULT '', \"AgentEmail\" text NULL, \"TeamName\" text NOT NULL DEFAULT 'Sales Promo', \"Weight\" integer NOT NULL DEFAULT 1, \"CurrentWeight\" integer NOT NULL DEFAULT 0, \"MaxDailyCapacity\" integer NOT NULL DEFAULT 50, \"AssignedToday\" integer NOT NULL DEFAULT 0, \"TotalAssigned\" integer NOT NULL DEFAULT 0, \"IsAvailable\" boolean NOT NULL DEFAULT true, \"LastAssignedAt\" timestamp NULL)",
            "CREATE UNIQUE INDEX IF NOT EXISTS \"IX_AgentAssignmentPoolMembers_PolicyId_AgentCode\" ON minipromo.\"AgentAssignmentPoolMembers\" (\"PolicyId\", \"AgentCode\")",
            $"CREATE TABLE IF NOT EXISTS minipromo.\"PromoBookingAssignments\" (\"Id\" serial PRIMARY KEY, \"OrgId\" uuid NOT NULL DEFAULT '{def}', \"BookingCode\" text NOT NULL DEFAULT '', \"CampaignId\" integer NOT NULL DEFAULT 0, \"CampaignCode\" text NOT NULL DEFAULT '', \"RoutingFormId\" integer NULL, \"PolicyId\" integer NULL, \"AssignedMemberId\" integer NULL, \"AssignedAgentCode\" text NULL, \"AssignedAgentName\" text NULL, \"CustomerName\" text NOT NULL DEFAULT '', \"CustomerPhone\" text NOT NULL DEFAULT '', \"CustomerTier\" text NOT NULL DEFAULT 'Standard', \"EstimatedOrderValue\" numeric(18,2) NOT NULL DEFAULT 0, \"VoucherCode\" text NULL, \"ScheduledAt\" timestamp NOT NULL DEFAULT now(), \"Status\" text NOT NULL DEFAULT 'Assigned', \"QualificationScore\" integer NOT NULL DEFAULT 0, \"AnswersJson\" text NOT NULL DEFAULT '{{}}', \"NoShowReason\" text NULL, \"NoShowMarkedAt\" timestamp NULL, \"CreatedAt\" timestamp NOT NULL DEFAULT now(), \"UpdatedAt\" timestamp NOT NULL DEFAULT now())",
            "CREATE UNIQUE INDEX IF NOT EXISTS \"IX_PromoBookingAssignments_OrgId_BookingCode\" ON minipromo.\"PromoBookingAssignments\" (\"OrgId\", \"BookingCode\")",
            $"CREATE TABLE IF NOT EXISTS minipromo.\"NoShowRecoveryLogs\" (\"Id\" serial PRIMARY KEY, \"OrgId\" uuid NOT NULL DEFAULT '{def}', \"CampaignId\" integer NOT NULL DEFAULT 0, \"CampaignCode\" text NOT NULL DEFAULT '', \"BookingId\" integer NULL, \"VoucherId\" integer NULL, \"VoucherCode\" text NULL, \"CustomerName\" text NOT NULL DEFAULT '', \"CustomerPhone\" text NOT NULL DEFAULT '', \"AssignedAgentCode\" text NULL, \"TriggerReason\" text NOT NULL DEFAULT 'UnredeemedNoShow', \"SequenceStep\" integer NOT NULL DEFAULT 1, \"Channel\" text NOT NULL DEFAULT 'Zalo OA', \"RecoveryVoucherCode\" text NULL, \"Status\" text NOT NULL DEFAULT 'Queued', \"MessagePreview\" text NOT NULL DEFAULT '', \"ScheduledSendAt\" timestamp NOT NULL DEFAULT now(), \"SentAt\" timestamp NULL, \"CreatedAt\" timestamp NOT NULL DEFAULT now())"
        };
        foreach (var t in tables) sql.Add($"ALTER TABLE minipromo.\"{t}\" ADD COLUMN IF NOT EXISTS \"OrgId\" uuid NOT NULL DEFAULT '{def}'");
        await ExecuteDdlListIgnoreErrorsAsync(db, sql, "MigratePostgresAsync");
    }

    private static async Task ExecuteDdlListIgnoreErrorsAsync(AppDbContext db, IEnumerable<string> statements, string label)
    {
        var conn = db.Database.GetDbConnection();
        var weOpened = conn.State != System.Data.ConnectionState.Open;
        if (weOpened) await conn.OpenAsync();
        try
        {
            foreach (var s in statements)
            {
                try
                {
                    await using var cmd = conn.CreateCommand();
                    cmd.CommandText = s;
                    await cmd.ExecuteNonQueryAsync();
                }
                catch (Exception ex)
                {
                    Serilog.Log.Debug("{Label} skipped statement: {Msg}", label, ex.Message);
                }
            }
        }
        finally
        {
            if (weOpened) await conn.CloseAsync();
        }
    }

    public static async Task SeedWave23Async(AppDbContext db)
    {
        var orgId = TenantContext.DefaultOrgId;
        var now = DateTime.UtcNow;
        var camps = await db.Campaigns.IgnoreQueryFilters().ToDictionaryAsync(c => c.Code, StringComparer.OrdinalIgnoreCase);

        if (!await db.PromotionRules.IgnoreQueryFilters().AnyAsync(x => x.OrgId == orgId))
        {
            var tetId = camps.GetValueOrDefault("TET2026")?.Id ?? 1;
            var ttId = camps.GetValueOrDefault("TIKTOK-1212")?.Id ?? tetId;
            var b2bId = camps.GetValueOrDefault("B2B-CUOINAM")?.Id ?? tetId;
            db.PromotionRules.AddRange(
                new PromotionRule { OrgId = orgId, CampaignId = tetId, RuleCode = "PR-VIP-10", RuleName = "Giảm thêm 10% đơn >= 1.5Tr (Stackable)", TriggerType = "CartTotal", MinOrderAmount = 1_500_000m, MinQty = 1, TargetTier = "VIP", DiscountType = VoucherDiscountType.Percent, DiscountPercent = 10m, MaxDiscountAmount = 300_000m, StackingGroup = "CART_RULE", StackingPolicy = "Stackable", Priority = 90, IsConcentratedPromo = false, IsActive = true },
                new PromotionRule { OrgId = orgId, CampaignId = ttId, RuleCode = "PR-LIVE-80K", RuleName = "Trợ giá Livestream Flash Sale 80K (Exclusive)", TriggerType = "Channel", MinOrderAmount = 500_000m, MinQty = 1, DiscountType = VoucherDiscountType.FixedAmount, DiscountValue = 80_000m, StackingGroup = "FLASH_SALE", StackingPolicy = "Exclusive", Priority = 110, IsConcentratedPromo = false, IsActive = true },
                new PromotionRule { OrgId = orgId, CampaignId = b2bId, RuleCode = "PR-B2B-MOQ20", RuleName = "Chiết khấu B2B mua lô >= 20 SP (Giảm 15%)", TriggerType = "ProductQty", MinOrderAmount = 5_000_000m, MinQty = 20, TargetTier = "B2B", DiscountType = VoucherDiscountType.Percent, DiscountPercent = 15m, MaxDiscountAmount = 5_000_000m, StackingGroup = "B2B_TIER", StackingPolicy = "Stackable", Priority = 95, IsConcentratedPromo = false, IsActive = true }
            );
            await db.SaveChangesAsync();
        }

        if (!await db.StackingMatrices.IgnoreQueryFilters().AnyAsync(x => x.OrgId == orgId))
        {
            db.StackingMatrices.AddRange(
                new StackingMatrix { OrgId = orgId, MatrixCode = "STK-VCH-CART", PrimaryGroup = "VOUCHER", SecondaryGroup = "CART_RULE", Compatibility = "Allowed", Reason = "Cho phép cộng dồn Voucher với Quy tắc Giỏ hàng (tối đa 50% NĐ 81)", IsActive = true },
                new StackingMatrix { OrgId = orgId, MatrixCode = "STK-FLASH-VCH", PrimaryGroup = "FLASH_SALE", SecondaryGroup = "VOUCHER", Compatibility = "Blocked", Reason = "Giá Flash Sale đã trợ giá sâu — không cho chồng thêm Voucher sàn", IsActive = true },
                new StackingMatrix { OrgId = orgId, MatrixCode = "STK-BUNDLE-CART", PrimaryGroup = "BUNDLE", SecondaryGroup = "CART_RULE", Compatibility = "ExclusiveBestWins", Reason = "Combo Bundle và Giảm giỏ hàng chọn phương án lợi nhất cho khách", IsActive = true }
            );
            await db.SaveChangesAsync();
        }

        if (!await db.FlashSaleSlots.IgnoreQueryFilters().AnyAsync(x => x.OrgId == orgId))
        {
            var ttId = camps.GetValueOrDefault("TIKTOK-1212")?.Id ?? 1;
            var slot1 = new FlashSaleSlot { OrgId = orgId, CampaignId = ttId, SlotCode = "FS-1212-12H", SlotName = "Khung giờ vàng 12:00 Livestream TikTok", StartAt = now.AddHours(-2), EndAt = now.AddHours(10), MaxOrderQtyPerUser = 2, Status = "Active" };
            var slot2 = new FlashSaleSlot { OrgId = orgId, CampaignId = ttId, SlotCode = "FS-1212-20H", SlotName = "Khung giờ vàng 20:00 Siêu Sale Tối", StartAt = now.AddHours(4), EndAt = now.AddHours(18), MaxOrderQtyPerUser = 3, Status = "Scheduled" };
            db.FlashSaleSlots.AddRange(slot1, slot2);
            await db.SaveChangesAsync();

            var item1 = new FlashSaleItem { OrgId = orgId, SlotId = slot1.Id, SkuCode = "DEN-MAN-HINH-PRO", SkuName = "Đèn Treo Màn Hình LED Chống Chói Pro", OriginalPrice = 790_000m, FlashPrice = 599_000m, AllocatedQuota = 50, SoldQty = 32, ReservedQty = 3 };
            var item2 = new FlashSaleItem { OrgId = orgId, SlotId = slot1.Id, SkuCode = "HUB-USBC-8IN1", SkuName = "Hub Chuyển Đổi USB-C 8-in-1 4K", OriginalPrice = 569_000m, FlashPrice = 449_000m, AllocatedQuota = 80, SoldQty = 61, ReservedQty = 2 };
            var item3 = new FlashSaleItem { OrgId = orgId, SlotId = slot2.Id, SkuCode = "GIA-DO-DUAL-ARM", SkuName = "Giá Đỡ Màn Hình Khí Nén Dual Arm", OriginalPrice = 1_240_000m, FlashPrice = 949_000m, AllocatedQuota = 30, SoldQty = 0, ReservedQty = 0 };
            db.FlashSaleItems.AddRange(item1, item2, item3);
            await db.SaveChangesAsync();

            db.StockReservations.AddRange(
                new StockReservation { OrgId = orgId, ReservationId = "RSV-2026-001", SlotId = slot1.Id, ItemId = item1.Id, SkuCode = "DEN-MAN-HINH-PRO", CustomerPhone = "0901234567", Qty = 2, VoucherCode = "TT12-VCH-002", DiscountApplied = 50_000m, Status = "Committed", OrderRef = "ORD-TT-9901", ExpiresAt = now.AddMinutes(15), CreatedAt = now.AddHours(-1) },
                new StockReservation { OrgId = orgId, ReservationId = "RSV-2026-002", SlotId = slot1.Id, ItemId = item2.Id, SkuCode = "HUB-USBC-8IN1", CustomerPhone = "0912888999", Qty = 2, DiscountApplied = 0m, Status = "Locked", OrderRef = "ORD-TT-9942", ExpiresAt = now.AddMinutes(12), CreatedAt = now.AddMinutes(-3) }
            );
            await db.SaveChangesAsync();
        }

        if (!await db.Bundles.IgnoreQueryFilters().AnyAsync(x => x.OrgId == orgId))
        {
            var tetId = camps.GetValueOrDefault("TET2026")?.Id ?? 1;
            db.Bundles.AddRange(
                new Bundle { OrgId = orgId, CampaignId = tetId, BundleCode = "BND-WORKDESK-PRO", BundleName = "Combo Góc Làm Việc Pro (Đèn LED + Hub 8in1)", RegularPriceTotal = 1_359_000m, BundlePrice = 1_090_000m, SkuSummary = "1x DEN-MAN-HINH-PRO + 1x HUB-USBC-8IN1", StockQty = 100, SoldQty = 38, IsActive = true },
                new Bundle { OrgId = orgId, CampaignId = tetId, BundleCode = "BND-AUTO-CARE", BundleName = "Combo Chăm Sóc Xe Toàn Diện", RegularPriceTotal = 2_890_000m, BundlePrice = 2_290_000m, SkuSummary = "1x Camera 4K + 1x Bộ bơm lốp mini", StockQty = 60, SoldQty = 19, IsActive = true }
            );
            await db.SaveChangesAsync();
        }

        if (!await db.SerialBatches.IgnoreQueryFilters().AnyAsync(x => x.OrgId == orgId))
        {
            var tetId = camps.GetValueOrDefault("TET2026")?.Id ?? 1;
            var sb = new SerialBatch { OrgId = orgId, CampaignId = tetId, BatchCode = "SER-TET-2026", BatchName = "Lô Tem Cào Chống Giả Tết 2026 (Lô #1)", Prefix = "TET26", Channel = "Tem cào QR bao bì", TotalCount = 10, IssuedCount = 6, ScannedCount = 3, Status = "Active" };
            db.SerialBatches.Add(sb);
            await db.SaveChangesAsync();

            for (var i = 1; i <= 5; i++)
            {
                db.SerialCodes.Add(new SerialCode
                {
                    OrgId = orgId,
                    BatchId = sb.Id,
                    CampaignId = tetId,
                    SerialNumber = $"TET26-SN-{i:0000}",
                    Status = i <= 2 ? "Scanned" : i <= 4 ? "Issued" : "Generated",
                    IssuedToPhone = i <= 4 ? $"090800010{i}" : null,
                    IssuedAt = i <= 4 ? now.AddDays(-2) : null,
                    ScannedAt = i <= 2 ? now.AddDays(-1) : null
                });
            }
            await db.SaveChangesAsync();
        }

        if (!await db.BudgetLedgers.IgnoreQueryFilters().AnyAsync(x => x.OrgId == orgId))
        {
            var tetId = camps.GetValueOrDefault("TET2026")?.Id ?? 1;
            var ttId = camps.GetValueOrDefault("TIKTOK-1212")?.Id ?? tetId;
            var flashId = camps.GetValueOrDefault("FLASH-ZERO-CAP")?.Id ?? tetId;
            db.BudgetLedgers.AddRange(
                new BudgetLedger { OrgId = orgId, CampaignId = tetId, CampaignCode = "TET2026", EntryType = "Commit", RefCode = "PRZ-PHONE-01", Amount = 8_000_000m, BalanceAfter = 91_800_000m, Note = "Trao Giải Nhì Điện thoại cho khách Nguyễn Minh Quân", CreatedBy = "promo-worker", CreatedAt = now.AddDays(-2) },
                new BudgetLedger { OrgId = orgId, CampaignId = ttId, CampaignCode = "TIKTOK-1212", EntryType = "Reserve", RefCode = "RSV-2026-002", Amount = 240_000m, BalanceAfter = 54_760_000m, Note = "Tạm giữ ngân sách trợ giá đơn Flash Sale ORD-TT-9942 (TTL 15m)", CreatedBy = "checkout-lock", CreatedAt = now.AddMinutes(-3) },
                new BudgetLedger { OrgId = orgId, CampaignId = flashId, CampaignCode = "FLASH-ZERO-CAP", EntryType = "FreezeAlert", RefCode = "AUTO-PAUSE", Amount = 5_000_000m, BalanceAfter = 0m, Note = "Chạm 100% BudgetCap 5,000,000đ -> tự động Paused bảo vệ ngân sách", CreatedBy = "budget-guard", CreatedAt = now.AddDays(-1) }
            );
            await db.SaveChangesAsync();
        }

        if (!await db.TradeDeptFilings.IgnoreQueryFilters().AnyAsync(x => x.OrgId == orgId))
        {
            var tetId = camps.GetValueOrDefault("TET2026")?.Id ?? 1;
            var b2bId = camps.GetValueOrDefault("B2B-CUOINAM")?.Id ?? tetId;
            var srId = camps.GetValueOrDefault("SHOWROOM-VIP")?.Id ?? tetId;
            db.TradeDeptFilings.AddRange(
                new TradeDeptFiling { OrgId = orgId, CampaignId = tetId, CampaignCode = "TET2026", FilingNo = "81/SCT-QLTM-2026-0192", AuthorityName = "Sở Công Thương TP.HCM", PromoForm = "Chương trình mang tính may rủi (Quay số QR >= 100Tr)", RegisteredAt = now.AddDays(-14), TotalPrizeValue = 90_000_000m, MaxDiscountPctApplied = 35m, IsConcentratedProgram = false, UnclaimedPrizeValue = 0m, StateDutyPayable50Pct = 0m, FilingStatus = "ApprovedGov", ResultReportDueAt = now.AddDays(30), Notes = "Đã xác nhận văn bản chấp thuận trước khi kích hoạt chiến dịch" },
                new TradeDeptFiling { OrgId = orgId, CampaignId = b2bId, CampaignCode = "B2B-CUOINAM", FilingNo = "128/BCT-XTTM-2026-0881", AuthorityName = "Cục Xúc tiến Thương mại (Bộ Công Thương)", PromoForm = "Khuyến mãi Tập trung Quốc gia (Mức giảm tối đa > 50%)", RegisteredAt = now.AddDays(-25), TotalPrizeValue = 280_000_000m, MaxDiscountPctApplied = 65m, IsConcentratedProgram = true, UnclaimedPrizeValue = 18_000_000m, StateDutyPayable50Pct = 9_000_000m, FilingStatus = "Submitted", ResultReportDueAt = now.AddDays(20), Notes = "Dự phòng nộp 50% NSNN đối với phần giải thưởng không có người trúng" },
                new TradeDeptFiling { OrgId = orgId, CampaignId = srId, CampaignCode = "SHOWROOM-VIP", FilingNo = "81/SCT-HN-2026-0445", AuthorityName = "Sở Công Thương TP. Hà Nội", PromoForm = "Vòng quay may mắn tại Showroom", RegisteredAt = now.AddDays(-12), TotalPrizeValue = 135_000_000m, MaxDiscountPctApplied = 25m, IsConcentratedProgram = false, UnclaimedPrizeValue = 0m, StateDutyPayable50Pct = 0m, FilingStatus = "ApprovedGov", ResultReportDueAt = now.AddDays(38), Notes = "Tuân thủ NĐ 81/2018 và NĐ 128/2024" }
            );
            await db.SaveChangesAsync();
        }

        if (!await db.ClaimFulfillments.IgnoreQueryFilters().AnyAsync(x => x.OrgId == orgId))
        {
            var tetId = camps.GetValueOrDefault("TET2026")?.Id ?? 1;
            var b2bId = camps.GetValueOrDefault("B2B-CUOINAM")?.Id ?? tetId;
            db.ClaimFulfillments.AddRange(
                new ClaimFulfillment { OrgId = orgId, EntryId = 1, CampaignId = b2bId, CampaignCode = "B2B-CUOINAM", CustomerName = "Công ty TNHH Gia Dụng Hoàng Long", Phone = "0903555888", IdCardNo = "079088001234", TaxCode = "0312998877", PrizeName = "Tủ mát trưng bày điểm bán", PrizeValue = 18_000_000m, PitTaxAmount = 800_000m, NetPrizeValue = 17_200_000m, DeliveryStatus = "TaxWithheld", TrackingCode = "GHTK-882910" },
                new ClaimFulfillment { OrgId = orgId, EntryId = 2, CampaignId = tetId, CampaignCode = "TET2026", CustomerName = "Nguyễn Minh Quân", Phone = "0909111222", IdCardNo = "001092005566", TaxCode = "8001122334", PrizeName = "Điện thoại", PrizeValue = 8_000_000m, PitTaxAmount = 0m, NetPrizeValue = 8_000_000m, DeliveryStatus = "Delivered", TrackingCode = "VTP-2026-119", DeliveredAt = now.AddDays(-1) }
            );
            await db.SaveChangesAsync();
        }

        await SeedRoutingAndRecoveryAsync(db, camps);
    }

    private static async Task SeedRoutingAndRecoveryAsync(AppDbContext db, Dictionary<string, Campaign> camps)
    {
        var orgId = TenantContext.DefaultOrgId;
        var now = DateTime.UtcNow;
        var tetCamp = camps.GetValueOrDefault("TET2026");
        var b2bCamp = camps.GetValueOrDefault("B2B-CUOINAM") ?? tetCamp;
        var tetId = tetCamp?.Id ?? 1;
        var b2bId = b2bCamp?.Id ?? tetId;

        AssignmentPolicy? vipPolicy = await db.AssignmentPolicies.IgnoreQueryFilters()
            .Include(p => p.Members)
            .FirstOrDefaultAsync(p => p.OrgId == orgId && p.PolicyCode == "RR-VIP-SALES");
        AssignmentPolicy? b2bPolicy = await db.AssignmentPolicies.IgnoreQueryFilters()
            .Include(p => p.Members)
            .FirstOrDefaultAsync(p => p.OrgId == orgId && p.PolicyCode == "RR-B2B-DEALERS");

        if (vipPolicy == null)
        {
            vipPolicy = new AssignmentPolicy
            {
                OrgId = orgId,
                PolicyCode = "RR-VIP-SALES",
                PolicyName = "Phân bổ Sales VIP & Showroom (Weighted Round-Robin)",
                CampaignId = tetId,
                Channel = "Omnichannel",
                Strategy = "WeightedRoundRobin",
                RoundRobinCursor = 0,
                IsActive = true,
                Members = new List<AgentAssignmentPoolMember>
                {
                    new() { OrgId = orgId, AgentCode = "SALE-AN", AgentName = "Nguyễn Hoài An", AgentEmail = "an.nh@vinapromo.vn", TeamName = "VIP Omnichannel", Weight = 3, MaxDailyCapacity = 40, AssignedToday = 4, TotalAssigned = 28, IsAvailable = true, LastAssignedAt = now.AddMinutes(-25) },
                    new() { OrgId = orgId, AgentCode = "SALE-BINH", AgentName = "Trần Thanh Bình", AgentEmail = "binh.tt@vinapromo.vn", TeamName = "VIP Omnichannel", Weight = 2, MaxDailyCapacity = 35, AssignedToday = 3, TotalAssigned = 19, IsAvailable = true, LastAssignedAt = now.AddMinutes(-40) },
                    new() { OrgId = orgId, AgentCode = "SALE-CHI", AgentName = "Lê Minh Chi", AgentEmail = "chi.lm@vinapromo.vn", TeamName = "Showroom Desk", Weight = 1, MaxDailyCapacity = 30, AssignedToday = 1, TotalAssigned = 11, IsAvailable = true, LastAssignedAt = now.AddHours(-2) }
                }
            };
            db.AssignmentPolicies.Add(vipPolicy);
            await db.SaveChangesAsync();
        }

        if (b2bPolicy == null)
        {
            b2bPolicy = new AssignmentPolicy
            {
                OrgId = orgId,
                PolicyCode = "RR-B2B-DEALERS",
                PolicyName = "Phân bổ Đại lý & Đơn lô B2B",
                CampaignId = b2bId,
                Channel = "B2B",
                Strategy = "WeightedRoundRobin",
                RoundRobinCursor = 0,
                IsActive = true,
                Members = new List<AgentAssignmentPoolMember>
                {
                    new() { OrgId = orgId, AgentCode = "B2B-MINH", AgentName = "Phạm Đức Minh", AgentEmail = "minh.pd@vinapromo.vn", TeamName = "B2B Key Account", Weight = 2, MaxDailyCapacity = 25, AssignedToday = 2, TotalAssigned = 14, IsAvailable = true, LastAssignedAt = now.AddHours(-1) },
                    new() { OrgId = orgId, AgentCode = "B2B-LAN", AgentName = "Hoàng Thị Lan", AgentEmail = "lan.ht@vinapromo.vn", TeamName = "B2B Key Account", Weight = 2, MaxDailyCapacity = 25, AssignedToday = 2, TotalAssigned = 15, IsAvailable = true, LastAssignedAt = now.AddHours(-3) }
                }
            };
            db.AssignmentPolicies.Add(b2bPolicy);
            await db.SaveChangesAsync();
        }

        if (!await db.RoutingForms.IgnoreQueryFilters().AnyAsync(x => x.OrgId == orgId))
        {
            var vipFields = "[{\"key\":\"estimatedOrderValue\",\"label\":\"Giá trị đơn dự kiến (đ)\",\"type\":\"number\",\"required\":true},{\"key\":\"customerTier\",\"label\":\"Phân khúc khách hàng\",\"type\":\"select\",\"options\":[\"VIP\",\"Standard\",\"B2B\"]},{\"key\":\"channel\",\"label\":\"Kênh nhận tư vấn\",\"type\":\"select\",\"options\":[\"Omnichannel\",\"Showroom\",\"Zalo OA\",\"B2B\"]}]";
            var vipRules = $"[{{\"name\":\"Đơn VIP >= 2.000.000đ\",\"minOrderValue\":2000000,\"customerTier\":\"VIP\",\"policyId\":{vipPolicy.Id},\"qualifiedTier\":\"VIP\",\"autoIssueVoucherValue\":200000}},{{\"name\":\"Khách tiêu chuẩn >= 500.000đ\",\"minOrderValue\":500000,\"policyId\":{vipPolicy.Id},\"qualifiedTier\":\"Standard\",\"autoIssueVoucherValue\":100000}}]";

            var b2bFields = "[{\"key\":\"estimatedOrderValue\",\"label\":\"Giá trị lô hàng (đ)\",\"type\":\"number\",\"required\":true},{\"key\":\"quantity\",\"label\":\"Số lượng sản phẩm\",\"type\":\"number\",\"required\":true},{\"key\":\"customerTier\",\"label\":\"Loại đối tác\",\"type\":\"select\",\"options\":[\"B2B\",\"Dealer\",\"VIP\"]}]";
            var b2bRules = $"[{{\"name\":\"Đại lý B2B >= 10.000.000đ\",\"minOrderValue\":10000000,\"minQty\":10,\"policyId\":{b2bPolicy.Id},\"qualifiedTier\":\"B2B\",\"autoIssueVoucherValue\":500000}}]";

            db.RoutingForms.AddRange(
                new RoutingForm
                {
                    OrgId = orgId,
                    FormCode = "RF-VIP-OMNI",
                    FormName = "Form Sàng lọc Nhận Voucher & Tư vấn VIP Tết 2026",
                    CampaignId = tetId,
                    CampaignCode = tetCamp?.Code ?? "TET2026",
                    Description = "Chấm điểm điều kiện nhận Voucher 200K và phân bổ Round-Robin cho Sales VIP.",
                    Channel = "Omnichannel",
                    FieldsJson = vipFields,
                    RulesJson = vipRules,
                    DefaultPolicyId = vipPolicy.Id,
                    SubmissionCount = 14,
                    QualifiedCount = 12,
                    IsActive = true
                },
                new RoutingForm
                {
                    OrgId = orgId,
                    FormCode = "RF-B2B-QUAL",
                    FormName = "Form Sàng lọc Đại lý B2B Chiết khấu Cuối năm",
                    CampaignId = b2bId,
                    CampaignCode = b2bCamp?.Code ?? "B2B-CUOINAM",
                    Description = "Thẩm định MOQ và ngân sách B2B trước khi gán Key Account Manager.",
                    Channel = "B2B",
                    FieldsJson = b2bFields,
                    RulesJson = b2bRules,
                    DefaultPolicyId = b2bPolicy.Id,
                    SubmissionCount = 7,
                    QualifiedCount = 6,
                    IsActive = true
                }
            );
            await db.SaveChangesAsync();
        }

        // Seed expired / unredeemed vouchers for No-Show recovery on TET2026 (idempotent by code)
        if (!await db.Vouchers.IgnoreQueryFilters().AnyAsync(v => v.CampaignId == tetId && v.Code == "TET-EXP-8801"))
        {
            db.Vouchers.AddRange(
                new Voucher
                {
                    OrgId = orgId,
                    CampaignId = tetId,
                    Code = "TET-EXP-8801",
                    DiscountType = VoucherDiscountType.FixedAmount,
                    DiscountValue = 200_000m,
                    MinOrderAmount = 800_000m,
                    IsStackable = true,
                    Status = VoucherStatus.Expired,
                    RedeemedBy = "Võ Minh Tuấn",
                    RedeemedPhone = "0905112299",
                    ExpiresAt = now.AddDays(-3),
                    CreatedAt = now.AddDays(-20)
                },
                new Voucher
                {
                    OrgId = orgId,
                    CampaignId = tetId,
                    Code = "TET-EXP-8802",
                    DiscountType = VoucherDiscountType.FixedAmount,
                    DiscountValue = 150_000m,
                    MinOrderAmount = 500_000m,
                    IsStackable = false,
                    Status = VoucherStatus.Expired,
                    RedeemedBy = "Lê Thị Kim Anh",
                    RedeemedPhone = "0917334455",
                    ExpiresAt = now.AddDays(-2),
                    CreatedAt = now.AddDays(-18)
                }
            );
            await db.SaveChangesAsync();
        }

        if (!await db.PromoBookingAssignments.IgnoreQueryFilters().AnyAsync(x => x.OrgId == orgId))
        {
            var rf = await db.RoutingForms.IgnoreQueryFilters().FirstOrDefaultAsync(x => x.OrgId == orgId && x.FormCode == "RF-VIP-OMNI");
            var firstMember = vipPolicy.Members.FirstOrDefault();
            var secondMember = vipPolicy.Members.Skip(1).FirstOrDefault() ?? firstMember;

            var b1 = new PromoBookingAssignment
            {
                OrgId = orgId,
                BookingCode = "BK-2026-001",
                CampaignId = tetId,
                CampaignCode = tetCamp?.Code ?? "TET2026",
                RoutingFormId = rf?.Id,
                PolicyId = vipPolicy.Id,
                AssignedMemberId = firstMember?.Id,
                AssignedAgentCode = firstMember?.AgentCode,
                AssignedAgentName = firstMember?.AgentName,
                CustomerName = "Trần Quốc Bảo",
                CustomerPhone = "0908123456",
                CustomerTier = "VIP",
                EstimatedOrderValue = 4_500_000m,
                VoucherCode = "TET-VCH-0001",
                ScheduledAt = now.AddHours(6),
                Status = "Assigned",
                QualificationScore = 92,
                AnswersJson = "{\"estimatedOrderValue\":4500000,\"customerTier\":\"VIP\",\"channel\":\"Showroom\"}"
            };
            var b2 = new PromoBookingAssignment
            {
                OrgId = orgId,
                BookingCode = "BK-2026-002",
                CampaignId = tetId,
                CampaignCode = tetCamp?.Code ?? "TET2026",
                RoutingFormId = rf?.Id,
                PolicyId = vipPolicy.Id,
                AssignedMemberId = secondMember?.Id,
                AssignedAgentCode = secondMember?.AgentCode,
                AssignedAgentName = secondMember?.AgentName,
                CustomerName = "Nguyễn Ngọc Hân",
                CustomerPhone = "0938776655",
                CustomerTier = "VIP",
                EstimatedOrderValue = 2_800_000m,
                VoucherCode = "TET-EXP-8801",
                ScheduledAt = now.AddDays(-1),
                Status = "NoShow",
                QualificationScore = 85,
                NoShowReason = "Quá hẹn tư vấn Showroom quá 24h chưa đổi voucher",
                NoShowMarkedAt = now.AddHours(-8),
                AnswersJson = "{\"estimatedOrderValue\":2800000,\"customerTier\":\"VIP\",\"channel\":\"Omnichannel\"}"
            };
            db.PromoBookingAssignments.AddRange(b1, b2);
            await db.SaveChangesAsync();

            if (!await db.NoShowRecoveryLogs.IgnoreQueryFilters().AnyAsync(x => x.OrgId == orgId))
            {
                db.NoShowRecoveryLogs.Add(new NoShowRecoveryLog
                {
                    OrgId = orgId,
                    CampaignId = tetId,
                    CampaignCode = tetCamp?.Code ?? "TET2026",
                    BookingId = b2.Id,
                    VoucherCode = b2.VoucherCode,
                    CustomerName = b2.CustomerName,
                    CustomerPhone = b2.CustomerPhone,
                    AssignedAgentCode = b2.AssignedAgentCode,
                    TriggerReason = "BookingNoShow",
                    SequenceStep = 1,
                    Channel = "Zalo OA",
                    RecoveryVoucherCode = "REC-TET-8801",
                    Status = "Queued",
                    MessagePreview = "Chào Nguyễn Ngọc Hân, ưu đãi Voucher 200K chiến dịch TET2026 đang được gia hạn thêm 48h qua mã REC-TET-8801.",
                    ScheduledSendAt = now.AddMinutes(15)
                });
                await db.SaveChangesAsync();
            }
        }
    }
}
