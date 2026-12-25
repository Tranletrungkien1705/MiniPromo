using System.Data.Common;
using System.Security.Claims;
using System.Text.Json;
using VinaCore.Core.Data;

namespace MiniPromo.Endpoints;

public sealed record BlockDeviceRequest(string? Reason, bool? BlockPhoneAlso);
public sealed record BatchBlockRequest(List<long> Ids, string? Reason);
public sealed record CreateSctDossierRequest(
    string CampaignCode,
    string ProgramName,
    string? FilingType,
    string? AuthorityName,
    string? ProvinceScope,
    bool IsConcentratedPromo,
    decimal DiscountPercent,
    decimal TotalPromoValue,
    string? StartDate,
    string? EndDate,
    string? Notes);

public sealed record PromoAuditEntry(
    string Id,
    string ActionLabel,
    string Actor,
    string ActorRole,
    string Timestamp,
    string Note,
    Dictionary<string, object?> Before,
    Dictionary<string, object?> After);

public sealed record PromoFraudAlertDto(
    long Id,
    string AlertCode,
    string RuleType,
    string RuleLabel,
    string CampaignCode,
    string VoucherCode,
    string Phone,
    string NationalIdMasked,
    string DeviceFingerprint,
    string IpAddress,
    int HitCountPerHour,
    int RiskScore,
    decimal EstimatedLoss,
    string Status,
    string? BlockReason,
    string? BlockedBy,
    string? BlockedAtUtc,
    string DetectedAtUtc,
    List<PromoAuditEntry> AuditTrail);

public sealed record PromoSctDossierDto(
    long Id,
    string DossierCode,
    string CampaignCode,
    string ProgramName,
    string FilingType,
    string DecreeRef,
    string AuthorityName,
    string ProvinceScope,
    bool IsConcentratedPromo,
    decimal DiscountPercent,
    decimal MaxAllowedPercent,
    decimal TotalPromoValue,
    string StartDate,
    string EndDate,
    string ComplianceStatus,
    string FilingStatus,
    string Notes,
    string CreatedAtUtc,
    List<PromoAuditEntry> AuditTrail);

public sealed class AntiFraudNd81Store
{
    private static readonly JsonSerializerOptions JsonOpts = new(JsonSerializerDefaults.Web);
    private readonly string _connStr;
    private readonly bool _isPostgres;
    private readonly SemaphoreSlim _initGate = new(1, 1);
    private volatile bool _initialized;

    public AntiFraudNd81Store(IConfiguration cfg)
    {
        _connStr = Environment.GetEnvironmentVariable("CONNECTION_STRING")
            ?? cfg.GetConnectionString("DefaultConnection")
            ?? "Data Source=minipromo.db";
        _isPostgres = VinaDbUtil.IsPostgreSql(_connStr);
    }

    private async Task EnsureInitializedAsync(CancellationToken ct)
    {
        if (_initialized) return;
        await _initGate.WaitAsync(ct);
        try
        {
            if (_initialized) return;
            await using var conn = await VinaDbUtil.OpenConnectionAsync(_connStr, ct);

            var idCol = _isPostgres ? "BIGSERIAL PRIMARY KEY" : "INTEGER PRIMARY KEY AUTOINCREMENT";
            var decCol = _isPostgres ? "NUMERIC(18,2)" : "REAL";
            var pctCol = _isPostgres ? "NUMERIC(5,2)" : "REAL";

            await ExecNonQueryAsync(conn, $"""
                CREATE TABLE IF NOT EXISTS PromoFraudAlerts (
                    Id {idCol},
                    AlertCode TEXT NOT NULL UNIQUE,
                    RuleType TEXT NOT NULL,
                    RuleLabel TEXT NOT NULL,
                    CampaignCode TEXT NOT NULL,
                    VoucherCode TEXT NOT NULL,
                    Phone TEXT NOT NULL,
                    NationalIdMasked TEXT NOT NULL,
                    DeviceFingerprint TEXT NOT NULL,
                    IpAddress TEXT NOT NULL,
                    HitCountPerHour INTEGER NOT NULL DEFAULT 1,
                    RiskScore INTEGER NOT NULL DEFAULT 50,
                    EstimatedLoss {decCol} NOT NULL DEFAULT 0,
                    Status TEXT NOT NULL DEFAULT 'Open',
                    BlockReason TEXT,
                    BlockedBy TEXT,
                    BlockedAtUtc TEXT,
                    DetectedAtUtc TEXT NOT NULL,
                    AuditJson TEXT NOT NULL DEFAULT '[]'
                );
                """, ct);

            await ExecNonQueryAsync(conn, $"""
                CREATE TABLE IF NOT EXISTS PromoSctDossiers (
                    Id {idCol},
                    DossierCode TEXT NOT NULL UNIQUE,
                    CampaignCode TEXT NOT NULL,
                    ProgramName TEXT NOT NULL,
                    FilingType TEXT NOT NULL,
                    DecreeRef TEXT NOT NULL,
                    AuthorityName TEXT NOT NULL,
                    ProvinceScope TEXT NOT NULL,
                    IsConcentratedPromo INTEGER NOT NULL DEFAULT 0,
                    DiscountPercent {pctCol} NOT NULL DEFAULT 0,
                    MaxAllowedPercent {pctCol} NOT NULL DEFAULT 50,
                    TotalPromoValue {decCol} NOT NULL DEFAULT 0,
                    StartDate TEXT NOT NULL,
                    EndDate TEXT NOT NULL,
                    ComplianceStatus TEXT NOT NULL DEFAULT 'Compliant',
                    FilingStatus TEXT NOT NULL DEFAULT 'Submitted',
                    Notes TEXT NOT NULL DEFAULT '',
                    CreatedAtUtc TEXT NOT NULL,
                    AuditJson TEXT NOT NULL DEFAULT '[]'
                );
                """, ct);

            var alertCount = await ExecScalarLongAsync(conn, "SELECT COUNT(*) FROM PromoFraudAlerts;", ct);
            if (alertCount == 0)
            {
                await SeedFraudAlertsAsync(conn, ct);
            }

            var dossierCount = await ExecScalarLongAsync(conn, "SELECT COUNT(*) FROM PromoSctDossiers;", ct);
            if (dossierCount == 0)
            {
                await SeedDossiersAsync(conn, ct);
            }

            _initialized = true;
        }
        finally
        {
            _initGate.Release();
        }
    }

    private static async Task SeedFraudAlertsAsync(DbConnection conn, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var seeds = new[]
        {
            new
            {
                AlertCode = "AF-2026-001", RuleType = "DeviceFingerprint", RuleLabel = "Trùng Device Fingerprint",
                CampaignCode = "TET2026", VoucherCode = "TET500K-991A", Phone = "0903112201", NationalIdMasked = "079094***218",
                DeviceFingerprint = "fp_a91f4c82e01b", IpAddress = "113.161.72.41", HitCountPerHour = 14, RiskScore = 96,
                EstimatedLoss = 7000000m, Status = "Open", BlockReason = (string?)null, BlockedBy = (string?)null, BlockedAtUtc = (string?)null
            },
            new
            {
                AlertCode = "AF-2026-002", RuleType = "VelocityCap", RuleLabel = "Vượt Velocity Cap (>5 mã/giờ)",
                CampaignCode = "FLASH-1212", VoucherCode = "FS200K-772B", Phone = "0912445588", NationalIdMasked = "001098***741",
                DeviceFingerprint = "fp_c34d8910ab44", IpAddress = "14.232.180.19", HitCountPerHour = 19, RiskScore = 94,
                EstimatedLoss = 3800000m, Status = "Open", BlockReason = (string?)null, BlockedBy = (string?)null, BlockedAtUtc = (string?)null
            },
            new
            {
                AlertCode = "AF-2026-003", RuleType = "DuplicateIdPhone", RuleLabel = "Trùng CCCD/SĐT ảo",
                CampaignCode = "TET2026", VoucherCode = "TET1M-334C", Phone = "0868990011", NationalIdMasked = "079091***502",
                DeviceFingerprint = "fp_88ef1209cd11", IpAddress = "42.114.205.88", HitCountPerHour = 9, RiskScore = 92,
                EstimatedLoss = 9000000m, Status = "Open", BlockReason = (string?)null, BlockedBy = (string?)null, BlockedAtUtc = (string?)null
            },
            new
            {
                AlertCode = "AF-2026-004", RuleType = "DeviceFingerprint", RuleLabel = "Trùng Device Fingerprint",
                CampaignCode = "VIP-Q4", VoucherCode = "VIP300K-118D", Phone = "0937665544", NationalIdMasked = "048095***819",
                DeviceFingerprint = "fp_e7710aa391fc", IpAddress = "27.72.144.63", HitCountPerHour = 11, RiskScore = 89,
                EstimatedLoss = 3300000m, Status = "Investigating", BlockReason = (string?)null, BlockedBy = (string?)null, BlockedAtUtc = (string?)null
            },
            new
            {
                AlertCode = "AF-2026-005", RuleType = "VelocityCap", RuleLabel = "Vượt Velocity Cap (>5 mã/giờ)",
                CampaignCode = "TIKTOK-LIVE", VoucherCode = "TT150K-550E", Phone = "0975332211", NationalIdMasked = "031099***604",
                DeviceFingerprint = "fp_19b2cc7402ed", IpAddress = "118.70.128.210", HitCountPerHour = 23, RiskScore = 98,
                EstimatedLoss = 3450000m, Status = "Open", BlockReason = (string?)null, BlockedBy = (string?)null, BlockedAtUtc = (string?)null
            },
            new
            {
                AlertCode = "AF-2026-006", RuleType = "DuplicateIdPhone", RuleLabel = "Trùng CCCD/SĐT ảo",
                CampaignCode = "SHOPEE-MALL", VoucherCode = "SP250K-601F", Phone = "0834119922", NationalIdMasked = "079097***330",
                DeviceFingerprint = "fp_55da0981ff20", IpAddress = "171.244.64.15", HitCountPerHour = 7, RiskScore = 86,
                EstimatedLoss = 1750000m, Status = "Open", BlockReason = (string?)null, BlockedBy = (string?)null, BlockedAtUtc = (string?)null
            },
            new
            {
                AlertCode = "AF-2026-007", RuleType = "DeviceFingerprint", RuleLabel = "Trùng Device Fingerprint",
                CampaignCode = "FLASH-1212", VoucherCode = "FS200K-889G", Phone = "0909887711", NationalIdMasked = "079092***115",
                DeviceFingerprint = "fp_4410be77ac09", IpAddress = "115.79.45.102", HitCountPerHour = 16, RiskScore = 95,
                EstimatedLoss = 3200000m, Status = "Blocked",
                BlockReason = (string?)"Chặn tự động: giả lập 16 thiết bị Android Emulator săn mã Flash Sale",
                BlockedBy = (string?)"RiskGuard Engine", BlockedAtUtc = (string?)now.AddHours(-2).ToString("O")
            },
            new
            {
                AlertCode = "AF-2026-008", RuleType = "VelocityCap", RuleLabel = "Vượt Velocity Cap (>5 mã/giờ)",
                CampaignCode = "TET2026", VoucherCode = "TET500K-412H", Phone = "0948776655", NationalIdMasked = "001096***928",
                DeviceFingerprint = "fp_90cd4512be77", IpAddress = "123.25.21.74", HitCountPerHour = 8, RiskScore = 81,
                EstimatedLoss = 4000000m, Status = "Investigating", BlockReason = (string?)null, BlockedBy = (string?)null, BlockedAtUtc = (string?)null
            },
            new
            {
                AlertCode = "AF-2026-009", RuleType = "DuplicateIdPhone", RuleLabel = "Trùng CCCD/SĐT ảo",
                CampaignCode = "QR-LUCKY", VoucherCode = "QR500K-221J", Phone = "0855223344", NationalIdMasked = "077093***451",
                DeviceFingerprint = "fp_71aa22bc8901", IpAddress = "14.161.33.90", HitCountPerHour = 10, RiskScore = 91,
                EstimatedLoss = 5000000m, Status = "Open", BlockReason = (string?)null, BlockedBy = (string?)null, BlockedAtUtc = (string?)null
            },
            new
            {
                AlertCode = "AF-2026-010", RuleType = "VelocityCap", RuleLabel = "Vượt Velocity Cap (>5 mã/giờ)",
                CampaignCode = "VIP-Q4", VoucherCode = "VIP300K-774K", Phone = "0966554433", NationalIdMasked = "038094***109",
                DeviceFingerprint = "fp_30fe91a2dc88", IpAddress = "113.190.232.11", HitCountPerHour = 13, RiskScore = 90,
                EstimatedLoss = 3900000m, Status = "Blocked",
                BlockReason = (string?)"Chặn SĐT & Fingerprint dùng script gọi API đổi voucher 13 lần/giờ",
                BlockedBy = (string?)"Phạm Trade Marketing", BlockedAtUtc = (string?)now.AddHours(-4).ToString("O")
            }
        };

        foreach (var s in seeds)
        {
            var initialAudit = new List<PromoAuditEntry>
            {
                new(
                    Id: $"aud-{s.AlertCode}-init",
                    ActionLabel: s.Status == "Blocked" ? "Phát hiện & Chặn thiết bị" : "Phát hiện bất thường Anti-Fraud",
                    Actor: s.BlockedBy ?? "Anti-Fraud Guard",
                    ActorRole: s.Status == "Blocked" ? "RiskAdmin" : "System",
                    Timestamp: now.AddHours(-3).ToString("O"),
                    Note: s.BlockReason ?? $"{s.RuleLabel} ({s.HitCountPerHour} mã/giờ · rủi ro {s.RiskScore}/100)",
                    Before: new Dictionary<string, object?> { ["status"] = "Detected", ["riskScore"] = s.RiskScore },
                    After: new Dictionary<string, object?> { ["status"] = s.Status, ["deviceFingerprint"] = s.DeviceFingerprint, ["blockReason"] = s.BlockReason })
            };

            await using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                INSERT INTO PromoFraudAlerts
                (AlertCode, RuleType, RuleLabel, CampaignCode, VoucherCode, Phone, NationalIdMasked, DeviceFingerprint,
                 IpAddress, HitCountPerHour, RiskScore, EstimatedLoss, Status, BlockReason, BlockedBy, BlockedAtUtc, DetectedAtUtc, AuditJson)
                VALUES
                (@AlertCode, @RuleType, @RuleLabel, @CampaignCode, @VoucherCode, @Phone, @NationalIdMasked, @DeviceFingerprint,
                 @IpAddress, @HitCountPerHour, @RiskScore, @EstimatedLoss, @Status, @BlockReason, @BlockedBy, @BlockedAtUtc, @DetectedAtUtc, @AuditJson);
                """;
            VinaDbUtil.AddParameter(cmd, "@AlertCode", s.AlertCode);
            VinaDbUtil.AddParameter(cmd, "@RuleType", s.RuleType);
            VinaDbUtil.AddParameter(cmd, "@RuleLabel", s.RuleLabel);
            VinaDbUtil.AddParameter(cmd, "@CampaignCode", s.CampaignCode);
            VinaDbUtil.AddParameter(cmd, "@VoucherCode", s.VoucherCode);
            VinaDbUtil.AddParameter(cmd, "@Phone", s.Phone);
            VinaDbUtil.AddParameter(cmd, "@NationalIdMasked", s.NationalIdMasked);
            VinaDbUtil.AddParameter(cmd, "@DeviceFingerprint", s.DeviceFingerprint);
            VinaDbUtil.AddParameter(cmd, "@IpAddress", s.IpAddress);
            VinaDbUtil.AddParameter(cmd, "@HitCountPerHour", s.HitCountPerHour);
            VinaDbUtil.AddParameter(cmd, "@RiskScore", s.RiskScore);
            VinaDbUtil.AddParameter(cmd, "@EstimatedLoss", s.EstimatedLoss);
            VinaDbUtil.AddParameter(cmd, "@Status", s.Status);
            VinaDbUtil.AddParameter(cmd, "@BlockReason", s.BlockReason);
            VinaDbUtil.AddParameter(cmd, "@BlockedBy", s.BlockedBy);
            VinaDbUtil.AddParameter(cmd, "@BlockedAtUtc", s.BlockedAtUtc);
            VinaDbUtil.AddParameter(cmd, "@DetectedAtUtc", now.AddMinutes(-20 * (s.RiskScore % 10 + 1)).ToString("O"));
            VinaDbUtil.AddParameter(cmd, "@AuditJson", JsonSerializer.Serialize(initialAudit, JsonOpts));
            await cmd.ExecuteNonQueryAsync(ct);
        }
    }

    private static async Task SeedDossiersAsync(DbConnection conn, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var seeds = new[]
        {
            new
            {
                DossierCode = "SCT-ND128-001", CampaignCode = "TET2026",
                ProgramName = "Khuyến mãi Tập trung Tết Nguyên Đán 2026 (Giảm sâu tới 80%)",
                FilingType = "ThongBao", AuthorityName = "Cục Xúc tiến thương mại - Bộ Công Thương",
                ProvinceScope = ">= 2 Tỉnh/TP (Bộ CT)", IsConcentratedPromo = true,
                DiscountPercent = 80m, MaxAllowedPercent = 100m, TotalPromoValue = 1250000000m,
                StartDate = "2026-01-15", EndDate = "2026-02-15", FilingStatus = "Approved",
                Notes = "Thuộc đợt Khuyến mãi tập trung dịp Tết theo khoản 4 Điều 6 NĐ 81/2018 & sửa đổi NĐ 128/2024/NĐ-CP."
            },
            new
            {
                DossierCode = "SCT-ND128-002", CampaignCode = "FLASH-1212",
                ProgramName = "Siêu Hội Giảm Giá 12.12 — Trần giảm giá 45%",
                FilingType = "ThongBao", AuthorityName = "Sở Công Thương TP.HCM",
                ProvinceScope = "1 Tỉnh/TP", IsConcentratedPromo = false,
                DiscountPercent = 45m, MaxAllowedPercent = 50m, TotalPromoValue = 420000000m,
                StartDate = "2026-12-10", EndDate = "2026-12-15", FilingStatus = "Approved",
                Notes = "Hồ sơ thông báo hoạt động khuyến mãi trực tuyến, tuân thủ trần <= 50%."
            },
            new
            {
                DossierCode = "SCT-ND128-003", CampaignCode = "QR-LUCKY",
                ProgramName = "Quét Tem QR Trúng Xe & Vàng 9999 (Chương trình mang tính may rủi)",
                FilingType = "DangKy", AuthorityName = "Cục Xúc tiến thương mại - Bộ Công Thương",
                ProvinceScope = ">= 2 Tỉnh/TP (Bộ CT)", IsConcentratedPromo = false,
                DiscountPercent = 30m, MaxAllowedPercent = 50m, TotalPromoValue = 890000000m,
                StartDate = "2026-11-01", EndDate = "2026-12-31", FilingStatus = "Approved",
                Notes = "Đã có công văn xác nhận đăng ký tổ chức quay số may rủi toàn quốc."
            },
            new
            {
                DossierCode = "SCT-ND128-004", CampaignCode = "VN-GRAND-SALE",
                ProgramName = "Tháng Khuyến mãi Tập trung Quốc gia (Vietnam Grand Sale 2026)",
                FilingType = "ThongBao", AuthorityName = "Sở Công Thương Hà Nội",
                ProvinceScope = "1 Tỉnh/TP", IsConcentratedPromo = true,
                DiscountPercent = 100m, MaxAllowedPercent = 100m, TotalPromoValue = 650000000m,
                StartDate = "2026-12-01", EndDate = "2026-12-31", FilingStatus = "Submitted",
                Notes = "Áp dụng trần 100% theo Quyết định tổ chức Vietnam Grand Sale của Bộ Công Thương."
            },
            new
            {
                DossierCode = "SCT-ND128-005", CampaignCode = "VIP-Q4",
                ProgramName = "Tri ân Hội viên VIP Quý IV — Voucher giảm trực tiếp 35%",
                FilingType = "ThongBao", AuthorityName = "Sở Công Thương Đà Nẵng",
                ProvinceScope = "1 Tỉnh/TP", IsConcentratedPromo = false,
                DiscountPercent = 35m, MaxAllowedPercent = 50m, TotalPromoValue = 280000000m,
                StartDate = "2026-10-15", EndDate = "2026-12-20", FilingStatus = "Submitted",
                Notes = "Miễn thủ tục thông báo giấy nếu dưới 100Tr; gói 280Tr đã nộp qua Cổng DVC."
            },
            new
            {
                DossierCode = "SCT-ND128-006", CampaignCode = "TIKTOK-LIVE",
                ProgramName = "Livestream Flash Deal TikTok Shop — Giảm 48% + Quà tặng kèm",
                FilingType = "ThongBao", AuthorityName = "Sở Công Thương TP.HCM",
                ProvinceScope = "1 Tỉnh/TP", IsConcentratedPromo = false,
                DiscountPercent = 48m, MaxAllowedPercent = 50m, TotalPromoValue = 310000000m,
                StartDate = "2026-12-05", EndDate = "2026-12-25", FilingStatus = "Submitted",
                Notes = "Đã đối soát trần tổng chiết khấu + giá trị hàng tặng <= 50% đơn giá niêm yết."
            },
            new
            {
                DossierCode = "SCT-ND128-007", CampaignCode = "SHOPEE-MALL",
                ProgramName = "Bốc thăm Hóa đơn Vàng Shopee Mall (May rủi nội tỉnh)",
                FilingType = "DangKy", AuthorityName = "Sở Công Thương Hà Nội",
                ProvinceScope = "1 Tỉnh/TP", IsConcentratedPromo = false,
                DiscountPercent = 25m, MaxAllowedPercent = 50m, TotalPromoValue = 540000000m,
                StartDate = "2026-12-01", EndDate = "2027-01-10", FilingStatus = "NeedSupplement",
                Notes = "Sở yêu cầu bổ sung mẫu bằng chứng trúng thưởng theo Mẫu 02 NĐ 128/2024."
            },
            new
            {
                DossierCode = "SCT-ND128-008", CampaignCode = "XMAS-2026",
                ProgramName = "Giáng Sinh Rực Rỡ — Chương trình Tập trung Sở CT TP.HCM",
                FilingType = "ThongBao", AuthorityName = "Sở Công Thương TP.HCM",
                ProvinceScope = "1 Tỉnh/TP", IsConcentratedPromo = true,
                DiscountPercent = 70m, MaxAllowedPercent = 100m, TotalPromoValue = 480000000m,
                StartDate = "2026-12-15", EndDate = "2026-12-26", FilingStatus = "Approved",
                Notes = "Đợt Shopping Season TP.HCM cho phép mức giảm tối đa 100%."
            }
        };

        foreach (var s in seeds)
        {
            var initialAudit = new List<PromoAuditEntry>
            {
                new(
                    Id: $"aud-{s.DossierCode}-init",
                    ActionLabel: "Khởi tạo & Kiểm định NĐ 81/128",
                    Actor: "Pháp chế Trade Marketing",
                    ActorRole: "LegalCompliance",
                    Timestamp: now.AddDays(-2).ToString("O"),
                    Note: $"Hợp lệ trần {s.DiscountPercent}% <= {s.MaxAllowedPercent}% ({(s.IsConcentratedPromo ? "Đợt Tập trung" : "Thông thường")})",
                    Before: new Dictionary<string, object?> { ["filingStatus"] = "Draft" },
                    After: new Dictionary<string, object?>
                    {
                        ["filingStatus"] = s.FilingStatus,
                        ["discountPercent"] = s.DiscountPercent,
                        ["maxAllowedPercent"] = s.MaxAllowedPercent,
                        ["complianceStatus"] = "Compliant"
                    })
            };

            await using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                INSERT INTO PromoSctDossiers
                (DossierCode, CampaignCode, ProgramName, FilingType, DecreeRef, AuthorityName, ProvinceScope,
                 IsConcentratedPromo, DiscountPercent, MaxAllowedPercent, TotalPromoValue, StartDate, EndDate,
                 ComplianceStatus, FilingStatus, Notes, CreatedAtUtc, AuditJson)
                VALUES
                (@DossierCode, @CampaignCode, @ProgramName, @FilingType, @DecreeRef, @AuthorityName, @ProvinceScope,
                 @IsConcentratedPromo, @DiscountPercent, @MaxAllowedPercent, @TotalPromoValue, @StartDate, @EndDate,
                 @ComplianceStatus, @FilingStatus, @Notes, @CreatedAtUtc, @AuditJson);
                """;
            VinaDbUtil.AddParameter(cmd, "@DossierCode", s.DossierCode);
            VinaDbUtil.AddParameter(cmd, "@CampaignCode", s.CampaignCode);
            VinaDbUtil.AddParameter(cmd, "@ProgramName", s.ProgramName);
            VinaDbUtil.AddParameter(cmd, "@FilingType", s.FilingType);
            VinaDbUtil.AddParameter(cmd, "@DecreeRef", "NĐ 81/2018 & NĐ 128/2024/NĐ-CP");
            VinaDbUtil.AddParameter(cmd, "@AuthorityName", s.AuthorityName);
            VinaDbUtil.AddParameter(cmd, "@ProvinceScope", s.ProvinceScope);
            VinaDbUtil.AddParameter(cmd, "@IsConcentratedPromo", s.IsConcentratedPromo ? 1 : 0);
            VinaDbUtil.AddParameter(cmd, "@DiscountPercent", s.DiscountPercent);
            VinaDbUtil.AddParameter(cmd, "@MaxAllowedPercent", s.MaxAllowedPercent);
            VinaDbUtil.AddParameter(cmd, "@TotalPromoValue", s.TotalPromoValue);
            VinaDbUtil.AddParameter(cmd, "@StartDate", s.StartDate);
            VinaDbUtil.AddParameter(cmd, "@EndDate", s.EndDate);
            VinaDbUtil.AddParameter(cmd, "@ComplianceStatus", "Compliant");
            VinaDbUtil.AddParameter(cmd, "@FilingStatus", s.FilingStatus);
            VinaDbUtil.AddParameter(cmd, "@Notes", s.Notes);
            VinaDbUtil.AddParameter(cmd, "@CreatedAtUtc", now.AddDays(-2).ToString("O"));
            VinaDbUtil.AddParameter(cmd, "@AuditJson", JsonSerializer.Serialize(initialAudit, JsonOpts));
            await cmd.ExecuteNonQueryAsync(ct);
        }
    }

    public async Task<object> GetSummaryAsync(CancellationToken ct)
    {
        await EnsureInitializedAsync(ct);
        await using var conn = await VinaDbUtil.OpenConnectionAsync(_connStr, ct);

        var alerts = await ReadAllAlertsAsync(conn, null, ct);
        var dossiers = await ReadAllDossiersAsync(conn, null, ct);

        var openAlerts = alerts.Count(a => a.Status is "Open" or "Investigating");
        var blockedAlerts = alerts.Count(a => a.Status == "Blocked");
        var highRiskAlerts = alerts.Count(a => a.RiskScore >= 85 && a.Status != "Blocked");
        var preventedLoss = alerts.Where(a => a.Status == "Blocked").Sum(a => a.EstimatedLoss);
        var atRiskLoss = alerts.Where(a => a.Status is "Open" or "Investigating").Sum(a => a.EstimatedLoss);

        return new
        {
            totalAlerts = alerts.Count,
            openAlerts,
            blockedAlerts,
            highRiskAlerts,
            preventedLoss,
            atRiskLoss,
            totalDossiers = dossiers.Count,
            approvedDossiers = dossiers.Count(d => d.FilingStatus == "Approved"),
            submittedDossiers = dossiers.Count(d => d.FilingStatus == "Submitted"),
            concentratedDossiers = dossiers.Count(d => d.IsConcentratedPromo),
            totalPromoValue = dossiers.Sum(d => d.TotalPromoValue)
        };
    }

    public async Task<object> ListAlertsAsync(string? q, string? status, string? ruleType, int? minRisk, int page, int pageSize, CancellationToken ct)
    {
        await EnsureInitializedAsync(ct);
        await using var conn = await VinaDbUtil.OpenConnectionAsync(_connStr, ct);

        var all = await ReadAllAlertsAsync(conn, null, ct);
        IEnumerable<PromoFraudAlertDto> filtered = all;

        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = q.Trim();
            filtered = filtered.Where(a =>
                a.AlertCode.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                a.CampaignCode.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                a.VoucherCode.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                a.Phone.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                a.DeviceFingerprint.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                a.RuleLabel.Contains(term, StringComparison.OrdinalIgnoreCase));
        }
        if (!string.IsNullOrWhiteSpace(status) && !status.Equals("all", StringComparison.OrdinalIgnoreCase))
        {
            if (status.Equals("Active", StringComparison.OrdinalIgnoreCase))
                filtered = filtered.Where(a => a.Status is "Open" or "Investigating");
            else
                filtered = filtered.Where(a => a.Status.Equals(status, StringComparison.OrdinalIgnoreCase));
        }
        if (!string.IsNullOrWhiteSpace(ruleType) && !ruleType.Equals("all", StringComparison.OrdinalIgnoreCase))
            filtered = filtered.Where(a => a.RuleType.Equals(ruleType, StringComparison.OrdinalIgnoreCase));
        if (minRisk is > 0)
            filtered = filtered.Where(a => a.RiskScore >= minRisk.Value);

        var list = filtered
            .OrderBy(a => a.Status == "Open" ? 0 : a.Status == "Investigating" ? 1 : 2)
            .ThenByDescending(a => a.RiskScore)
            .ThenByDescending(a => a.Id)
            .ToList();

        var safeSize = Math.Clamp(pageSize <= 0 ? 25 : pageSize, 1, 100);
        var safePage = Math.Max(1, page);
        var total = list.Count;
        var totalPages = Math.Max(1, (int)Math.Ceiling(total / (double)safeSize));
        var items = list.Skip((safePage - 1) * safeSize).Take(safeSize).ToList();

        return new { items, total, page = safePage, pageSize = safeSize, totalPages };
    }

    public async Task<(PromoFraudAlertDto? Item, PromoAuditEntry? Audit)> BlockDeviceAsync(
        long id, BlockDeviceRequest? req, string actor, string actorRole, CancellationToken ct)
    {
        await EnsureInitializedAsync(ct);
        await using var conn = await VinaDbUtil.OpenConnectionAsync(_connStr, ct);
        await using var tx = await conn.BeginTransactionAsync(ct);

        var existing = await ReadAlertByIdAsync(conn, tx, id, ct);
        if (existing is null) return (null, null);

        var (updated, audit) = await ApplyBlockInTxAsync(conn, tx, existing, req?.Reason, req?.BlockPhoneAlso ?? true, actor, actorRole, ct);
        await tx.CommitAsync(ct);
        return (updated, audit);
    }

    public async Task<(int BlockedCount, int SkippedCount, List<PromoFraudAlertDto> Items, List<PromoAuditEntry> Audits)> BatchBlockAsync(
        BatchBlockRequest req, string actor, string actorRole, CancellationToken ct)
    {
        await EnsureInitializedAsync(ct);
        await using var conn = await VinaDbUtil.OpenConnectionAsync(_connStr, ct);
        await using var tx = await conn.BeginTransactionAsync(ct);

        var items = new List<PromoFraudAlertDto>();
        var audits = new List<PromoAuditEntry>();
        int skipped = 0;

        foreach (var id in req.Ids.Distinct())
        {
            var existing = await ReadAlertByIdAsync(conn, tx, id, ct);
            if (existing is null || existing.Status == "Blocked")
            {
                skipped++;
                continue;
            }
            var (updated, audit) = await ApplyBlockInTxAsync(conn, tx, existing, req.Reason, true, actor, actorRole, ct);
            items.Add(updated);
            audits.Add(audit);
        }

        await tx.CommitAsync(ct);
        return (items.Count, skipped, items, audits);
    }

    private static async Task<(PromoFraudAlertDto Updated, PromoAuditEntry Audit)> ApplyBlockInTxAsync(
        DbConnection conn,
        DbTransaction tx,
        PromoFraudAlertDto existing,
        string? rawReason,
        bool blockPhoneAlso,
        string actor,
        string actorRole,
        CancellationToken ct)
    {
        var nowIso = DateTime.UtcNow.ToString("O");
        var reason = string.IsNullOrWhiteSpace(rawReason)
            ? $"Chặn thiết bị {existing.DeviceFingerprint}{(blockPhoneAlso ? $" & SĐT {existing.Phone}" : "")} do {existing.RuleLabel}"
            : rawReason.Trim();

        var audit = new PromoAuditEntry(
            Id: $"aud-{existing.AlertCode}-{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}",
            ActionLabel: "Chặn Device Fingerprint & SĐT",
            Actor: actor,
            ActorRole: actorRole,
            Timestamp: nowIso,
            Note: reason,
            Before: new Dictionary<string, object?>
            {
                ["status"] = existing.Status,
                ["blockReason"] = existing.BlockReason,
                ["blockedBy"] = existing.BlockedBy,
                ["blockedAtUtc"] = existing.BlockedAtUtc
            },
            After: new Dictionary<string, object?>
            {
                ["status"] = "Blocked",
                ["blockReason"] = reason,
                ["blockedBy"] = actor,
                ["blockedAtUtc"] = nowIso,
                ["deviceFingerprint"] = existing.DeviceFingerprint,
                ["phoneBlocked"] = blockPhoneAlso ? existing.Phone : null
            });

        var trail = new List<PromoAuditEntry> { audit };
        trail.AddRange(existing.AuditTrail);

        await using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = """
            UPDATE PromoFraudAlerts
            SET Status = 'Blocked',
                BlockReason = @BlockReason,
                BlockedBy = @BlockedBy,
                BlockedAtUtc = @BlockedAtUtc,
                AuditJson = @AuditJson
            WHERE Id = @Id;
            """;
        VinaDbUtil.AddParameter(cmd, "@BlockReason", reason);
        VinaDbUtil.AddParameter(cmd, "@BlockedBy", actor);
        VinaDbUtil.AddParameter(cmd, "@BlockedAtUtc", nowIso);
        VinaDbUtil.AddParameter(cmd, "@AuditJson", JsonSerializer.Serialize(trail, JsonOpts));
        VinaDbUtil.AddParameter(cmd, "@Id", existing.Id);
        await cmd.ExecuteNonQueryAsync(ct);

        var updated = existing with
        {
            Status = "Blocked",
            BlockReason = reason,
            BlockedBy = actor,
            BlockedAtUtc = nowIso,
            AuditTrail = trail
        };
        return (updated, audit);
    }

    public async Task<object> ListDossiersAsync(string? q, string? filingStatus, string? filingType, bool? concentratedOnly, int page, int pageSize, CancellationToken ct)
    {
        await EnsureInitializedAsync(ct);
        await using var conn = await VinaDbUtil.OpenConnectionAsync(_connStr, ct);

        var all = await ReadAllDossiersAsync(conn, null, ct);
        IEnumerable<PromoSctDossierDto> filtered = all;

        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = q.Trim();
            filtered = filtered.Where(d =>
                d.DossierCode.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                d.CampaignCode.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                d.ProgramName.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                d.AuthorityName.Contains(term, StringComparison.OrdinalIgnoreCase));
        }
        if (!string.IsNullOrWhiteSpace(filingStatus) && !filingStatus.Equals("all", StringComparison.OrdinalIgnoreCase))
            filtered = filtered.Where(d => d.FilingStatus.Equals(filingStatus, StringComparison.OrdinalIgnoreCase));
        if (!string.IsNullOrWhiteSpace(filingType) && !filingType.Equals("all", StringComparison.OrdinalIgnoreCase))
            filtered = filtered.Where(d => d.FilingType.Equals(filingType, StringComparison.OrdinalIgnoreCase));
        if (concentratedOnly == true)
            filtered = filtered.Where(d => d.IsConcentratedPromo);

        var list = filtered.OrderByDescending(d => d.Id).ToList();
        var safeSize = Math.Clamp(pageSize <= 0 ? 25 : pageSize, 1, 100);
        var safePage = Math.Max(1, page);
        var total = list.Count;
        var totalPages = Math.Max(1, (int)Math.Ceiling(total / (double)safeSize));
        var items = list.Skip((safePage - 1) * safeSize).Take(safeSize).ToList();

        return new { items, total, page = safePage, pageSize = safeSize, totalPages };
    }

    public async Task<(PromoSctDossierDto? Item, PromoAuditEntry? Audit, string? ErrorCode, string? ErrorMessage, decimal MaxAllowed)> CreateDossierAsync(
        CreateSctDossierRequest req, string actor, string actorRole, CancellationToken ct)
    {
        var maxAllowed = req.IsConcentratedPromo ? 100m : 50m;

        if (string.IsNullOrWhiteSpace(req.CampaignCode) || string.IsNullOrWhiteSpace(req.ProgramName))
            return (null, null, "INVALID_REQUEST", "Cần nhập mã chiến dịch (CampaignCode) và tên chương trình khuyến mãi (ProgramName).", maxAllowed);

        if (req.DiscountPercent <= 0)
            return (null, null, "INVALID_DISCOUNT", "Mức giảm giá (DiscountPercent) phải lớn hơn 0%.", maxAllowed);

        if (req.DiscountPercent > maxAllowed)
        {
            var msg = req.IsConcentratedPromo
                ? $"Vi phạm trần NĐ 81/2018 & NĐ 128/2024/NĐ-CP: Mức giảm {req.DiscountPercent}% vượt quá mức tối đa 100% của đợt Khuyến mãi tập trung."
                : $"Vi phạm trần NĐ 81/2018 & NĐ 128/2024/NĐ-CP: Chương trình thông thường chỉ được giảm tối đa 50% (đang nhập {req.DiscountPercent}%). Chỉ được áp dụng tới 100% khi thuộc đợt Khuyến mãi tập trung.";
            return (null, null, "VIOLATION_ND81_128_CAP", msg, maxAllowed);
        }

        if (req.TotalPromoValue < 0)
            return (null, null, "INVALID_VALUE", "Tổng giá trị hàng hóa/dịch vụ dùng để khuyến mãi không được âm.", maxAllowed);

        await EnsureInitializedAsync(ct);
        await using var conn = await VinaDbUtil.OpenConnectionAsync(_connStr, ct);

        var seq = await ExecScalarLongAsync(conn, "SELECT COUNT(*) FROM PromoSctDossiers;", ct) + 1;
        var dossierCode = $"SCT-ND128-{seq:000}-{DateTime.UtcNow:HHmm}";
        var nowIso = DateTime.UtcNow.ToString("O");
        var filingType = string.IsNullOrWhiteSpace(req.FilingType) ? "ThongBao" : req.FilingType.Trim();
        var authority = string.IsNullOrWhiteSpace(req.AuthorityName) ? "Sở Công Thương TP.HCM" : req.AuthorityName.Trim();
        var provinceScope = string.IsNullOrWhiteSpace(req.ProvinceScope) ? "1 Tỉnh/TP" : req.ProvinceScope.Trim();
        var startDate = string.IsNullOrWhiteSpace(req.StartDate) ? DateTime.Today.ToString("yyyy-MM-dd") : req.StartDate.Trim();
        var endDate = string.IsNullOrWhiteSpace(req.EndDate) ? DateTime.Today.AddDays(30).ToString("yyyy-MM-dd") : req.EndDate.Trim();
        var notes = req.Notes?.Trim() ?? "";

        var audit = new PromoAuditEntry(
            Id: $"aud-{dossierCode}-create",
            ActionLabel: "Tạo & Nộp hồ sơ Sở Công Thương NĐ 81/128",
            Actor: actor,
            ActorRole: actorRole,
            Timestamp: nowIso,
            Note: $"Đạt kiểm định trần {req.DiscountPercent}% <= {maxAllowed}% ({(req.IsConcentratedPromo ? "Đợt Tập trung" : "Thông thường")})",
            Before: new Dictionary<string, object?> { ["filingStatus"] = null, ["complianceStatus"] = null },
            After: new Dictionary<string, object?>
            {
                ["dossierCode"] = dossierCode,
                ["campaignCode"] = req.CampaignCode.Trim(),
                ["discountPercent"] = req.DiscountPercent,
                ["maxAllowedPercent"] = maxAllowed,
                ["isConcentratedPromo"] = req.IsConcentratedPromo,
                ["complianceStatus"] = "Compliant",
                ["filingStatus"] = "Submitted"
            });

        var trail = new List<PromoAuditEntry> { audit };
        var insertSql = _isPostgres
            ? """
              INSERT INTO PromoSctDossiers
              (DossierCode, CampaignCode, ProgramName, FilingType, DecreeRef, AuthorityName, ProvinceScope,
               IsConcentratedPromo, DiscountPercent, MaxAllowedPercent, TotalPromoValue, StartDate, EndDate,
               ComplianceStatus, FilingStatus, Notes, CreatedAtUtc, AuditJson)
              VALUES
              (@DossierCode, @CampaignCode, @ProgramName, @FilingType, @DecreeRef, @AuthorityName, @ProvinceScope,
               @IsConcentratedPromo, @DiscountPercent, @MaxAllowedPercent, @TotalPromoValue, @StartDate, @EndDate,
               @ComplianceStatus, @FilingStatus, @Notes, @CreatedAtUtc, @AuditJson)
              RETURNING Id;
              """
            : """
              INSERT INTO PromoSctDossiers
              (DossierCode, CampaignCode, ProgramName, FilingType, DecreeRef, AuthorityName, ProvinceScope,
               IsConcentratedPromo, DiscountPercent, MaxAllowedPercent, TotalPromoValue, StartDate, EndDate,
               ComplianceStatus, FilingStatus, Notes, CreatedAtUtc, AuditJson)
              VALUES
              (@DossierCode, @CampaignCode, @ProgramName, @FilingType, @DecreeRef, @AuthorityName, @ProvinceScope,
               @IsConcentratedPromo, @DiscountPercent, @MaxAllowedPercent, @TotalPromoValue, @StartDate, @EndDate,
               @ComplianceStatus, @FilingStatus, @Notes, @CreatedAtUtc, @AuditJson);
              SELECT last_insert_rowid();
              """;

        await using var cmd = conn.CreateCommand();
        cmd.CommandText = insertSql;
        VinaDbUtil.AddParameter(cmd, "@DossierCode", dossierCode);
        VinaDbUtil.AddParameter(cmd, "@CampaignCode", req.CampaignCode.Trim());
        VinaDbUtil.AddParameter(cmd, "@ProgramName", req.ProgramName.Trim());
        VinaDbUtil.AddParameter(cmd, "@FilingType", filingType);
        VinaDbUtil.AddParameter(cmd, "@DecreeRef", "NĐ 81/2018 & NĐ 128/2024/NĐ-CP");
        VinaDbUtil.AddParameter(cmd, "@AuthorityName", authority);
        VinaDbUtil.AddParameter(cmd, "@ProvinceScope", provinceScope);
        VinaDbUtil.AddParameter(cmd, "@IsConcentratedPromo", req.IsConcentratedPromo ? 1 : 0);
        VinaDbUtil.AddParameter(cmd, "@DiscountPercent", req.DiscountPercent);
        VinaDbUtil.AddParameter(cmd, "@MaxAllowedPercent", maxAllowed);
        VinaDbUtil.AddParameter(cmd, "@TotalPromoValue", req.TotalPromoValue);
        VinaDbUtil.AddParameter(cmd, "@StartDate", startDate);
        VinaDbUtil.AddParameter(cmd, "@EndDate", endDate);
        VinaDbUtil.AddParameter(cmd, "@ComplianceStatus", "Compliant");
        VinaDbUtil.AddParameter(cmd, "@FilingStatus", "Submitted");
        VinaDbUtil.AddParameter(cmd, "@Notes", notes);
        VinaDbUtil.AddParameter(cmd, "@CreatedAtUtc", nowIso);
        VinaDbUtil.AddParameter(cmd, "@AuditJson", JsonSerializer.Serialize(trail, JsonOpts));

        var newId = Convert.ToInt64(await cmd.ExecuteScalarAsync(ct));
        var created = new PromoSctDossierDto(
            Id: newId,
            DossierCode: dossierCode,
            CampaignCode: req.CampaignCode.Trim(),
            ProgramName: req.ProgramName.Trim(),
            FilingType: filingType,
            DecreeRef: "NĐ 81/2018 & NĐ 128/2024/NĐ-CP",
            AuthorityName: authority,
            ProvinceScope: provinceScope,
            IsConcentratedPromo: req.IsConcentratedPromo,
            DiscountPercent: req.DiscountPercent,
            MaxAllowedPercent: maxAllowed,
            TotalPromoValue: req.TotalPromoValue,
            StartDate: startDate,
            EndDate: endDate,
            ComplianceStatus: "Compliant",
            FilingStatus: "Submitted",
            Notes: notes,
            CreatedAtUtc: nowIso,
            AuditTrail: trail);

        return (created, audit, null, null, maxAllowed);
    }

    private static async Task<List<PromoFraudAlertDto>> ReadAllAlertsAsync(DbConnection conn, DbTransaction? tx, CancellationToken ct)
    {
        var list = new List<PromoFraudAlertDto>();
        await using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = "SELECT Id, AlertCode, RuleType, RuleLabel, CampaignCode, VoucherCode, Phone, NationalIdMasked, DeviceFingerprint, IpAddress, HitCountPerHour, RiskScore, EstimatedLoss, Status, BlockReason, BlockedBy, BlockedAtUtc, DetectedAtUtc, AuditJson FROM PromoFraudAlerts ORDER BY RiskScore DESC, Id DESC;";
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) list.Add(MapAlert(r));
        return list;
    }

    private static async Task<PromoFraudAlertDto?> ReadAlertByIdAsync(DbConnection conn, DbTransaction? tx, long id, CancellationToken ct)
    {
        await using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = "SELECT Id, AlertCode, RuleType, RuleLabel, CampaignCode, VoucherCode, Phone, NationalIdMasked, DeviceFingerprint, IpAddress, HitCountPerHour, RiskScore, EstimatedLoss, Status, BlockReason, BlockedBy, BlockedAtUtc, DetectedAtUtc, AuditJson FROM PromoFraudAlerts WHERE Id = @Id;";
        VinaDbUtil.AddParameter(cmd, "@Id", id);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        return await r.ReadAsync(ct) ? MapAlert(r) : null;
    }

    private static async Task<List<PromoSctDossierDto>> ReadAllDossiersAsync(DbConnection conn, DbTransaction? tx, CancellationToken ct)
    {
        var list = new List<PromoSctDossierDto>();
        await using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = "SELECT Id, DossierCode, CampaignCode, ProgramName, FilingType, DecreeRef, AuthorityName, ProvinceScope, IsConcentratedPromo, DiscountPercent, MaxAllowedPercent, TotalPromoValue, StartDate, EndDate, ComplianceStatus, FilingStatus, Notes, CreatedAtUtc, AuditJson FROM PromoSctDossiers ORDER BY Id DESC;";
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) list.Add(MapDossier(r));
        return list;
    }

    private static PromoFraudAlertDto MapAlert(DbDataReader r) => new(
        Id: Convert.ToInt64(r.GetValue(0)),
        AlertCode: r.GetString(1),
        RuleType: r.GetString(2),
        RuleLabel: r.GetString(3),
        CampaignCode: r.GetString(4),
        VoucherCode: r.GetString(5),
        Phone: r.GetString(6),
        NationalIdMasked: r.GetString(7),
        DeviceFingerprint: r.GetString(8),
        IpAddress: r.GetString(9),
        HitCountPerHour: Convert.ToInt32(r.GetValue(10)),
        RiskScore: Convert.ToInt32(r.GetValue(11)),
        EstimatedLoss: Convert.ToDecimal(r.GetValue(12)),
        Status: r.GetString(13),
        BlockReason: r.IsDBNull(14) ? null : r.GetString(14),
        BlockedBy: r.IsDBNull(15) ? null : r.GetString(15),
        BlockedAtUtc: r.IsDBNull(16) ? null : r.GetString(16),
        DetectedAtUtc: r.GetString(17),
        AuditTrail: ParseAudit(r.IsDBNull(18) ? "[]" : r.GetString(18)));

    private static PromoSctDossierDto MapDossier(DbDataReader r) => new(
        Id: Convert.ToInt64(r.GetValue(0)),
        DossierCode: r.GetString(1),
        CampaignCode: r.GetString(2),
        ProgramName: r.GetString(3),
        FilingType: r.GetString(4),
        DecreeRef: r.GetString(5),
        AuthorityName: r.GetString(6),
        ProvinceScope: r.GetString(7),
        IsConcentratedPromo: Convert.ToInt32(r.GetValue(8)) != 0,
        DiscountPercent: Convert.ToDecimal(r.GetValue(9)),
        MaxAllowedPercent: Convert.ToDecimal(r.GetValue(10)),
        TotalPromoValue: Convert.ToDecimal(r.GetValue(11)),
        StartDate: r.GetString(12),
        EndDate: r.GetString(13),
        ComplianceStatus: r.GetString(14),
        FilingStatus: r.GetString(15),
        Notes: r.IsDBNull(16) ? "" : r.GetString(16),
        CreatedAtUtc: r.GetString(17),
        AuditTrail: ParseAudit(r.IsDBNull(18) ? "[]" : r.GetString(18)));

    private static List<PromoAuditEntry> ParseAudit(string raw)
    {
        try { return JsonSerializer.Deserialize<List<PromoAuditEntry>>(raw, JsonOpts) ?? []; }
        catch { return []; }
    }

    private static async Task ExecNonQueryAsync(DbConnection conn, string sql, CancellationToken ct)
    {
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        await cmd.ExecuteNonQueryAsync(ct);
    }

    private static async Task<long> ExecScalarLongAsync(DbConnection conn, string sql, CancellationToken ct)
    {
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        var val = await cmd.ExecuteScalarAsync(ct);
        return val is null || val is DBNull ? 0L : Convert.ToInt64(val);
    }
}

public static class AntiFraudNd81Endpoints
{
    public static IEndpointRouteBuilder MapAntiFraudNd81Endpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/antifraud-nd81").AddEndpointFilter(MiniPromo.Services.SessionTenant.HomeOnly)
            .WithTags("Anti-Fraud Voucher Guard & NĐ 81/128")
            .RequireAuthorization();

        group.MapGet("/summary", async (AntiFraudNd81Store store, CancellationToken ct) =>
            Results.Ok(await store.GetSummaryAsync(ct)));

        group.MapGet("/alerts", async (
            AntiFraudNd81Store store,
            string? q,
            string? status,
            string? ruleType,
            int? minRisk,
            int? page,
            int? pageSize,
            CancellationToken ct) =>
            Results.Ok(await store.ListAlertsAsync(q, status, ruleType, minRisk, page ?? 1, pageSize ?? 25, ct)));

        group.MapPost("/alerts/{id:long}/block-device", async (
            long id,
            BlockDeviceRequest? body,
            HttpContext http,
            AntiFraudNd81Store store,
            CancellationToken ct) =>
        {
            var (actor, role) = ResolveActor(http);
            var (item, audit) = await store.BlockDeviceAsync(id, body, actor, role, ct);
            if (item is null)
                return Results.NotFound(new { id, error = "Không tìm thấy cảnh báo gian lận voucher." });

            return Results.Ok(new
            {
                item,
                blockedFingerprint = item.DeviceFingerprint,
                blockedPhone = item.Phone,
                auditEntry = audit,
                message = $"Đã chặn thiết bị {item.DeviceFingerprint} & SĐT {item.Phone} ({item.AlertCode})."
            });
        });

        group.MapPost("/alerts/batch-block", async (
            BatchBlockRequest body,
            HttpContext http,
            AntiFraudNd81Store store,
            CancellationToken ct) =>
        {
            if (body?.Ids is null || body.Ids.Count == 0)
                return Results.BadRequest(new { error = "Cần chọn ít nhất 1 cảnh báo để chặn hàng loạt." });

            var (actor, role) = ResolveActor(http);
            var (blockedCount, skippedCount, items, audits) = await store.BatchBlockAsync(body, actor, role, ct);
            return Results.Ok(new
            {
                blockedCount,
                skippedCount,
                items,
                auditEntries = audits,
                message = $"Đã chặn thành công {blockedCount} thiết bị/SĐT gian lận."
            });
        });

        group.MapGet("/dossiers", async (
            AntiFraudNd81Store store,
            string? q,
            string? filingStatus,
            string? filingType,
            bool? concentratedOnly,
            int? page,
            int? pageSize,
            CancellationToken ct) =>
            Results.Ok(await store.ListDossiersAsync(q, filingStatus, filingType, concentratedOnly, page ?? 1, pageSize ?? 25, ct)));

        group.MapPost("/dossiers", async (
            CreateSctDossierRequest body,
            HttpContext http,
            AntiFraudNd81Store store,
            CancellationToken ct) =>
        {
            var (actor, role) = ResolveActor(http);
            var (item, audit, errCode, errMsg, maxAllowed) = await store.CreateDossierAsync(body, actor, role, ct);
            if (!string.IsNullOrWhiteSpace(errCode) || item is null)
            {
                return Results.BadRequest(new
                {
                    error = errMsg,
                    errorCode = errCode,
                    maxAllowedPercent = maxAllowed,
                    requestedPercent = body.DiscountPercent,
                    isConcentratedPromo = body.IsConcentratedPromo
                });
            }

            return Results.Created($"/api/v1/antifraud-nd81/dossiers/{item.Id}", new
            {
                item,
                auditEntry = audit,
                message = $"Đã kiểm định NĐ 81/128 (<= {maxAllowed}%) và tạo hồ sơ {item.DossierCode}."
            });
        });

        return app;
    }

    private static (string Actor, string Role) ResolveActor(HttpContext http)
    {
        var actor = http.User.Identity?.Name
            ?? http.User.FindFirstValue("name")
            ?? http.User.FindFirstValue("email")
            ?? http.User.FindFirstValue("sub")
            ?? "Trade Marketing";
        var roles = http.User.FindAll("role").Select(c => c.Value)
            .Concat(http.User.FindAll(ClaimTypes.Role).Select(c => c.Value))
            .Distinct()
            .ToArray();
        return (actor, roles.Length > 0 ? string.Join(", ", roles) : "Trade Marketing");
    }
}
