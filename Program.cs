using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using MiniPromo.Data;
using MiniPromo.Endpoints;
using MiniPromo.Models;
using MiniPromo.Services;
using Serilog;
using VinaCore.Core;
using VinaCore.Core.Auth;
using VinaCore.Core.Copilot;

JwtSecurityTokenHandler.DefaultMapInboundClaims = false;
LowMemPdfWriter.EnsureFontResolver();
AppContext.SetSwitch("Npgsql.EnableLegacyTimestampBehavior", true);
FleetObs.ConfigureLogger("minipromo");

var builder = WebApplication.CreateBuilder(args);
builder.Host.UseSerilog();
builder.WebHost.UseUrls($"http://0.0.0.0:{Environment.GetEnvironmentVariable("PORT") ?? "8080"}");

static string ResolveConn(IConfiguration cfg) =>
    Environment.GetEnvironmentVariable("CONNECTION_STRING")
    ?? cfg.GetConnectionString("DefaultConnection") ?? "Data Source=minipromo.db";

builder.Services.AddDbContext<AppDbContext>((sp, o) =>
{
    var conn = ResolveConn(sp.GetRequiredService<IConfiguration>());
    if (DbUtil.IsPostgres(conn)) o.UseNpgsql(DbUtil.ToNpgsql(conn));
    else o.UseSqlite(conn);
});
builder.Services.AddScoped<ITenantContext, TenantContext>();
builder.Services.AddScoped<IPromoService, PromoService>();
builder.Services.AddScoped<IPromoExportService, PromoExportService>();
builder.Services.AddScoped<IRoutingRecoveryService, RoutingRecoveryService>();
builder.Services.AddSingleton<StartupSeedState>();
builder.Services.AddSingleton<AntiFraudNd81Store>();
builder.Services.AddHttpClient();
var ssoAuthority = Environment.GetEnvironmentVariable("SSO_AUTHORITY") ?? "https://minisso-pw2f.onrender.com";
var ssoClientSecret = Environment.GetEnvironmentVariable("SSO_CLIENT_SECRET") ?? string.Empty;
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(o =>
{
    o.Authority = ssoAuthority;
    o.RequireHttpsMetadata = ssoAuthority.StartsWith("https");
    o.TokenValidationParameters = new TokenValidationParameters
    {
        ValidateIssuer = true,
        ValidIssuer = ssoAuthority,
        ValidateAudience = false,
        ValidateLifetime = true,
        NameClaimType = "name",
        RoleClaimType = "role"
    };
    o.Events = new JwtBearerEvents
    {
        OnMessageReceived = ctx =>
        {
            if (string.IsNullOrEmpty(ctx.Token) && ctx.Request.Cookies.TryGetValue("vc_access_token", out var cookieToken))
                ctx.Token = cookieToken;
            return Task.CompletedTask;
        }
    };
});
static bool IsAnonymousAllowedPath(PathString p)
{
    if (!p.StartsWithSegments("/api")) return true; // static, SPA fallback, /health, /healthz, SSO pages
    return p.StartsWithSegments("/api/auth")
        || p.StartsWithSegments("/api/v1/auth")
        || p.StartsWithSegments("/api/v1/consent")
        || p.StartsWithSegments("/api/v1/copilot")
        || p.StartsWithSegments("/api/play")
        || p.StartsWithSegments("/api/v1/play")
        || p.StartsWithSegments("/api/v1/campaigns/by-code")
        || p.StartsWithSegments("/api/v1/public");
}
static HttpContext? ResolveHttp(object? resource) => resource switch
{
    HttpContext h => h,
    Microsoft.AspNetCore.Mvc.Filters.FilterContext f => f.HttpContext,
    _ => null
};
var authPolicy = new Microsoft.AspNetCore.Authorization.AuthorizationPolicyBuilder()
    .RequireAssertion(ac =>
    {
        if (ac.User.Identity?.IsAuthenticated == true) return true;
        var http = ResolveHttp(ac.Resource);
        return http != null && IsAnonymousAllowedPath(http.Request.Path);
    })
    .Build();
builder.Services.AddAuthorization(o => o.FallbackPolicy = authPolicy);
// Kèm cookie thì chỉ nhận đúng địa chỉ của app. App khác chỉ mở liên kết sang đây, không gọi API từ trình duyệt.
string[] corsHosts = ["minipromo.onrender.com", "vinacore-minipromo.vercel.app"];
var corsLocal = !builder.Environment.IsProduction();
builder.Services.AddCors(o => o.AddDefaultPolicy(p => p
    .SetIsOriginAllowed(origin => Uri.TryCreate(origin, UriKind.Absolute, out var u)
        && ((corsLocal && u.IsLoopback) || (u.Scheme == Uri.UriSchemeHttps && u.IsDefaultPort && corsHosts.Contains(u.Host))))
    .AllowAnyHeader().AllowAnyMethod().AllowCredentials()));
builder.Services.Configure<ForwardedHeadersOptions>(o =>
{
    o.ForwardedHeaders = ForwardedHeaders.XForwardedProto | ForwardedHeaders.XForwardedHost;
    o.KnownNetworks.Clear();
    o.KnownProxies.Clear();
});
builder.Services.AddFleetObs();
builder.Services.AddControllers(o => o.Filters.Add(new Microsoft.AspNetCore.Mvc.Authorization.AuthorizeFilter(authPolicy)));
builder.Services.AddVinaCorePlatform(opts =>
{
    opts.ConnectionString = ResolveConn(builder.Configuration);
    opts.SystemCode = "MiniPromo";
    opts.Persona = new VinaCopilotPersona(
        BotName: "PromoCopilot",
        SystemCode: "MiniPromo",
        RoleTitle: "Trade Marketing · Brand Mgr · Admin",
        WelcomeMessage: "Xin chào! Tôi là PromoCopilot — hỗ trợ đánh giá xếp chồng giỏ hàng NĐ 81, theo dõi tiêu thụ ngân sách (Budget Burn), hồ sơ Sở Công Thương và tạo chiến dịch nháp (qua Thẻ Xác Nhận).",
        SuggestedPrompts:
        [
            "Đánh giá xếp chồng giỏ hàng 2.000.000đ hạng VIP theo NĐ 81",
            "Kiểm tra tiến độ tiêu thụ ngân sách các chiến dịch hiện tại",
            "Danh sách hồ sơ Sở Công Thương NĐ 81/2018",
            "Tạo chiến dịch mới Flash Sale Cuối Tuần ngân sách 50 triệu trên TikTok Shop"
        ],
        SystemInstruction: "Luôn tuân thủ trần giảm giá 50% NĐ 81/2018, kiểm tra BudgetCap và dùng Thẻ Xác Nhận trước khi tạo chiến dịch vào DB.");
    opts.ResolveActor = http =>
    {
        if (http.User.Identity?.IsAuthenticated == true)
        {
            var act = VinaCopilotEndpoints.DefaultResolveActor(http, null);
            var tc = http.RequestServices.GetService<ITenantContext>();
            return string.IsNullOrWhiteSpace(act.TenantId) && tc != null
                ? act with { TenantId = tc.OrgId.ToString() }
                : act;
        }

        var authHeader = http.Request.Headers.Authorization.ToString();
        var apiKey = authHeader.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)
            ? authHeader["Bearer ".Length..].Trim()
            : http.Request.Headers["X-Api-Key"].FirstOrDefault();

        if (!string.IsNullOrWhiteSpace(apiKey) && !(TenantContext.IsSampleKey(apiKey) && http.RequestServices.GetRequiredService<IHostEnvironment>().IsProduction()))
        {
            using var scope = http.RequestServices.CreateScope();
            var ldb = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var org = ldb.Orgs.IgnoreQueryFilters().FirstOrDefault(o => o.ApiKey == apiKey && o.IsActive);
            if (org != null)
            {
                return new CopilotActorContext(
                    UserId: $"org-{org.Code.ToLowerInvariant()}",
                    Email: $"marketing@{org.Code.ToLowerInvariant()}.vn",
                    FullName: org.Name,
                    Roles: ["Trade Marketing", "Brand Mgr", "Admin"],
                    TenantId: org.Id.ToString(),
                    IpAddress: http.Connection.RemoteIpAddress?.ToString());
            }
        }

        return VinaCopilotEndpoints.DefaultResolveActor(http, null);
    };
});
builder.Services.AddSingleton<IVinaCopilotTool, EvaluateCartPromosTool>();
builder.Services.AddSingleton<IVinaCopilotTool, CheckBudgetBurnStatusTool>();
builder.Services.AddSingleton<IVinaCopilotTool, ListDecree81FilingsTool>();
builder.Services.AddSingleton<IVinaCopilotTool, CreatePromoCampaignDraftTool>();

var app = builder.Build();
var activeConn = ResolveConn(app.Configuration);
var usePostgres = DbUtil.IsPostgres(activeConn);
app.Services.GetRequiredService<VinaCoreOptions>().ConnectionString = activeConn;
app.UseForwardedHeaders();

var seedState = app.Services.GetRequiredService<StartupSeedState>();
if (usePostgres && !app.Environment.IsEnvironment("Testing"))
{
    app.Lifetime.ApplicationStarted.Register(() =>
    {
        _ = Task.Run(async () =>
        {
            for (var attempt = 1; attempt <= 3; attempt++)
            {
                try
                {
                    using var scope = app.Services.CreateScope();
                    await Seeder.SeedAsync(scope.ServiceProvider.GetRequiredService<AppDbContext>());
                    seedState.MarkReady();
                    Log.Information("MiniPromo PostgreSQL background seeding completed.");
                    break;
                }
                catch (Exception ex)
                {
                    Log.Warning(ex, "MiniPromo PostgreSQL seeding attempt {Attempt} failed.", attempt);
                    if (attempt < 3) await Task.Delay(3000);
                    else seedState.MarkFailed(ex);
                }
            }
        });
    });
}
else
{
    using var scope = app.Services.CreateScope();
    await Seeder.SeedAsync(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    seedState.MarkReady();
}

app.UseFleetObs();
FleetObs.ReportLicense(ssoAuthority, "minipromo");
app.UseCors();
app.UseAuthentication();
app.Use(MiniPromo.Services.CopilotGate.InvokeAsync);

app.Use(async (ctx, next) =>
{
    if (ctx.Request.Path.StartsWithSegments("/api") && !ctx.Request.Path.StartsWithSegments("/api/auth"))
        await seedState.WaitReadyAsync(ctx.RequestAborted);
    await next();
});

// X-Api-Key hợp lệ (header) khớp Org trong DB => principal đã xác thực + gán tenant.
// Cookie chỉ dùng để chọn tenant, KHÔNG cấp quyền truy cập.
app.Use(async (ctx, next) =>
{
    var headerKey = ctx.Request.Headers["X-Api-Key"].FirstOrDefault();
    if (app.Environment.IsProduction() && TenantContext.IsSampleKey(headerKey)) headerKey = null;
    var key = headerKey;
    if (string.IsNullOrWhiteSpace(key)) ctx.Request.Cookies.TryGetValue(TenantContext.CookieName, out key);
    if (app.Environment.IsProduction() && TenantContext.IsSampleKey(key) && !AccessRules.IsAdmin(ctx.User)) key = null;
    if (!string.IsNullOrWhiteSpace(key))
    {
        using var lookup = app.Services.CreateScope();
        var ldb = lookup.ServiceProvider.GetRequiredService<AppDbContext>();
        var org = await ldb.Orgs.FirstOrDefaultAsync(o => o.ApiKey == key && o.IsActive);
        if (org != null)
        {
            ctx.RequestServices.GetRequiredService<ITenantContext>().OrgId = org.Id;
            if (!string.IsNullOrWhiteSpace(headerKey) && ctx.User.Identity?.IsAuthenticated != true)
            {
                var id = new ClaimsIdentity(
                [
                    new Claim("sub", $"org-{org.Code.ToLowerInvariant()}"),
                    new Claim("name", org.Name ?? org.Code),
                    new Claim("tenant", org.Id.ToString())
                ], "ApiKey", "name", "role");
                ctx.User = new ClaimsPrincipal(id);
            }
        }
    }
    await next();
});

app.UseAuthorization();
app.Use(MiniPromo.Services.SessionTenant.InvokeAsync);

app.Use(async (ctx, next) =>
{
    try { await next(); }
    catch (DbUpdateException ex) when (!ctx.Response.HasStarted)
    {
        Log.Warning(ex, "Không ghi được dữ liệu {Path}", ctx.Request.Path);
        ctx.Response.StatusCode = StatusCodes.Status409Conflict;
        await ctx.Response.WriteAsJsonAsync(new { error = "Không lưu được: mã đã tồn tại hoặc thiếu dữ liệu bắt buộc." });
    }
});

// Đại lý, khách hàng và khách chỉ quay thưởng và xem chương trình: không xem số điện thoại, giấy tờ của người khác, không sửa cấu hình.
app.Use(async (ctx, next) =>
{
    var path = ctx.Request.Path;
    var write = !HttpMethods.IsGet(ctx.Request.Method) && !HttpMethods.IsHead(ctx.Request.Method) && !HttpMethods.IsOptions(ctx.Request.Method);
    string[] secret = ["/api/v1/entries", "/api/v1/claims", "/api/v1/anti-fraud", "/api/v1/antifraud-nd81", "/api/v1/bookings", "/api/v1/reengagements", "/api/v1/flash-sales", "/api/v1/serial-batches", "/api/v1/budget-ledgers", "/api/v1/export", "/api/v1/vouchers", "/api/v1/orgs"];
    string[] open = ["/api/auth", "/api/v1/auth", "/api/play", "/api/v1/play", "/api/v1/public", "/api/v1/cart", "/api/v1/consent", "/api/v1/copilot", "/api/v1/saved-views"];
    if (AccessRules.IsExternal(ctx.User) && path.StartsWithSegments("/api") && (secret.Any(p => path.StartsWithSegments(p)) || (write && !open.Any(p => path.StartsWithSegments(p)))))
    {
        ctx.Response.StatusCode = StatusCodes.Status403Forbidden;
        await ctx.Response.WriteAsJsonAsync(new { error = "Tài khoản của bạn chỉ được xem chương trình và quay thưởng." });
        return;
    }
    await next();
});

// Tạo, sửa, xóa, chuyển tổ chức và đổi khóa API chỉ dành cho quản trị viên.
app.Use(async (ctx, next) =>
{
    if (!HttpMethods.IsGet(ctx.Request.Method) && !HttpMethods.IsHead(ctx.Request.Method) && !HttpMethods.IsOptions(ctx.Request.Method)
        && (ctx.Request.Path.StartsWithSegments("/api/orgs") || ctx.Request.Path.StartsWithSegments("/api/v1/orgs"))
        && !AccessRules.IsAdmin(ctx.User))
    {
        ctx.Response.StatusCode = ctx.User.Identities.Any(i => i.IsAuthenticated) ? StatusCodes.Status403Forbidden : StatusCodes.Status401Unauthorized;
        await ctx.Response.WriteAsJsonAsync(new { error = "Chỉ quản trị viên được quản lý tổ chức." });
        return;
    }
    await next();
});

app.MapGet("/api/whoami", (ClaimsPrincipal u) => Results.Ok(new
{
    app = "minipromo",
    sub = u.FindFirst("sub")?.Value,
    name = u.Identity?.Name ?? u.FindFirst("name")?.Value,
    email = u.FindFirst("email")?.Value,
    tenant = u.FindFirst("tenant")?.Value,
    roles = u.FindAll("role").Select(c => c.Value)
})).RequireAuthorization();

app.MapVinaSsoAuthEndpoints(o =>
{
    o.Authority = ssoAuthority;
    o.LegacyPasswordClientSecret = ssoClientSecret;
});

app.UseDefaultFiles();
app.UseStaticFiles();
app.MapGet("/health", () => Results.Ok(new { status = "ok" }));
app.MapGet("/healthz", () => Results.Ok(new { status = "ok", seeded = seedState.IsReady }));
app.MapGet("/api/summary", async (IPromoService svc) =>
{
    var d = await svc.DashboardAsync();
    return Results.Ok(new { campaigns = d.Campaigns, running = d.Running, plays = d.TotalPlays, wins = d.TotalWins, valueAwarded = d.ValueAwarded });
});

// Người tiêu dùng quét mã tem → quay số (công khai, xuyên tenant qua mã chiến dịch).
app.MapPost("/api/play", async (PlayDto dto, HttpContext ctx, IPromoService svc) =>
{
    var ip = ctx.Connection.RemoteIpAddress?.ToString();
    var r = await svc.PlayAsync(dto.CampaignCode ?? "", dto.Code ?? "", dto.Name, dto.Phone, dto.DeviceFingerprint, ip);
    return Results.Ok(new { ok = r.ok, msg = r.msg, win = r.win, prize = r.prizeName, value = r.prizeValue });
}).AllowAnonymous();

app.MapPost("/api/orgs/register", async (RegisterOrgDto dto, AppDbContext db) =>
{
    if (string.IsNullOrWhiteSpace(dto.Name)) return Results.BadRequest(new { error = "Cần Name." });
    var org = new Org { Code = "ORG-" + Guid.NewGuid().ToString("N")[..4].ToUpperInvariant(), Name = dto.Name.Trim(), ApiKey = "promo_" + Guid.NewGuid().ToString("N") };
    db.Orgs.Add(org); await db.SaveChangesAsync();
    return Results.Ok(new { orgId = org.Id, apiKey = org.ApiKey });
});

// Import chiến dịch khuyến mãi thật (dedupe theo Code) — kèm prizes + entries
app.MapPost("/api/import/campaigns", async (List<ImportCampaignDto> rows, AppDbContext db, ITenantContext tc) =>
{
    if (rows == null || rows.Count == 0) return Results.BadRequest(new { error = "Không có dữ liệu." });
    int added = 0, skipped = 0;
    var orgId = tc.OrgId;
    foreach (var row in rows)
    {
        if (string.IsNullOrWhiteSpace(row?.Code)) { skipped++; continue; }
        if (await db.Campaigns.IgnoreQueryFilters().AnyAsync(c => c.Code == row.Code.Trim())) { skipped++; continue; }
        var camp = new Campaign
        {
            OrgId = orgId, Code = row.Code.Trim(), Name = row.Name ?? row.Code.Trim(),
            Description = row.Description,
            FromDate = row.FromDate ?? DateTime.Today.AddDays(-30),
            ToDate = row.ToDate ?? DateTime.Today.AddDays(30),
            Status = (CampaignStatus)(row.Status ?? 0),
            LoseWeight = row.LoseWeight > 0 ? row.LoseWeight : 70
        };
        db.Campaigns.Add(camp);
        await db.SaveChangesAsync();
        if (row.Prizes != null)
            foreach (var p in row.Prizes.Where(p => p is not null))
                db.Prizes.Add(new Prize { OrgId = orgId, CampaignId = camp.Id, Name = p.Name ?? "", Tier = p.Tier ?? "Giải", Value = p.Value, Quantity = p.Quantity > 0 ? p.Quantity : 1, Weight = p.Weight > 0 ? p.Weight : 5 });
        if (row.Entries != null)
            foreach (var e in row.Entries.Where(e => e is not null).DistinctBy(e => e.Code ?? Guid.NewGuid().ToString()))
                db.Entries.Add(new Entry { OrgId = orgId, CampaignId = camp.Id, Code = e.Code ?? Guid.NewGuid().ToString("N")[..12], CustomerName = e.CustomerName, Phone = e.Phone, Result = e.Win ? PlayResult.Win : PlayResult.Lose, Claim = e.Win ? ClaimStatus.Pending : ClaimStatus.None, PrizeName = e.Win ? (row.Prizes?.FirstOrDefault(p => p is not null)?.Name) : null });
        await db.SaveChangesAsync();
        added++;
    }
    return Results.Ok(new { added, skipped, total = added + skipped });
});

app.MapAntiFraudNd81Endpoints();
app.MapControllers();
app.UseVinaCorePlatform();
app.MapFallbackToFile("index.html");
app.Run();

record PlayDto(string? CampaignCode, string? Code, string? Name, string? Phone, string? DeviceFingerprint);
record RegisterOrgDto(string Name);
record ImportCampaignDto(string? Code, string? Name, string? Description, DateTime? FromDate, DateTime? ToDate, int? Status, int LoseWeight, List<ImportPrizeDto>? Prizes, List<ImportEntryDto>? Entries);
record ImportPrizeDto(string? Name, string? Tier, decimal Value, int Quantity, int Weight);
record ImportEntryDto(string? Code, string? CustomerName, string? Phone, bool Win);

sealed class StartupSeedState
{
    private readonly TaskCompletionSource _tcs = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public bool IsReady { get; private set; }
    public void MarkReady() { IsReady = true; _tcs.TrySetResult(); }
    public void MarkFailed(Exception ex) { _tcs.TrySetException(ex); }
    public async Task WaitReadyAsync(CancellationToken ct)
    {
        if (IsReady) return;
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(TimeSpan.FromSeconds(20));
        await _tcs.Task.WaitAsync(cts.Token);
    }
}

public partial class Program { }
