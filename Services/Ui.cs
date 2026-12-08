using MiniPromo.Models;

namespace MiniPromo.Services;

public static class Ui
{
    public static string Money(decimal v) => v.ToString("N0") + "đ";

    public static (string text, string css) Camp(CampaignStatus s) => s switch
    {
        CampaignStatus.Draft => ("Nháp (Draft)", "secondary"),
        CampaignStatus.PendingApproval => ("Chờ duyệt", "warning"),
        CampaignStatus.Running => ("Đang chạy (Live)", "success"),
        CampaignStatus.Paused => ("Tạm dừng (Paused)", "warning"),
        CampaignStatus.Exhausted => ("Hết ngân sách", "danger"),
        CampaignStatus.Ended => ("Kết thúc", "dark"),
        _ => (s.ToString(), "secondary")
    };

    public static (string text, string css) Approval(ApprovalStatus s) => s switch
    {
        ApprovalStatus.None => ("Chưa trình", "secondary"),
        ApprovalStatus.Pending => ("Chờ phê duyệt", "warning"),
        ApprovalStatus.Approved => ("Đã phê duyệt", "success"),
        ApprovalStatus.Rejected => ("Từ chối", "danger"),
        _ => (s.ToString(), "secondary")
    };

    public static (string text, string css) Claim(ClaimStatus s) => s switch
    {
        ClaimStatus.Pending => ("Chờ trao", "warning"),
        ClaimStatus.Claimed => ("Đã trao", "success"),
        _ => ("—", "light")
    };

    public static (string text, string css) Voucher(VoucherStatus s) => s switch
    {
        VoucherStatus.Unused => ("Chưa dùng", "info"),
        VoucherStatus.Redeemed => ("Đã sử dụng", "success"),
        VoucherStatus.Expired => ("Hết hạn", "secondary"),
        VoucherStatus.Voided => ("Đã thu hồi", "danger"),
        _ => (s.ToString(), "secondary")
    };

    public static string FraudType(AntiFraudRuleType t) => t switch
    {
        AntiFraudRuleType.MaxPlaysPerPhone => "Giới hạn lượt quay / SĐT",
        AntiFraudRuleType.MaxPlaysPerDevice => "Giới hạn lượt quay / Thiết bị",
        AntiFraudRuleType.MaxRedemptionsPerPhone => "Giới hạn đổi Voucher / SĐT",
        AntiFraudRuleType.DailyCooldown => "Kiểm soát tần suất (Cooldown)",
        _ => t.ToString()
    };
}
