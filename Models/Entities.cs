namespace MiniPromo.Models;

public interface IOrgOwned { Guid OrgId { get; set; } }

public enum CampaignStatus
{
    Draft = 0,
    Running = 1,
    Ended = 2,
    PendingApproval = 3,
    Paused = 4,
    Exhausted = 5
}

public enum ApprovalStatus { None = 0, Pending = 1, Approved = 2, Rejected = 3 }
public enum PlayResult { Lose = 0, Win = 1 }
public enum ClaimStatus { None = 0, Pending = 1, Claimed = 2 }
public enum VoucherStatus { Unused = 0, Redeemed = 1, Expired = 2, Voided = 3 }
public enum VoucherDiscountType { FixedAmount = 0, Percent = 1 }
public enum AntiFraudRuleType { MaxPlaysPerPhone = 0, MaxPlaysPerDevice = 1, MaxRedemptionsPerPhone = 2, DailyCooldown = 3 }
public enum AntiFraudAction { Block = 0, Warn = 1 }

public class Org
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string? TaxCode { get; set; }
    public string? ChannelScope { get; set; }
    public string ApiKey { get; set; } = "";
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class Campaign : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public string Code { get; set; } = "";               // Mã công khai để người dùng tham gia
    public string Name { get; set; } = "";
    public string? Description { get; set; }
    public string Channel { get; set; } = "Omnichannel";
    public DateTime FromDate { get; set; } = DateTime.Today;
    public DateTime ToDate { get; set; } = DateTime.Today.AddMonths(1);
    public CampaignStatus Status { get; set; } = CampaignStatus.Draft;
    public ApprovalStatus ApprovalStatus { get; set; } = ApprovalStatus.None;
    public string? SubmittedBy { get; set; }
    public DateTime? SubmittedAt { get; set; }
    public string? ApprovedBy { get; set; }
    public DateTime? ApprovedAt { get; set; }
    public string? RejectReason { get; set; }
    public string? PauseReason { get; set; }
    public int LoseWeight { get; set; } = 100;           // Trọng số "không trúng" trong vòng quay
    public decimal BudgetCap { get; set; } = 0;          // Trần ngân sách giải thưởng (0 = không giới hạn)
    public decimal BudgetUsed { get; set; } = 0;         // Ngân sách đã tiêu thụ thực tế (Giải + Voucher)
    public decimal EstimatedGmv { get; set; } = 0;       // GMV gia tăng phục vụ BI ROI
    public string StackingGroup { get; set; } = "DEFAULT";
    public int Priority { get; set; } = 100;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public List<Prize> Prizes { get; set; } = new();

    public bool IsLiveNow => Status == CampaignStatus.Running && DateTime.Today >= FromDate.Date && DateTime.Today <= ToDate.Date;
}

public class Prize : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public int CampaignId { get; set; }
    public Campaign? Campaign { get; set; }
    public string Name { get; set; } = "";
    public string Tier { get; set; } = "";               // Hạng giải (Nhất/Nhì/Ba...)
    public decimal Value { get; set; }                   // Giá trị giải (đ)
    public int Quantity { get; set; }                    // Tổng số suất
    public int Awarded { get; set; }                     // Đã phát
    public int Weight { get; set; } = 1;                 // Trọng số xác suất khi còn suất
    public int? DailyMaxQuota { get; set; }
    public string? ColorHex { get; set; }
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    public int Remaining => Math.Max(0, Quantity - Awarded);
}

public class Entry : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public int CampaignId { get; set; }
    public Campaign? Campaign { get; set; }
    public string Code { get; set; } = "";               // Mã tem/QR người dùng nhập (1 mã chơi 1 lần)
    public string? CustomerName { get; set; }
    public string? Phone { get; set; }
    public string? DeviceFingerprint { get; set; }
    public string? IpAddress { get; set; }
    public string? Channel { get; set; }
    public PlayResult Result { get; set; }
    public int? PrizeId { get; set; }
    public Prize? Prize { get; set; }
    public string? PrizeName { get; set; }               // Snapshot tên giải lúc trúng
    public ClaimStatus Claim { get; set; } = ClaimStatus.None;
    public string? ClaimNotes { get; set; }
    public DateTime? ClaimedAt { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class VoucherBatch : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public int CampaignId { get; set; }
    public Campaign? Campaign { get; set; }
    public string BatchCode { get; set; } = "";
    public string BatchName { get; set; } = "";
    public string Prefix { get; set; } = "";
    public VoucherDiscountType DiscountType { get; set; } = VoucherDiscountType.FixedAmount;
    public decimal DiscountValue { get; set; }
    public decimal DiscountPercent { get; set; }
    public decimal MaxDiscountAmount { get; set; }
    public decimal MinOrderAmount { get; set; }
    public bool IsStackable { get; set; }
    public string StackingGroup { get; set; } = "VOUCHER";
    public int TotalGenerated { get; set; }
    public DateTime ExpiresAt { get; set; } = DateTime.Today.AddMonths(1);
    public string? CreatedBy { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class Voucher : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public int CampaignId { get; set; }
    public Campaign? Campaign { get; set; }
    public int? BatchId { get; set; }
    public VoucherBatch? Batch { get; set; }
    public string Code { get; set; } = "";
    public VoucherDiscountType DiscountType { get; set; } = VoucherDiscountType.FixedAmount;
    public decimal DiscountValue { get; set; }
    public decimal DiscountPercent { get; set; }
    public decimal MaxDiscountAmount { get; set; }
    public decimal MinOrderAmount { get; set; }
    public bool IsStackable { get; set; }
    public string StackingGroup { get; set; } = "VOUCHER";
    public VoucherStatus Status { get; set; } = VoucherStatus.Unused;
    public string? RedeemedBy { get; set; }
    public string? RedeemedPhone { get; set; }
    public DateTime? RedeemedAt { get; set; }
    public string? RedeemedOrderRef { get; set; }
    public decimal? RedeemedOrderAmount { get; set; }
    public decimal? ActualDiscountApplied { get; set; }
    public string? VoidReason { get; set; }
    public DateTime ExpiresAt { get; set; } = DateTime.Today.AddMonths(1);
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class AntiFraudRule : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public string RuleCode { get; set; } = "";
    public string RuleName { get; set; } = "";
    public AntiFraudRuleType RuleType { get; set; }
    public int MaxThreshold { get; set; } = 5;
    public int WindowHours { get; set; } = 24;
    public AntiFraudAction Action { get; set; } = AntiFraudAction.Block;
    public bool IsActive { get; set; } = true;
    public string? Description { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

public class BlockedEntry : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public int? CampaignId { get; set; }
    public string? CampaignCode { get; set; }
    public string? EntryCode { get; set; }
    public string? Phone { get; set; }
    public string? DeviceFingerprint { get; set; }
    public string? IpAddress { get; set; }
    public string RuleCode { get; set; } = "";
    public string RuleName { get; set; } = "";
    public string ActionTaken { get; set; } = "Blocked";
    public string Reason { get; set; } = "";
    public decimal EstimatedSavedValue { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
