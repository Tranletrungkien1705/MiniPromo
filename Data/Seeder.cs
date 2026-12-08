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
            "ALTER TABLE \"Campaigns\" ADD COLUMN \"BudgetUsed\" TEXT NOT NULL DEFAULT '0'",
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
            "CREATE TABLE IF NOT EXISTS \"BlockedEntries\" (\"Id\" INTEGER NOT NULL CONSTRAINT \"PK_BlockedEntries\" PRIMARY KEY AUTOINCREMENT, \"OrgId\" TEXT NOT NULL, \"CampaignId\" INTEGER NULL, \"CampaignCode\" TEXT NULL, \"EntryCode\" TEXT NULL, \"Phone\" TEXT NULL, \"DeviceFingerprint\" TEXT NULL, \"IpAddress\" TEXT NULL, \"RuleCode\" TEXT NOT NULL, \"RuleName\" TEXT NOT NULL, \"ActionTaken\" TEXT NOT NULL, \"Reason\" TEXT NOT NULL, \"EstimatedSavedValue\" TEXT NOT NULL DEFAULT '0', \"CreatedAt\" TEXT NOT NULL)"
        };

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
            "ALTER TABLE minipromo.\"Campaigns\" ADD COLUMN IF NOT EXISTS \"BudgetUsed\" numeric(18,2) NOT NULL DEFAULT 0",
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

            $"CREATE TABLE IF NOT EXISTS minipromo.\"BlockedEntries\" (\"Id\" serial PRIMARY KEY, \"OrgId\" uuid NOT NULL DEFAULT '{def}', \"CampaignId\" integer NULL, \"CampaignCode\" text NULL, \"EntryCode\" text NULL, \"Phone\" text NULL, \"DeviceFingerprint\" text NULL, \"IpAddress\" text NULL, \"RuleCode\" text NOT NULL DEFAULT '', \"RuleName\" text NOT NULL DEFAULT '', \"ActionTaken\" text NOT NULL DEFAULT 'Blocked', \"Reason\" text NOT NULL DEFAULT '', \"EstimatedSavedValue\" numeric(18,2) NOT NULL DEFAULT 0, \"CreatedAt\" timestamp NOT NULL DEFAULT now())"
        };
        foreach (var t in tables) sql.Add($"ALTER TABLE minipromo.\"{t}\" ADD COLUMN IF NOT EXISTS \"OrgId\" uuid NOT NULL DEFAULT '{def}'");
        foreach (var s in sql)
        {
            try { await db.Database.ExecuteSqlRawAsync(s); }
            catch (Exception ex) { Serilog.Log.Debug("MigratePostgresAsync skipped statement: {Msg}", ex.Message); }
        }
    }
}
