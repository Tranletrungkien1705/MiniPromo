using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Xunit;

namespace MiniPromo.Tests;

public sealed class CorsTests
{
    [Theory]
    [InlineData("https://minipromo.onrender.com", true)]
    [InlineData("https://la-mat.onrender.com", false)]
    [InlineData("http://minipromo.onrender.com", false)]
    public async Task OnlyOwnHost_MayCallWithCookies(string origin, bool allowed)
    {
        var file = Path.Combine(Path.GetTempPath(), $"cors_{Guid.NewGuid():N}.db");
        try
        {
            await using var app = new WebApplicationFactory<Program>().WithWebHostBuilder(b => b.UseSetting("ConnectionStrings:DefaultConnection", $"Data Source={file}"));
            using var client = app.CreateClient();
            using var req = new HttpRequestMessage(HttpMethod.Options, "/api/v1/auth/session");
            req.Headers.Add("Origin", origin);
            req.Headers.Add("Access-Control-Request-Method", "GET");
            var res = await client.SendAsync(req);
            Assert.Equal(allowed, res.Headers.Contains("Access-Control-Allow-Origin"));
        }
        finally { SqliteConnection.ClearAllPools(); if (File.Exists(file)) File.Delete(file); }
    }
}
