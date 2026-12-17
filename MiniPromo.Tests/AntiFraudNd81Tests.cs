using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Xunit;

namespace MiniPromo.Tests;

public class AntiFraudNd81Tests
{
    private sealed class TestAuthHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder)
        : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            if (!Request.Headers.TryGetValue("X-Test-User", out var uid) || string.IsNullOrWhiteSpace(uid))
                return Task.FromResult(AuthenticateResult.NoResult());

            var rolesRaw = Request.Headers.TryGetValue("X-Test-Roles", out var r) ? r.ToString() : "Trade Marketing";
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
                }).AddScheme<AuthenticationSchemeOptions, TestAuthHandler>("TestScheme", _ => { });
            });
        });

    private static HttpClient CreateAuthedClient(WebApplicationFactory<Program> factory)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Test-User", "trademkt-f19");
        client.DefaultRequestHeaders.Add("X-Test-Roles", "Trade Marketing,Admin");
        return client;
    }

    [Fact]
    public async Task SummaryAndSeededData_RequireAuth_AndCoverAllFraudPatternsAndDossiers()
    {
        var dbFile = Path.Combine(Path.GetTempPath(), $"mprm_afnd81_seed_{Guid.NewGuid():N}.db");
        try
        {
            await using var factory = CreateFactory(dbFile);

            using var anon = factory.CreateClient();
            var unauth = await anon.GetAsync("/api/v1/antifraud-nd81/summary");
            Assert.Equal(HttpStatusCode.Unauthorized, unauth.StatusCode);

            using var client = CreateAuthedClient(factory);
            var summary = await client.GetFromJsonAsync<JsonElement>("/api/v1/antifraud-nd81/summary");
            Assert.True(summary.GetProperty("totalAlerts").GetInt32() >= 8);
            Assert.True(summary.GetProperty("totalDossiers").GetInt32() >= 6);

            var alerts = await client.GetFromJsonAsync<JsonElement>("/api/v1/antifraud-nd81/alerts?page=1&pageSize=25");
            var ruleTypes = alerts.GetProperty("items").EnumerateArray().Select(x => x.GetProperty("ruleType").GetString()).ToHashSet();
            Assert.Contains("DeviceFingerprint", ruleTypes);
            Assert.Contains("VelocityCap", ruleTypes);
            Assert.Contains("DuplicateIdPhone", ruleTypes);

            var dossiers = await client.GetFromJsonAsync<JsonElement>("/api/v1/antifraud-nd81/dossiers?page=1&pageSize=25");
            Assert.True(dossiers.GetProperty("items").GetArrayLength() >= 6);
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            if (File.Exists(dbFile)) File.Delete(dbFile);
        }
    }

    [Fact]
    public async Task BlockDevice_And_BatchBlock_UpdateStatus_AndRecordAuditDiff()
    {
        var dbFile = Path.Combine(Path.GetTempPath(), $"mprm_afnd81_blk_{Guid.NewGuid():N}.db");
        try
        {
            await using var factory = CreateFactory(dbFile);
            using var client = CreateAuthedClient(factory);

            var alerts = await client.GetFromJsonAsync<JsonElement>("/api/v1/antifraud-nd81/alerts?status=Open&page=1&pageSize=25");
            var openIds = alerts.GetProperty("items").EnumerateArray().Select(x => x.GetProperty("id").GetInt64()).ToList();
            Assert.True(openIds.Count >= 3);

            // Single block-device
            var blkResp = await client.PostAsJsonAsync($"/api/v1/antifraud-nd81/alerts/{openIds[0]}/block-device", new
            {
                reason = "Phát hiện giả lập thiết bị săn mã TET500K",
                blockPhoneAlso = true
            });
            Assert.Equal(HttpStatusCode.OK, blkResp.StatusCode);
            var blkJson = await blkResp.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal("Blocked", blkJson.GetProperty("item").GetProperty("status").GetString());
            Assert.Equal("Open", blkJson.GetProperty("auditEntry").GetProperty("before").GetProperty("status").GetString());
            Assert.Equal("Blocked", blkJson.GetProperty("auditEntry").GetProperty("after").GetProperty("status").GetString());

            // Batch block empty -> 400
            var badBatch = await client.PostAsJsonAsync("/api/v1/antifraud-nd81/alerts/batch-block", new { ids = Array.Empty<long>() });
            Assert.Equal(HttpStatusCode.BadRequest, badBatch.StatusCode);

            // Batch block 2 alerts -> 200
            var batchResp = await client.PostAsJsonAsync("/api/v1/antifraud-nd81/alerts/batch-block", new
            {
                ids = new[] { openIds[1], openIds[2] },
                reason = "Chặn hàng loạt vượt velocity cap"
            });
            Assert.Equal(HttpStatusCode.OK, batchResp.StatusCode);
            var batchJson = await batchResp.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal(2, batchJson.GetProperty("blockedCount").GetInt32());
            Assert.Equal(2, batchJson.GetProperty("auditEntries").GetArrayLength());
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            if (File.Exists(dbFile)) File.Delete(dbFile);
        }
    }

    [Fact]
    public async Task CreateDossier_EnforcesStatutoryNd81AndNd128Cap_50PctStandard_100PctConcentrated()
    {
        var dbFile = Path.Combine(Path.GetTempPath(), $"mprm_afnd81_dos_{Guid.NewGuid():N}.db");
        try
        {
            await using var factory = CreateFactory(dbFile);
            using var client = CreateAuthedClient(factory);

            // Non-concentrated > 50% -> 400 BadRequest (VIOLATION_ND81_128_CAP)
            var violated = await client.PostAsJsonAsync("/api/v1/antifraud-nd81/dossiers", new
            {
                campaignCode = "VIOLATE-65",
                programName = "Chương trình giảm 65% không thuộc đợt tập trung",
                filingType = "ThongBao",
                authorityName = "Sở Công Thương TP.HCM",
                provinceScope = "1 Tỉnh/TP",
                isConcentratedPromo = false,
                discountPercent = 65m,
                totalPromoValue = 200000000m,
                startDate = "2026-12-01",
                endDate = "2026-12-20"
            });
            Assert.Equal(HttpStatusCode.BadRequest, violated.StatusCode);
            var violatedJson = await violated.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal("VIOLATION_ND81_128_CAP", violatedJson.GetProperty("errorCode").GetString());
            Assert.Equal(50m, violatedJson.GetProperty("maxAllowedPercent").GetDecimal());

            // Non-concentrated <= 50% -> 201 Created
            var okStd = await client.PostAsJsonAsync("/api/v1/antifraud-nd81/dossiers", new
            {
                campaignCode = "STD-45",
                programName = "Khuyến mãi Mùa Đông giảm 45%",
                filingType = "ThongBao",
                authorityName = "Sở Công Thương Hà Nội",
                provinceScope = "1 Tỉnh/TP",
                isConcentratedPromo = false,
                discountPercent = 45m,
                totalPromoValue = 180000000m,
                startDate = "2026-12-01",
                endDate = "2026-12-25"
            });
            Assert.Equal(HttpStatusCode.Created, okStd.StatusCode);
            var okStdJson = await okStd.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal("Compliant", okStdJson.GetProperty("item").GetProperty("complianceStatus").GetString());
            Assert.Equal(50m, okStdJson.GetProperty("item").GetProperty("maxAllowedPercent").GetDecimal());

            // Concentrated <= 100% -> 201 Created
            var okConc = await client.PostAsJsonAsync("/api/v1/antifraud-nd81/dossiers", new
            {
                campaignCode = "CONC-85",
                programName = "Đợt Khuyến mãi Tập trung Quốc gia giảm tới 85%",
                filingType = "ThongBao",
                authorityName = "Cục Xúc tiến thương mại - Bộ Công Thương",
                provinceScope = ">= 2 Tỉnh/TP (Bộ CT)",
                isConcentratedPromo = true,
                discountPercent = 85m,
                totalPromoValue = 950000000m,
                startDate = "2026-12-01",
                endDate = "2026-12-31"
            });
            Assert.Equal(HttpStatusCode.Created, okConc.StatusCode);
            var okConcJson = await okConc.Content.ReadFromJsonAsync<JsonElement>();
            Assert.True(okConcJson.GetProperty("item").GetProperty("isConcentratedPromo").GetBoolean());
            Assert.Equal(100m, okConcJson.GetProperty("item").GetProperty("maxAllowedPercent").GetDecimal());
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            if (File.Exists(dbFile)) File.Delete(dbFile);
        }
    }
}
