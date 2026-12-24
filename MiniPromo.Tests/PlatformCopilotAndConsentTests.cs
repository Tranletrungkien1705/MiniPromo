using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MiniPromo.Data;
using Xunit;

namespace MiniPromo.Tests;

public class PlatformCopilotAndConsentTests
{
    private sealed class HeaderAuthHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder)
        : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            if (!Request.Headers.TryGetValue("X-Test-User", out var uid) || string.IsNullOrWhiteSpace(uid))
            {
                return Task.FromResult(AuthenticateResult.NoResult());
            }

            var rolesRaw = Request.Headers.TryGetValue("X-Test-Roles", out var r) ? r.ToString() : "Trade Marketing";
            var claims = new List<Claim>
            {
                new("sub", uid.ToString()),
                new("name", uid.ToString()),
                new("email", $"{uid}@minipromo.vn")
            };
            foreach (var role in rolesRaw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                claims.Add(new Claim("role", role));
            }

            var identity = new ClaimsIdentity(claims, "TestScheme", "name", "role");
            return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), "TestScheme")));
        }
    }

    private static WebApplicationFactory<Program> CreateFactory(string dbFile) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseSetting("ConnectionStrings:DefaultConnection", $"Data Source={dbFile}");
            builder.ConfigureAppConfiguration((_, cfg) =>
            {
                cfg.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ConnectionStrings:DefaultConnection"] = $"Data Source={dbFile}"
                });
            });
            builder.ConfigureServices(services =>
            {
                services.AddAuthentication(opts =>
                {
                    opts.DefaultAuthenticateScheme = "TestScheme";
                    opts.DefaultChallengeScheme = "TestScheme";
                }).AddScheme<AuthenticationSchemeOptions, HeaderAuthHandler>("TestScheme", _ => { });
            });
        });

    [Fact]
    public async Task ConsentEndpoints_EnforceTier1_And_SaveRecord()
    {
        var dbFile = Path.Combine(Path.GetTempPath(), $"mprm_consent_{Guid.NewGuid():N}.db");
        try
        {
            await using var factory = CreateFactory(dbFile);
            using var client = factory.CreateClient();

            var policy = await client.GetFromJsonAsync<JsonElement>("/api/v1/consent/policy");
            Assert.Equal("2026.1", policy.GetProperty("policyVersion").GetString());

            var bad = await client.PostAsJsonAsync("/api/v1/consent/accept", new
            {
                userId = "u-promo-1",
                email = "trademkt@minipromo.vn",
                fullName = "Phạm Trade Marketing",
                consentProfileAndLogin = false,
                consentPreferencesAndAiHistory = true
            });
            Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);

            // Khách không đọc được đồng thuận của ai; người đã đăng nhập đọc được của mình.
            Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/consent/me?userId=u-promo-1")).StatusCode);
            client.DefaultRequestHeaders.Add("X-Test-User", "trademkt");
            var ok = await client.PostAsJsonAsync("/api/v1/consent/accept", new
            {
                userId = "trademkt",
                email = "trademkt@minipromo.vn",
                fullName = "Phạm Trade Marketing",
                role = "Trade Marketing",
                systemCode = "MiniPromo",
                consentProfileAndLogin = true,
                consentPreferencesAndAiHistory = true
            });
            Assert.Equal(HttpStatusCode.OK, ok.StatusCode);

            var me = await client.GetFromJsonAsync<JsonElement>("/api/v1/consent/me");
            Assert.True(me.GetProperty("hasAcceptedTier1").GetBoolean());
            Assert.True(me.GetProperty("hasAcceptedTier2").GetBoolean());
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            if (File.Exists(dbFile)) File.Delete(dbFile);
        }
    }

    [Fact]
    public async Task PromoCopilot_EnforcesRbac_And_ExecutesAllFourToolsWithConfirmCard()
    {
        var dbFile = Path.Combine(Path.GetTempPath(), $"mprm_copilot_{Guid.NewGuid():N}.db");
        try
        {
            await using var factory = CreateFactory(dbFile);

            // 1. Unauthenticated Guest has 0 tools and is blocked (401/403) by logged-out chatbot security gate
            using var guest = factory.CreateClient();
            var guestMeta = await guest.GetFromJsonAsync<JsonElement>("/api/v1/copilot/meta");
            var guestTools = guestMeta.GetProperty("allowedTools").EnumerateArray().Select(t => t.GetProperty("name").GetString()).ToList();
            Assert.Empty(guestTools);
            Assert.DoesNotContain("create_promo_campaign_draft", guestTools);

            var guestBlockedBudget = await guest.PostAsJsonAsync("/api/v1/copilot/chat", new
            {
                message = "Kiểm tra tiến độ tiêu thụ ngân sách các chiến dịch hiện tại"
            });
            Assert.True(guestBlockedBudget.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden);

            var guestBlockedCreate = await guest.PostAsJsonAsync("/api/v1/copilot/chat", new
            {
                message = "Tạo chiến dịch mới Flash Sale Cuối Tuần"
            });
            Assert.True(guestBlockedCreate.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden);

            // 2. Trade Marketing via Bearer org key (live UI pattern) executes all 4 tools
            using var mkt = factory.CreateClient();
            mkt.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "demo-promo");

            var meta = await mkt.GetFromJsonAsync<JsonElement>("/api/v1/copilot/meta");
            Assert.Equal("PromoCopilot", meta.GetProperty("persona").GetProperty("botName").GetString());
            var mktTools = meta.GetProperty("allowedTools").EnumerateArray().Select(t => t.GetProperty("name").GetString()).ToList();
            Assert.Equal(4, mktTools.Count);

            // Tool 1: evaluate_cart_promos
            var cartResp = await mkt.PostAsJsonAsync("/api/v1/copilot/chat", new
            {
                message = "Đánh giá xếp chồng giỏ hàng 2.000.000đ hạng VIP theo NĐ 81"
            });
            Assert.Equal(HttpStatusCode.OK, cartResp.StatusCode);
            var cartJson = await cartResp.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal("evaluate_cart_promos", cartJson.GetProperty("toolExecuted").GetString());
            Assert.True(cartJson.GetProperty("table").GetProperty("rows").GetArrayLength() >= 1);

            // Tool 2: check_budget_burn_status
            var budgetResp = await mkt.PostAsJsonAsync("/api/v1/copilot/chat", new
            {
                message = "Kiểm tra tiến độ tiêu thụ ngân sách các chiến dịch hiện tại"
            });
            Assert.Equal(HttpStatusCode.OK, budgetResp.StatusCode);
            var budgetJson = await budgetResp.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal("check_budget_burn_status", budgetJson.GetProperty("toolExecuted").GetString());
            Assert.True(budgetJson.GetProperty("table").GetProperty("rows").GetArrayLength() >= 1);

            // Tool 3: list_decree81_filings
            var filingResp = await mkt.PostAsJsonAsync("/api/v1/copilot/chat", new
            {
                message = "Danh sách hồ sơ Sở Công Thương NĐ 81/2018"
            });
            Assert.Equal(HttpStatusCode.OK, filingResp.StatusCode);
            var filingJson = await filingResp.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal("list_decree81_filings", filingJson.GetProperty("toolExecuted").GetString());
            Assert.True(filingJson.GetProperty("table").GetProperty("rows").GetArrayLength() >= 1);

            // Tool 4: create_promo_campaign_draft -> Confirm Card -> persists Draft Campaign
            var draftResp = await mkt.PostAsJsonAsync("/api/v1/copilot/chat", new
            {
                message = "Tạo chiến dịch mới Flash Sale Cuối Tuần ngân sách 50 triệu trên TikTok Shop"
            });
            Assert.Equal(HttpStatusCode.OK, draftResp.StatusCode);
            var actionId = (await draftResp.Content.ReadFromJsonAsync<JsonElement>())
                .GetProperty("pendingAction").GetProperty("actionId").GetString()!;

            var confirmResp = await mkt.PostAsync($"/api/v1/copilot/confirm/{actionId}", null);
            Assert.Equal(HttpStatusCode.OK, confirmResp.StatusCode);
            var confirmJson = await confirmResp.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal("create_promo_campaign_draft", confirmJson.GetProperty("toolExecuted").GetString());
            var code = confirmJson.GetProperty("entityCode").GetString()!;
            Assert.StartsWith("KM-", code);

            using var scope = factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var saved = await db.Campaigns.IgnoreQueryFilters().FirstOrDefaultAsync(c => c.Code == code);
            Assert.NotNull(saved);
            Assert.Equal(50_000_000m, saved!.BudgetCap);
            Assert.Equal("TikTok Shop", saved.Channel);
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            if (File.Exists(dbFile)) File.Delete(dbFile);
        }
    }
}
