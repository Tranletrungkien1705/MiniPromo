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
    public decimal BudgetReserved { get; set; } = 0;     // Ngân sách đang tạm giữ
    public decimal BudgetUsed { get; set; } = 0;         // Ngân sách đã tiêu thụ thực tế (Giải + Voucher)
    public decimal BudgetRefunded { get; set; } = 0;     // Ngân sách hoàn lại do hủy đơn/hết TTL
    public decimal EstimatedGmv { get; set; } = 0;       // GMV gia tăng phục vụ BI ROI
    public string StackingGroup { get; set; } = "DEFAULT";
    public int Priority { get; set; } = 100;
    public string? TradeDeptNotificationNo { get; set; } // Số thông báo / đăng ký Sở Công Thương (NĐ 81)
    public bool IsConcentratedPromo { get; set; }        // Chương trình KM tập trung được giảm > 50% (NĐ 128/2024)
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

public class PromotionRule : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public int CampaignId { get; set; }
    public string RuleCode { get; set; } = "";
    public string RuleName { get; set; } = "";
    public string TriggerType { get; set; } = "CartTotal"; // CartTotal | ProductQty | CustomerTier | Channel
    public decimal MinOrderAmount { get; set; }
    public int MinQty { get; set; } = 1;
    public string? TargetTier { get; set; }
    public VoucherDiscountType DiscountType { get; set; } = VoucherDiscountType.Percent;
    public decimal DiscountValue { get; set; }
    public decimal DiscountPercent { get; set; }
    public decimal MaxDiscountAmount { get; set; }
    public string StackingGroup { get; set; } = "CART_RULE";
    public string StackingPolicy { get; set; } = "Stackable"; // Stackable | Exclusive
    public int Priority { get; set; } = 100;
    public bool IsConcentratedPromo { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class StackingMatrix : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public string MatrixCode { get; set; } = "";
    public string PrimaryGroup { get; set; } = "VOUCHER";
    public string SecondaryGroup { get; set; } = "FLASH_SALE";
    public string Compatibility { get; set; } = "Blocked"; // Allowed | Blocked | ExclusiveBestWins
    public string Reason { get; set; } = "";
    public bool IsActive { get; set; } = true;
}

public class FlashSaleSlot : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public int CampaignId { get; set; }
    public string SlotCode { get; set; } = "";
    public string SlotName { get; set; } = "";
    public DateTime StartAt { get; set; } = DateTime.UtcNow.AddHours(-1);
    public DateTime EndAt { get; set; } = DateTime.UtcNow.AddHours(12);
    public int MaxOrderQtyPerUser { get; set; } = 2;
    public string Status { get; set; } = "Active"; // Scheduled | Active | Ended | Cancelled
    public List<FlashSaleItem> Items { get; set; } = new();
}

public class FlashSaleItem : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public int SlotId { get; set; }
    [System.Text.Json.Serialization.JsonIgnore] public FlashSaleSlot? Slot { get; set; }
    public string SkuCode { get; set; } = "";
    public string SkuName { get; set; } = "";
    public decimal OriginalPrice { get; set; }
    public decimal FlashPrice { get; set; }
    public int AllocatedQuota { get; set; }
    public int SoldQty { get; set; }
    public int ReservedQty { get; set; }
    public int RemainingQty => Math.Max(0, AllocatedQuota - SoldQty - ReservedQty);
}

public class StockReservation : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public string ReservationId { get; set; } = "";
    public int SlotId { get; set; }
    public int ItemId { get; set; }
    public string SkuCode { get; set; } = "";
    public string CustomerPhone { get; set; } = "";
    public int Qty { get; set; } = 1;
    public string? VoucherCode { get; set; }
    public decimal DiscountApplied { get; set; }
    public string Status { get; set; } = "Locked"; // Locked | Committed | Released | Expired
    public string? OrderRef { get; set; }
    public DateTime ExpiresAt { get; set; } = DateTime.UtcNow.AddMinutes(15);
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class Bundle : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public int CampaignId { get; set; }
    public string BundleCode { get; set; } = "";
    public string BundleName { get; set; } = "";
    public decimal RegularPriceTotal { get; set; }
    public decimal BundlePrice { get; set; }
    public string SkuSummary { get; set; } = "";
    public int StockQty { get; set; } = 50;
    public int SoldQty { get; set; }
    public bool IsActive { get; set; } = true;
}

public class SerialBatch : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public int CampaignId { get; set; }
    public string BatchCode { get; set; } = "";
    public string BatchName { get; set; } = "";
    public string Prefix { get; set; } = "SER";
    public string Channel { get; set; } = "Tem cào QR";
    public int TotalCount { get; set; }
    public int IssuedCount { get; set; }
    public int ScannedCount { get; set; }
    public string Status { get; set; } = "Active";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class SerialCode : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public int BatchId { get; set; }
    public int CampaignId { get; set; }
    public string SerialNumber { get; set; } = "";
    public string Status { get; set; } = "Generated"; // Generated | Issued | Scanned | Voided
    public string? IssuedToPhone { get; set; }
    public DateTime? IssuedAt { get; set; }
    public DateTime? ScannedAt { get; set; }
}

public class BudgetLedger : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public int CampaignId { get; set; }
    public string CampaignCode { get; set; } = "";
    public string EntryType { get; set; } = "Commit"; // Reserve | Commit | Refund | FreezeAlert
    public string RefCode { get; set; } = "";
    public decimal Amount { get; set; }
    public decimal BalanceAfter { get; set; }
    public string Note { get; set; } = "";
    public string CreatedBy { get; set; } = "system";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class TradeDeptFiling : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public int CampaignId { get; set; }
    public string CampaignCode { get; set; } = "";
    public string FilingNo { get; set; } = "";
    public string AuthorityName { get; set; } = "Sở Công Thương TP.HCM";
    public string PromoForm { get; set; } = "Quay số may mắn (>= 100 triệu đ)";
    public DateTime RegisteredAt { get; set; } = DateTime.UtcNow;
    public decimal TotalPrizeValue { get; set; }
    public decimal MaxDiscountPctApplied { get; set; } = 30m;
    public bool IsConcentratedProgram { get; set; }
    public decimal UnclaimedPrizeValue { get; set; }
    public decimal StateDutyPayable50Pct { get; set; }
    public string FilingStatus { get; set; } = "ApprovedGov"; // Draft | Submitted | ApprovedGov | Settled
    public DateTime ResultReportDueAt { get; set; } = DateTime.UtcNow.AddDays(45);
    public string? Notes { get; set; }
}

public class ClaimFulfillment : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public int EntryId { get; set; }
    public int CampaignId { get; set; }
    public string CampaignCode { get; set; } = "";
    public string CustomerName { get; set; } = "";
    public string Phone { get; set; } = "";
    public string IdCardNo { get; set; } = "";
    public string TaxCode { get; set; } = "";
    public string PrizeName { get; set; } = "";
    public decimal PrizeValue { get; set; }
    public decimal PitTaxAmount { get; set; } // 10% thuế TNCN phần vượt 10,000,000đ
    public decimal NetPrizeValue { get; set; }
    public string DeliveryStatus { get; set; } = "PendingDocs"; // PendingDocs | TaxWithheld | Delivered | StateForfeited
    public string? TrackingCode { get; set; }
    public DateTime? DeliveredAt { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class RoutingForm : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public string FormCode { get; set; } = "";
    public string FormName { get; set; } = "";
    public int CampaignId { get; set; }
    public string CampaignCode { get; set; } = "";
    public string? Description { get; set; }
    public string Channel { get; set; } = "Omnichannel";
    public string FieldsJson { get; set; } = "[]";
    public string RulesJson { get; set; } = "[]";
    public int? DefaultPolicyId { get; set; }
    public int SubmissionCount { get; set; }
    public int QualifiedCount { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

public class AssignmentPolicy : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public string PolicyCode { get; set; } = "";
    public string PolicyName { get; set; } = "";
    public int? CampaignId { get; set; }
    public string Channel { get; set; } = "Omnichannel";
    public string Strategy { get; set; } = "WeightedRoundRobin";
    public int RoundRobinCursor { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public List<AgentAssignmentPoolMember> Members { get; set; } = new();
}

public class AgentAssignmentPoolMember : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public int PolicyId { get; set; }
    public AssignmentPolicy? Policy { get; set; }
    public string AgentCode { get; set; } = "";
    public string AgentName { get; set; } = "";
    public string? AgentEmail { get; set; }
    public string TeamName { get; set; } = "Sales Promo";
    public int Weight { get; set; } = 1;
    public int CurrentWeight { get; set; }
    public int MaxDailyCapacity { get; set; } = 50;
    public int AssignedToday { get; set; }
    public int TotalAssigned { get; set; }
    public bool IsAvailable { get; set; } = true;
    public DateTime? LastAssignedAt { get; set; }
}

public class PromoBookingAssignment : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public string BookingCode { get; set; } = "";
    public int CampaignId { get; set; }
    public string CampaignCode { get; set; } = "";
    public int? RoutingFormId { get; set; }
    public int? PolicyId { get; set; }
    public int? AssignedMemberId { get; set; }
    public string? AssignedAgentCode { get; set; }
    public string? AssignedAgentName { get; set; }
    public string CustomerName { get; set; } = "";
    public string CustomerPhone { get; set; } = "";
    public string CustomerTier { get; set; } = "Standard";
    public decimal EstimatedOrderValue { get; set; }
    public string? VoucherCode { get; set; }
    public DateTime ScheduledAt { get; set; } = DateTime.UtcNow.AddDays(1);
    public string Status { get; set; } = "Assigned"; // Assigned | Redeemed | NoShow | Reengaged | Recovered | Disqualified
    public int QualificationScore { get; set; }
    public string AnswersJson { get; set; } = "{}";
    public string? NoShowReason { get; set; }
    public DateTime? NoShowMarkedAt { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

public class NoShowRecoveryLog : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public int CampaignId { get; set; }
    public string CampaignCode { get; set; } = "";
    public int? BookingId { get; set; }
    public int? VoucherId { get; set; }
    public string? VoucherCode { get; set; }
    public string CustomerName { get; set; } = "";
    public string CustomerPhone { get; set; } = "";
    public string? AssignedAgentCode { get; set; }
    public string TriggerReason { get; set; } = "UnredeemedNoShow"; // ExpiredVoucher | UnredeemedNoShow | BookingNoShow
    public int SequenceStep { get; set; } = 1; // 1 = Nhắc hạn Zalo OA, 2 = Tặng mã gia hạn/bù 10%, 3 = Sales gọi lại
    public string Channel { get; set; } = "Zalo OA";
    public string? RecoveryVoucherCode { get; set; }
    public string Status { get; set; } = "Queued"; // Queued | Sent | Converted | Cancelled
    public string MessagePreview { get; set; } = "";
    public DateTime ScheduledSendAt { get; set; } = DateTime.UtcNow;
    public DateTime? SentAt { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
