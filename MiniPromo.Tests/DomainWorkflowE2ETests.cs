using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using ClosedXML.Excel;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MiniPromo.Models;
using Xunit;

namespace MiniPromo.Tests;

public class DomainWorkflowE2ETests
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

    [Fact]
    public async Task OrgManagement_RequiresAdminRole()
    {
        var dbFile = Path.Combine(Path.GetTempPath(), $"minipromo_org_{Guid.NewGuid():N}.db");
        await using var factory = CreateFactory(dbFile);
        using var staff = factory.CreateClient();
        staff.DefaultRequestHeaders.Add("X-Test-User", "promo-staff");
        staff.DefaultRequestHeaders.Add("X-Test-Roles", "Trade Marketing");
        using var admin = CreateAuthedClient(factory);
        var orgs = await admin.GetFromJsonAsync<JsonElement>("/api/v1/orgs");
        var id = orgs.GetProperty("items")[0].GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.Forbidden, (await staff.PostAsync($"/api/v1/orgs/{id}/rotate-key", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await staff.PostAsync($"/api/v1/orgs/{id}/switch", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsync($"/api/v1/orgs/{id}/switch", null)).StatusCode);
    }

    private static HttpClient CreateAuthedClient(WebApplicationFactory<Program> factory)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Test-User", "promo-e2e-admin");
        client.DefaultRequestHeaders.Add("X-Test-Roles", "Trade Marketing,Admin");
        return client;
    }

    [Fact]
    public async Task Guest_CannotAccessProtectedOrMutatingPromoEndpoints()
    {
        var dbFile = Path.Combine(Path.GetTempPath(), $"mprm_e2e_guest_{Guid.NewGuid():N}.db");
        try
        {
            await using var factory = CreateFactory(dbFile);
            using var guest = factory.CreateClient();

            Assert.Equal(HttpStatusCode.Unauthorized, (await guest.PostAsJsonAsync("/api/v1/campaigns", new { name = "Unauth", code = "UNAUTH" })).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, (await guest.PostAsJsonAsync("/api/v1/rules", new { ruleCode = "R-UNAUTH", ruleName = "Unauth" })).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, (await guest.PostAsJsonAsync("/api/v1/vouchers/redeem", new { campaignCode = "X", code = "Y" })).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, (await guest.PostAsJsonAsync("/api/v1/export/table.xlsx", new { title = "T" })).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, (await guest.GetAsync("/api/v1/export/promo.xlsx")).StatusCode);
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            if (File.Exists(dbFile)) File.Delete(dbFile);
        }
    }

    [Fact]
    public async Task PromotionCampaign_CouponRule_EligibilitySimulate_ApplyBurn_ExpireStop_And_Export_E2E()
    {
        var dbFile = Path.Combine(Path.GetTempPath(), $"mprm_e2e_flow_{Guid.NewGuid():N}.db");
        try
        {
            await using var factory = CreateFactory(dbFile);
            using var client = CreateAuthedClient(factory);

            // 1. Create Promotion Campaign + Prize + Approval Workflow -> Live
            var campResp = await client.PostAsJsonAsync("/api/v1/campaigns", new
            {
                code = "E2E26",
                name = "Chiến dịch E2E Khuyến mãi Tết",
                description = "Kiểm thử luồng end-to-end",
                channel = "Omnichannel",
                fromDate = DateTime.Today.AddDays(-1),
                toDate = DateTime.Today.AddDays(14),
                loseWeight = 20,
                budgetCap = 1_000_000m,
                estimatedGmv = 5_000_000m,
                stackingGroup = "CART_E2E",
                priority = 120
            });
            Assert.Equal(HttpStatusCode.OK, campResp.StatusCode);
            var campId = (await campResp.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32();

            var prizeResp = await client.PostAsJsonAsync($"/api/v1/campaigns/{campId}/prizes", new
            {
                name = "Voucher E2E 50K",
                tier = "KK",
                value = 50_000m,
                quantity = 10,
                weight = 5
            });
            Assert.Equal(HttpStatusCode.OK, prizeResp.StatusCode);

            Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync($"/api/v1/campaigns/{campId}/submit-approval", new { actor = "Brand Lead" })).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync($"/api/v1/campaigns/{campId}/approve", new { actor = "CFO" })).StatusCode);

            // 2. Create Coupon / Promotion Rule + Generate Voucher Batch
            var ruleResp = await client.PostAsJsonAsync("/api/v1/rules", new
            {
                campaignId = campId,
                ruleCode = "RULE-E2E-10",
                ruleName = "Giảm 10% đơn từ 500K",
                triggerType = "CartSubtotal",
                minOrderAmount = 500_000m,
                minQty = 1,
                targetTier = (string?)null,
                discountType = 1, // Percent
                discountPercent = 15m,
                maxDiscountAmount = 120_000m,
                stackingGroup = "RULE_E2E",
                stackingPolicy = "Stackable",
                priority = 150,
                isConcentratedPromo = false,
                isActive = true
            });
            Assert.Equal(HttpStatusCode.OK, ruleResp.StatusCode);

            var batchResp = await client.PostAsJsonAsync("/api/v1/voucher-batches/generate", new
            {
                campaignId = campId,
                batchName = "Lô E2E 100K",
                count = 2,
                prefix = "E2EV",
                discountType = 0, // FixedAmount
                discountValue = 100_000m,
                minOrderAmount = 400_000m,
                isStackable = true,
                createdBy = "promo-e2e-admin"
            });
            Assert.Equal(HttpStatusCode.OK, batchResp.StatusCode);
            var batchJson = await batchResp.Content.ReadFromJsonAsync<JsonElement>();
            var codes = batchJson.GetProperty("codes").EnumerateArray().Select(c => c.GetString()!).ToList();
            Assert.Equal(2, codes.Count);

            // 3. Eligibility Simulate: ineligible below minOrder vs eligible stack
            var belowMinResp = await client.PostAsJsonAsync("/api/v1/cart/evaluate", new
            {
                orderAmount = 200_000m,
                totalQty = 1,
                voucherCodes = new[] { codes[0] },
                customerTier = "VIP",
                policyMode = "BestForCustomer",
                isConcentratedPromo = false
            });
            Assert.Equal(HttpStatusCode.OK, belowMinResp.StatusCode);
            var belowMinJson = await belowMinResp.Content.ReadFromJsonAsync<JsonElement>();
            var rejectedCodes = belowMinJson.GetProperty("rejections").EnumerateArray().Select(r => r.GetProperty("code").GetString()).ToList();
            Assert.Contains(codes[0], rejectedCodes);
            Assert.Contains("RULE-E2E-10", rejectedCodes);

            var eligibleResp = await client.PostAsJsonAsync("/api/v1/cart/evaluate", new
            {
                orderAmount = 1_000_000m,
                totalQty = 2,
                voucherCodes = new[] { codes[0] },
                customerTier = "VIP",
                policyMode = "BestForCustomer",
                isConcentratedPromo = false
            });
            Assert.Equal(HttpStatusCode.OK, eligibleResp.StatusCode);
            var eligibleJson = await eligibleResp.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal(50m, eligibleJson.GetProperty("decree81MaxCapPct").GetDecimal());
            var appliedCodes = eligibleJson.GetProperty("applied").EnumerateArray().Select(a => a.GetProperty("code").GetString()).ToList();
            Assert.Contains("RULE-E2E-10", appliedCodes);
            Assert.Contains(codes[0], appliedCodes);
            Assert.True(eligibleJson.GetProperty("totalDiscount").GetDecimal() >= 200_000m);

            var simResp = await client.PostAsJsonAsync("/api/v1/cart/simulate", new
            {
                orderAmount = 1_000_000m,
                voucherCodes = new[] { codes[0] }
            });
            Assert.Equal(HttpStatusCode.OK, simResp.StatusCode);
            var simJson = await simResp.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal(100_000m, simJson.GetProperty("totalDiscount").GetDecimal());
            Assert.Equal(900_000m, simJson.GetProperty("finalAmount").GetDecimal());

            // 4. Apply / Burn Voucher & Verify Double-Redeem Blocked + Budget Burned
            var redeemResp = await client.PostAsJsonAsync("/api/v1/vouchers/redeem", new
            {
                campaignCode = "E2E26",
                code = codes[0],
                name = "Nguyễn Văn E2E",
                phone = "0909123456",
                orderAmount = 1_000_000m,
                orderRef = "ORD-E2E-001"
            });
            Assert.Equal(HttpStatusCode.OK, redeemResp.StatusCode);
            var redeemJson = await redeemResp.Content.ReadFromJsonAsync<JsonElement>();
            Assert.True(redeemJson.GetProperty("ok").GetBoolean());
            Assert.Equal(100_000m, redeemJson.GetProperty("discountValue").GetDecimal());

            var doubleRedeem = await client.PostAsJsonAsync("/api/v1/vouchers/redeem", new
            {
                campaignCode = "E2E26",
                code = codes[0],
                name = "Nguyễn Văn E2E",
                phone = "0909123456",
                orderAmount = 1_000_000m,
                orderRef = "ORD-E2E-002"
            });
            Assert.Equal(HttpStatusCode.BadRequest, doubleRedeem.StatusCode);

            var campAfterBurn = await client.GetFromJsonAsync<JsonElement>($"/api/v1/campaigns/{campId}");
            Assert.True(campAfterBurn.GetProperty("budgetUsed").GetDecimal() >= 100_000m);

            // 5. Expire / Void / Stop Campaign + Verify Blocked + Export XLSX & PDF
            var vouchers = await client.GetFromJsonAsync<JsonElement>($"/api/v1/vouchers?campaignId={campId}");
            var v2Id = vouchers.EnumerateArray().First(v => v.GetProperty("code").GetString() == codes[1]).GetProperty("id").GetInt32();
            Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync($"/api/v1/vouchers/{v2Id}/void", new { reason = "Hết hạn đợt E2E" })).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/v1/vouchers/redeem", new
            {
                campaignCode = "E2E26",
                code = codes[1],
                name = "Khách B",
                phone = "0909000999",
                orderAmount = 600_000m,
                orderRef = "ORD-E2E-003"
            })).StatusCode);

            Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync($"/api/v1/campaigns/{campId}/pause", new { reason = "Tạm dừng kiểm tra" })).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await client.PostAsync($"/api/v1/campaigns/{campId}/end", null)).StatusCode);

            var campEnded = await client.GetFromJsonAsync<JsonElement>($"/api/v1/campaigns/{campId}");
            Assert.Equal((int)CampaignStatus.Ended, campEnded.GetProperty("status").GetInt32());
            Assert.False(campEnded.GetProperty("live").GetBoolean());

            var xlsxResp = await client.GetAsync("/api/v1/export/promo.xlsx");
            Assert.Equal(HttpStatusCode.OK, xlsxResp.StatusCode);
            var xlsxBytes = await xlsxResp.Content.ReadAsByteArrayAsync();
            Assert.Equal(new byte[] { (byte)'P', (byte)'K', 0x03, 0x04 }, xlsxBytes[..4]);
            using (var ms = new MemoryStream(xlsxBytes))
            using (var wb = new XLWorkbook(ms))
            {
                Assert.True(wb.Worksheets.Count >= 1);
            }

            var pdfResp = await client.GetAsync("/api/v1/export/promo.pdf");
            Assert.Equal(HttpStatusCode.OK, pdfResp.StatusCode);
            var pdfBytes = await pdfResp.Content.ReadAsByteArrayAsync();
            Assert.Equal("%PDF-", Encoding.ASCII.GetString(pdfBytes[..5]));

            var tableXlsxResp = await client.PostAsJsonAsync("/api/v1/export/table.xlsx", new
            {
                title = "Báo cáo E2E",
                subtitle = "MiniPromo",
                sheetName = "E2E",
                fileName = "e2e-export.xlsx",
                columns = new[] { new { header = "Mã", key = "code", width = 16 } },
                rows = new[] { new Dictionary<string, object> { ["code"] = codes[0] } }
            });
            Assert.Equal(HttpStatusCode.OK, tableXlsxResp.StatusCode);
            Assert.Equal(new byte[] { (byte)'P', (byte)'K', 0x03, 0x04 }, (await tableXlsxResp.Content.ReadAsByteArrayAsync())[..4]);
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            if (File.Exists(dbFile)) File.Delete(dbFile);
        }
    }
}
