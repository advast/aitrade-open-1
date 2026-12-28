using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using AiTrade.Core.Bitget;
using AiTrade.Host;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AiTrade.Tests;

public sealed class WebHostApiTests
{
    private static async Task<(WebApplication App, HttpClient Http, string TmpDir)> StartHostAsync(
        string? adminToken = "",
        bool? requireLocalAuth = false)
    {
        var tmp = Path.Combine(Path.GetTempPath(), $"aitrade_web_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tmp);
        var cfgPath = Path.Combine(tmp, "default_config.json");
        File.WriteAllText(cfgPath, """
        {
          "trading_mode": "dry_run",
          "dry_equity": 1000.0,
          "leverage": 4,
          "bar_interval": "15m",
          "max_total_notional": 4.0,
          "max_symbol_notional": 2.0,
          "risk_pct": 0.025,
          "symbols": [
            { "symbol": "AVAXUSDT", "enabled": true },
            { "symbol": "SOLUSDT", "enabled": true },
            { "symbol": "ZECUSDT", "enabled": true }
          ],
          "storage_dir": "storage"
        }
        """);

        var fake = new FakeBitgetClient();
        var app = Program.BuildApp(
            ["--urls", "http://127.0.0.1:0"],
            overrideClient: fake,
            configPathOverride: cfgPath,
            adminTokenOverride: adminToken,
            requireLocalAuthOverride: requireLocalAuth,
            startBackgroundWorkers: false);

        await app.StartAsync();
        var engine = app.Services.GetRequiredService<AiTrade.Core.Engine.PortfolioEngine>();
        await engine.RefreshSymbolRulesAsync();
        await engine.FastTickAsync();
        var addr = app.Services.GetRequiredService<IServer>()
            .Features.Get<IServerAddressesFeature>()!
            .Addresses.First();

        var handler = new HttpClientHandler { UseCookies = true, CookieContainer = new CookieContainer() };
        var http = new HttpClient(handler) { BaseAddress = new Uri(addr) };
        return (app, http, tmp);
    }

    [Fact]
    public async Task EmbeddedConsoleAndFullTradingApiFlowWork()
    {
        var (app, http, tmp) = await StartHostAsync();
        try
        {
            var html = await http.GetStringAsync("/");
            Assert.Contains("AITRADE 实盘管理系统", html);
            Assert.Contains("Plan-A", html);
            Assert.Equal(HttpStatusCode.OK, (await http.GetAsync("/style.css")).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await http.GetAsync("/app.js")).StatusCode);

            var healthJson = await http.GetFromJsonAsync<JsonElement>("/health");
            Assert.Equal("Plan-A", healthJson.GetProperty("plan_tag").GetString());

            var statusJson = await http.GetFromJsonAsync<JsonElement>("/api/status");
            Assert.Equal("Plan-A", statusJson.GetProperty("plan_tag").GetString());
            Assert.Equal("dry_run", statusJson.GetProperty("engine_status").GetString());

            // Preview + Open AVAX
            var openResp = await http.PostAsJsonAsync("/api/trade/open", new
            {
                symbol = "AVAXUSDT",
                side = "long",
                order_type = "market",
                sizing_mode = "risk_pct",
                sizing_value = 0.025,
                auto_struct_stop = true,
                auto_manage = true
            });
            openResp.EnsureSuccessStatusCode();
            var openBody = await openResp.Content.ReadFromJsonAsync<JsonElement>();
            Assert.True(openBody.GetProperty("ok").GetBoolean());
            Assert.Single(openBody.GetProperty("snapshot").GetProperty("positions").EnumerateArray());

            // Update TPSL
            var tpslResp = await http.PostAsJsonAsync("/api/position/tpsl", new
            {
                symbol = "AVAXUSDT",
                stop_loss = 24.0,
                take_profit = 30.0
            });
            tpslResp.EnsureSuccessStatusCode();

            // Close 50%
            var closeResp = await http.PostAsJsonAsync("/api/position/close", new { symbol = "AVAXUSDT", ratio = 0.5 });
            closeResp.EnsureSuccessStatusCode();

            // Kill switch + reset
            var killResp = await http.PostAsJsonAsync("/api/risk/kill-switch", new { close_all = true });
            killResp.EnsureSuccessStatusCode();
            var resetResp = await http.PostAsJsonAsync("/api/risk/reset", new { rebaseline_peak = true });
            resetResp.EnsureSuccessStatusCode();
            var afterReset = await http.GetFromJsonAsync<JsonElement>("/api/status");
            Assert.Equal("dry_run", afterReset.GetProperty("engine_status").GetString());
        }
        finally
        {
            http.Dispose();
            await app.StopAsync();
            await app.DisposeAsync();
            if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
        }
    }

    [Fact]
    public async Task AuthMiddlewareGuardsNonLocalAndSupportsBearerAndCookieLogin()
    {
        var (appNoTok, httpNoTok, tmp1) = await StartHostAsync(adminToken: "", requireLocalAuth: true);
        try
        {
            var r403 = await httpNoTok.GetAsync("/api/status");
            Assert.Equal(HttpStatusCode.Forbidden, r403.StatusCode);
        }
        finally
        {
            httpNoTok.Dispose();
            await appNoTok.StopAsync();
            await appNoTok.DisposeAsync();
            if (Directory.Exists(tmp1)) Directory.Delete(tmp1, true);
        }

        var (app, http, tmp2) = await StartHostAsync(adminToken: "super-secret-token", requireLocalAuth: true);
        try
        {
            var r401 = await http.GetAsync("/api/status");
            Assert.Equal(HttpStatusCode.Unauthorized, r401.StatusCode);

            using var reqBearer = new HttpRequestMessage(HttpMethod.Get, "/api/status");
            reqBearer.Headers.Authorization = new AuthenticationHeaderValue("Bearer", "super-secret-token");
            Assert.Equal(HttpStatusCode.OK, (await http.SendAsync(reqBearer)).StatusCode);

            var loginResp = await http.PostAsJsonAsync("/api/auth/login", new { token = "super-secret-token" });
            Assert.Equal(HttpStatusCode.OK, loginResp.StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await http.GetAsync("/api/status")).StatusCode);
        }
        finally
        {
            http.Dispose();
            await app.StopAsync();
            await app.DisposeAsync();
            if (Directory.Exists(tmp2)) Directory.Delete(tmp2, true);
        }
    }

    [Fact]
    public async Task SpoofedForwardedForCannotBypassLoopbackAuth()
    {
        var (app, http, tmp) = await StartHostAsync(adminToken: "proxy-guard-token", requireLocalAuth: false);
        try
        {
            using var reqMulti = new HttpRequestMessage(HttpMethod.Get, "/api/status");
            reqMulti.Headers.Add("X-Forwarded-For", "127.0.0.1, 198.51.100.23");
            Assert.Equal(HttpStatusCode.Unauthorized, (await http.SendAsync(reqMulti)).StatusCode);

            using var reqRealIp = new HttpRequestMessage(HttpMethod.Get, "/api/status");
            reqRealIp.Headers.Add("X-Real-IP", "203.0.113.10");
            Assert.Equal(HttpStatusCode.Unauthorized, (await http.SendAsync(reqRealIp)).StatusCode);

            using var reqForwarded = new HttpRequestMessage(HttpMethod.Get, "/api/status");
            reqForwarded.Headers.Add("Forwarded", "for=127.0.0.1, for=198.51.100.23");
            Assert.Equal(HttpStatusCode.Unauthorized, (await http.SendAsync(reqForwarded)).StatusCode);

            using var reqLocalOnly = new HttpRequestMessage(HttpMethod.Get, "/api/status");
            reqLocalOnly.Headers.Add("X-Forwarded-For", "127.0.0.1");
            Assert.Equal(HttpStatusCode.OK, (await http.SendAsync(reqLocalOnly)).StatusCode);
        }
        finally
        {
            http.Dispose();
            await app.StopAsync();
            await app.DisposeAsync();
            if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
        }
    }

    [Fact]
    public async Task DefaultStartupEnforcesAuthAndAutoGeneratesAdminToken()
    {
        var prevTok = Environment.GetEnvironmentVariable("AITRADE_ADMIN_TOKEN");
        var prevReq = Environment.GetEnvironmentVariable("AITRADE_REQUIRE_LOCAL_AUTH");
        Environment.SetEnvironmentVariable("AITRADE_ADMIN_TOKEN", null);
        Environment.SetEnvironmentVariable("AITRADE_REQUIRE_LOCAL_AUTH", null);

        var (app, http, tmp) = await StartHostAsync(adminToken: null, requireLocalAuth: null);
        try
        {
            var tokenFile = Path.Combine(tmp, "storage", "secrets", "admin.token");
            Assert.True(File.Exists(tokenFile));
            var generated = File.ReadAllText(tokenFile).Trim();
            Assert.True(generated.Length >= 32);

            Assert.Equal(HttpStatusCode.Unauthorized, (await http.GetAsync("/api/status")).StatusCode);

            var loginResp = await http.PostAsJsonAsync("/api/auth/login", new { token = generated });
            Assert.Equal(HttpStatusCode.OK, loginResp.StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await http.GetAsync("/api/status")).StatusCode);
        }
        finally
        {
            Environment.SetEnvironmentVariable("AITRADE_ADMIN_TOKEN", prevTok);
            Environment.SetEnvironmentVariable("AITRADE_REQUIRE_LOCAL_AUTH", prevReq);
            http.Dispose();
            await app.StopAsync();
            await app.DisposeAsync();
            if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
        }
    }
}
