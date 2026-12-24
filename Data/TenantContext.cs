namespace MiniPromo.Data;
public interface ITenantContext { Guid OrgId { get; set; } }
public sealed class TenantContext : ITenantContext
{
    public static readonly Guid DefaultOrgId = new("aaaaaaaa-0000-4000-8000-000000000001");
    public const string DefaultApiKey = "demo-promo";
    /// <summary>Khóa mẫu nằm trong mã nguồn nên ai cũng biết, không dùng làm đăng nhập trên máy chủ thật.</summary>
    public static bool IsSampleKey(string? key) => key is DefaultApiKey or "promo-north-2026";
    public const string CookieName = "org_key";
    public Guid OrgId { get; set; } = DefaultOrgId;
}
