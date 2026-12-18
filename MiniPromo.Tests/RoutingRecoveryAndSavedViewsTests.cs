using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Xunit;

namespace MiniPromo.Tests;

public class RoutingRecoveryAndSavedViewsTests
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
                return Task.FromResult(AuthenticateResult.NoResult());

            var rolesRaw = Request.Headers.TryGetValue("X-Test-Roles", out var r) ? r.ToString() : "Trade Marketing,Admin";
            var claims = new List<Claim>
            {
                new("sub", uid.ToString()),
                new("name", uid.ToString()),
                new("email", $"{uid}@minipromo.vn")
            };
            foreach (var role in rolesRaw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                claims.Add(new Claim("role", role));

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

    private static HttpClient CreateAuthedClient(WebApplicationFactory<Program> factory, string user = "crm-routing-tester")
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Test-User", user);
        client.DefaultRequestHeaders.Add("X-Test-Roles", "Trade Marketing,Admin");
        return client;
    }

    [Fact]
    public async Task RoutingAndSavedViewEndpoints_RequireAuthorization()
    {
        var dbFile = Path.Combine(Path.GetTempPath(), $"mprm_rr_auth_{Guid.NewGuid():N}.db");
        try
        {
            await using var factory = CreateFactory(dbFile);
            using var guest = factory.CreateClient();

            Assert.Equal(HttpStatusCode.Unauthorized, (await guest.GetAsync("/api/v1/routing-forms")).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, (await guest.GetAsync("/api/v1/assignment-policies")).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, (await guest.PostAsJsonAsync("/api/v1/assignments/round-robin/next", new { })).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, (await guest.GetAsync("/api/v1/saved-views?appCode=minipromo&screenKey=campaigns")).StatusCode);
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            if (File.Exists(dbFile)) File.Delete(dbFile);
        }
    }

    [Fact]
    public async Task WeightedRoundRobin_DistributesStrictlyByWeight_AcrossSixCalls()
    {
        var dbFile = Path.Combine(Path.GetTempPath(), $"mprm_rr_wrr_{Guid.NewGuid():N}.db");
        try
        {
            await using var factory = CreateFactory(dbFile);
            using var client = CreateAuthedClient(factory);

            var createRes = await client.PostAsJsonAsync("/api/v1/assignment-policies", new
            {
                policyCode = "RR-TEST-WEIGHT",
                policyName = "Pool Test Trọng số 3-2-1",
                channel = "Omnichannel",
                strategy = "WeightedRoundRobin",
                isActive = true,
                members = new[]
                {
                    new { agentCode = "AGT-3", agentName = "Agent Ba", teamName = "VIP", weight = 3, maxDailyCapacity = 50, isAvailable = true },
                    new { agentCode = "AGT-2", agentName = "Agent Hai", teamName = "VIP", weight = 2, maxDailyCapacity = 50, isAvailable = true },
                    new { agentCode = "AGT-1", agentName = "Agent Mot", teamName = "VIP", weight = 1, maxDailyCapacity = 50, isAvailable = true }
                }
            });
            Assert.Equal(HttpStatusCode.OK, createRes.StatusCode);
            var policyJson = await createRes.Content.ReadFromJsonAsync<JsonElement>();
            var policyId = policyJson.GetProperty("policy").GetProperty("id").GetInt32();

            var counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < 6; i++)
            {
                var pickRes = await client.PostAsJsonAsync("/api/v1/assignments/round-robin/next", new
                {
                    policyId,
                    customerName = $"Khách #{i + 1}",
                    customerPhone = $"090100000{i}"
                });
                Assert.Equal(HttpStatusCode.OK, pickRes.StatusCode);
                var pickJson = await pickRes.Content.ReadFromJsonAsync<JsonElement>();
                var agentCode = pickJson.GetProperty("assignment").GetProperty("selectedAgent").GetProperty("agentCode").GetString()!;
                counts[agentCode] = counts.GetValueOrDefault(agentCode) + 1;
            }

            Assert.Equal(3, counts["AGT-3"]);
            Assert.Equal(2, counts["AGT-2"]);
            Assert.Equal(1, counts["AGT-1"]);
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            if (File.Exists(dbFile)) File.Delete(dbFile);
        }
    }

    [Fact]
    public async Task RoutingForm_Evaluate_QualifiesAndDisqualifies_And_AssignsSalesAndVoucher()
    {
        var dbFile = Path.Combine(Path.GetTempPath(), $"mprm_rf_eval_{Guid.NewGuid():N}.db");
        try
        {
            await using var factory = CreateFactory(dbFile);
            using var client = CreateAuthedClient(factory);

            var formsJson = await client.GetFromJsonAsync<JsonElement>("/api/v1/routing-forms");
            var forms = formsJson.GetProperty("items");
            Assert.True(forms.GetArrayLength() >= 2);

            // Create a custom routing form with clear threshold
            var campsJson = await client.GetFromJsonAsync<JsonElement>("/api/v1/campaigns");
            var campId = campsJson[0].GetProperty("id").GetInt32();
            var policiesJson = await client.GetFromJsonAsync<JsonElement>("/api/v1/assignment-policies");
            var policyId = policiesJson.GetProperty("items")[0].GetProperty("id").GetInt32();

            var rulesJson = JsonSerializer.Serialize(new[]
            {
                new
                {
                    name = "Đơn VIP >= 2.000.000đ",
                    minOrderValue = 2_000_000m,
                    minQty = 1,
                    policyId,
                    qualifiedTier = "VIP",
                    autoIssueVoucherValue = 150_000m
                }
            });

            var upsertRes = await client.PostAsJsonAsync("/api/v1/routing-forms", new
            {
                formCode = "RF-TEST-VIP",
                formName = "Form Test Sàng lọc VIP",
                campaignId = campId,
                channel = "Omnichannel",
                defaultPolicyId = policyId,
                rulesJson,
                isActive = true
            });
            Assert.Equal(HttpStatusCode.OK, upsertRes.StatusCode);
            var formId = (await upsertRes.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("form").GetProperty("id").GetInt32();

            // Qualified evaluation
            var okEval = await client.PostAsJsonAsync($"/api/v1/routing-forms/{formId}/evaluate", new
            {
                customerName = "Phạm Hương Giang",
                customerPhone = "0908999111",
                estimatedOrderValue = 3_500_000m,
                quantity = 2,
                customerTier = "VIP",
                channel = "Omnichannel"
            });
            Assert.Equal(HttpStatusCode.OK, okEval.StatusCode);
            var okJson = (await okEval.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("result");
            Assert.True(okJson.GetProperty("qualified").GetBoolean());
            Assert.False(string.IsNullOrWhiteSpace(okJson.GetProperty("issuedVoucherCode").GetString()));
            Assert.False(string.IsNullOrWhiteSpace(okJson.GetProperty("assignedAgent").GetProperty("agentCode").GetString()));
            var bookingId = okJson.GetProperty("booking").GetProperty("id").GetInt32();
            Assert.True(bookingId > 0);

            // Disqualified evaluation
            var failEval = await client.PostAsJsonAsync($"/api/v1/routing-forms/{formId}/evaluate", new
            {
                customerName = "Khách Đơn Nhỏ",
                customerPhone = "0908000222",
                estimatedOrderValue = 200_000m,
                quantity = 1,
                customerTier = "Standard",
                channel = "Omnichannel"
            });
            Assert.Equal(HttpStatusCode.OK, failEval.StatusCode);
            var failJson = (await failEval.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("result");
            Assert.False(failJson.GetProperty("qualified").GetBoolean());
            Assert.Equal("Disqualified", failJson.GetProperty("booking").GetProperty("status").GetString());
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            if (File.Exists(dbFile)) File.Delete(dbFile);
        }
    }

    [Fact]
    public async Task NoShowWorkflow_MarkBookingNoShow_And_CampaignReengage_QueuesRecoveryAndAdvances()
    {
        var dbFile = Path.Combine(Path.GetTempPath(), $"mprm_noshow_{Guid.NewGuid():N}.db");
        try
        {
            await using var factory = CreateFactory(dbFile);
            using var client = CreateAuthedClient(factory);

            // 1. Evaluate RF-VIP-OMNI (TET2026, which has seeded expired vouchers) to create a fresh Assigned booking
            var formsJson = await client.GetFromJsonAsync<JsonElement>("/api/v1/routing-forms");
            var vipForm = formsJson.GetProperty("items").EnumerateArray()
                .First(f => f.GetProperty("formCode").GetString() == "RF-VIP-OMNI");
            var formId = vipForm.GetProperty("id").GetInt32();
            var campaignId = vipForm.GetProperty("campaignId").GetInt32();

            var evalRes = await client.PostAsJsonAsync($"/api/v1/routing-forms/{formId}/evaluate", new
            {
                customerName = "Lê Hoàng Phúc",
                customerPhone = "0911223344",
                estimatedOrderValue = 3_000_000m,
                quantity = 2,
                customerTier = "VIP"
            });
            Assert.Equal(HttpStatusCode.OK, evalRes.StatusCode);
            var bookingId = (await evalRes.Content.ReadFromJsonAsync<JsonElement>())
                .GetProperty("result").GetProperty("booking").GetProperty("id").GetInt32();

            // 2. Mark booking as No-Show -> queues recovery log
            var markRes = await client.PostAsJsonAsync($"/api/v1/bookings/{bookingId}/mark-noshow", new
            {
                reason = "Quá hẹn 48h chưa đến showroom nhận ưu đãi",
                channel = "Zalo OA",
                autoQueueRecovery = true
            });
            Assert.Equal(HttpStatusCode.OK, markRes.StatusCode);
            var markJson = await markRes.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal("NoShow", markJson.GetProperty("booking").GetProperty("status").GetString());
            var recoveryId = markJson.GetProperty("recovery").GetProperty("id").GetInt32();
            Assert.Equal("Queued", markJson.GetProperty("recovery").GetProperty("status").GetString());

            // 3. Run campaign-level re-engagement for expired/unredeemed vouchers & no-shows
            var reengageRes = await client.PostAsJsonAsync($"/api/v1/campaigns/{campaignId}/reengage-noshow", new
            {
                channel = "Zalo OA",
                recoveryDiscountValue = 150_000m,
                extendDays = 7,
                autoCreateRecoveryVoucher = true
            });
            Assert.Equal(HttpStatusCode.OK, reengageRes.StatusCode);
            var reJson = (await reengageRes.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("result");
            Assert.True(reJson.GetProperty("queuedCount").GetInt32() >= 1);

            // 4. Advance recovery sequence: send -> convert
            var sendRes = await client.PostAsJsonAsync($"/api/v1/reengagements/{recoveryId}/advance", new { action = "send" });
            Assert.Equal(HttpStatusCode.OK, sendRes.StatusCode);
            Assert.Equal("Sent", (await sendRes.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("item").GetProperty("status").GetString());

            var convRes = await client.PostAsJsonAsync($"/api/v1/reengagements/{recoveryId}/advance", new { action = "convert" });
            Assert.Equal(HttpStatusCode.OK, convRes.StatusCode);
            Assert.Equal("Converted", (await convRes.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("item").GetProperty("status").GetString());
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            if (File.Exists(dbFile)) File.Delete(dbFile);
        }
    }

    [Fact]
    public async Task SavedViews_CrudPinAndCatalogAwareness_WorksAcrossPromoScreens()
    {
        var dbFile = Path.Combine(Path.GetTempPath(), $"mprm_sv_{Guid.NewGuid():N}.db");
        try
        {
            await using var factory = CreateFactory(dbFile);
            using var client = CreateAuthedClient(factory, "savedview-user");

            var createRes = await client.PostAsJsonAsync("/api/v1/saved-views", new
            {
                appCode = "minipromo",
                screenKey = "vouchers",
                name = "Voucher Chưa Dùng Tết",
                filtersJson = "{\"status\":\"0\",\"q\":\"TET\"}",
                isPinned = false
            });
            Assert.Equal(HttpStatusCode.Created, createRes.StatusCode);
            var created = await createRes.Content.ReadFromJsonAsync<JsonElement>();
            var viewId = created.GetProperty("id").GetString()!;

            var listJson = await client.GetFromJsonAsync<JsonElement>("/api/v1/saved-views?appCode=minipromo&screenKey=vouchers");
            Assert.Equal(1, listJson.GetProperty("count").GetInt32());

            var pinRes = await client.PatchAsJsonAsync($"/api/v1/saved-views/{viewId}/pin", new { isPinned = true });
            Assert.Equal(HttpStatusCode.OK, pinRes.StatusCode);
            Assert.True((await pinRes.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("isPinned").GetBoolean());

            var catalogJson = await client.GetFromJsonAsync<JsonElement>("/api/v1/saved-views/catalog?screenKey=vouchers");
            Assert.Equal("minipromo", catalogJson.GetProperty("appCode").GetString());
            Assert.Equal(1, catalogJson.GetProperty("count").GetInt32());

            var delRes = await client.DeleteAsync($"/api/v1/saved-views/{viewId}");
            Assert.Equal(HttpStatusCode.OK, delRes.StatusCode);
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            if (File.Exists(dbFile)) File.Delete(dbFile);
        }
    }
}
