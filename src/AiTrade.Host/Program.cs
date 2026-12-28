using System.Collections.Concurrent;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Channels;
using AiTrade.Core.Bitget;
using AiTrade.Core.Engine;

namespace AiTrade.Host;

public sealed class AuthLoginDto
{
    [JsonPropertyName("token")] public string Token { get; set; } = string.Empty;
}

public sealed class ModeSwitchDto
{
    [JsonPropertyName("mode")] public string Mode { get; set; } = "live";
}

public sealed class SymbolToggleDto
{
    [JsonPropertyName("symbol")] public string Symbol { get; set; } = string.Empty;
    [JsonPropertyName("enabled")] public bool Enabled { get; set; }
}

public sealed class SymbolPinDto
{
    [JsonPropertyName("symbol")] public string Symbol { get; set; } = string.Empty;
    [JsonPropertyName("pinned")] public bool Pinned { get; set; }
}

public sealed class SymbolNameDto
{
    [JsonPropertyName("symbol")] public string Symbol { get; set; } = string.Empty;
}

public sealed class ClosePositionDto
{
    [JsonPropertyName("symbol")] public string Symbol { get; set; } = string.Empty;
    [JsonPropertyName("ratio")] public double Ratio { get; set; } = 1.0;
    [JsonPropertyName("reason")] public string Reason { get; set; } = "manual_close";
}

public sealed class UpdateTpslDto
{
    [JsonPropertyName("symbol")] public string Symbol { get; set; } = string.Empty;
    [JsonPropertyName("stop_loss")] public double? StopLoss { get; set; }
    [JsonPropertyName("take_profit")] public double? TakeProfit { get; set; }
    [JsonPropertyName("move_to_breakeven")] public bool MoveToBreakeven { get; set; }
}

public sealed class ReversePositionDto
{
    [JsonPropertyName("symbol")] public string Symbol { get; set; } = string.Empty;
    [JsonPropertyName("risk_pct")] public double? RiskPct { get; set; }
}

public sealed class AutoManageDto
{
    [JsonPropertyName("symbol")] public string Symbol { get; set; } = string.Empty;
    [JsonPropertyName("auto_manage")] public bool AutoManage { get; set; }
}

public sealed class CancelOrderDto
{
    [JsonPropertyName("symbol")] public string Symbol { get; set; } = string.Empty;
    [JsonPropertyName("order_id")] public string OrderId { get; set; } = string.Empty;
    [JsonPropertyName("plan_type")] public string? PlanType { get; set; }
}

public sealed class KillSwitchDto
{
    [JsonPropertyName("close_all")] public bool CloseAll { get; set; } = true;
}

public sealed class ResetBreakersDto
{
    [JsonPropertyName("rebaseline_peak")] public bool RebaselinePeak { get; set; }
}

public sealed class SaveCredentialsDto
{
    [JsonPropertyName("api_key")] public string ApiKey { get; set; } = string.Empty;
    [JsonPropertyName("secret_key")] public string SecretKey { get; set; } = string.Empty;
    [JsonPropertyName("passphrase")] public string Passphrase { get; set; } = string.Empty;
    [JsonPropertyName("pap_trading")] public int PapTrading { get; set; }
    [JsonPropertyName("base_url")] public string BaseUrl { get; set; } = "https://api.bitget.com";
    [JsonPropertyName("activate_live")] public bool ActivateLive { get; set; } = true;
}

public sealed class SseSnapshotHub
{
    private readonly ConcurrentDictionary<Guid, Channel<string>> _clients = new();

    public (Guid Id, ChannelReader<string> Reader) Subscribe()
    {
        var id = Guid.NewGuid();
        var ch = Channel.CreateBounded<string>(new BoundedChannelOptions(4)
        {
            FullMode = BoundedChannelFullMode.DropOldest,
            SingleReader = true,
            SingleWriter = false
        });
        _clients[id] = ch;
        return (id, ch.Reader);
    }

    public void Unsubscribe(Guid id)
    {
        if (_clients.TryRemove(id, out var ch)) ch.Writer.TryComplete();
    }

    public void Broadcast(DashboardSnapshot snapshot)
    {
        if (_clients.IsEmpty) return;
        var json = JsonSerializer.Serialize(snapshot);
        foreach (var (_, ch) in _clients) ch.Writer.TryWrite(json);
    }
}

public static class Program
{
    private const string CookieName = "aitrade_plana_session";

    public static async Task Main(string[] args)
    {
        var app = BuildApp(args);
        await app.RunAsync();
    }

    public static WebApplication BuildApp(
        string[] args,
        IBitgetClient? overrideClient = null,
        string? configPathOverride = null,
        string? adminTokenOverride = null,
        bool? requireLocalAuthOverride = null,
        bool startBackgroundWorkers = true)
    {
        var workDir = ResolveWorkDir();
        var envPath = Environment.GetEnvironmentVariable("AITRADE_ENV_FILE") ?? Path.Combine(workDir, ".env");
        var dotEnv = ConfigStore.LoadDotEnv(envPath);

        string ReadEnv(string key, string fallback = "")
        {
            var v = Environment.GetEnvironmentVariable(key);
            if (!string.IsNullOrWhiteSpace(v)) return v.Trim();
            return dotEnv.TryGetValue(key, out var dv) && !string.IsNullOrWhiteSpace(dv) ? dv.Trim() : fallback;
        }

        var defaultUrls = ReadEnv("ASPNETCORE_URLS", "http://127.0.0.1:8098");
        var envAdminToken = adminTokenOverride ?? ReadEnv("AITRADE_ADMIN_TOKEN");
        var reqLocalAuth = requireLocalAuthOverride ?? string.Equals(ReadEnv("AITRADE_REQUIRE_LOCAL_AUTH", "true"), "true", StringComparison.OrdinalIgnoreCase);

        var configPath = configPathOverride ?? ReadEnv("AITRADE_CONFIG_PATH", Path.Combine(workDir, "config", "default_config.json"));
        var cfgBaseDir = !string.IsNullOrEmpty(configPathOverride)
            ? (Path.GetDirectoryName(Path.GetFullPath(configPathOverride)) ?? workDir)
            : workDir;
        var runtimeCfg = ConfigStore.LoadRuntimeConfig(configPath, cfgBaseDir);
        var (adminToken, tokenPath, tokenGenerated) = ResolveAdminToken(adminTokenOverride, envAdminToken, runtimeCfg.StorageDir);
        var creds = ConfigStore.LoadCredentials(runtimeCfg.StorageDir, dotEnv);

        if (startBackgroundWorkers)
        {
            PrintStartupBanner(runtimeCfg.PlanTag, runtimeCfg.TradingMode, defaultUrls, reqLocalAuth, adminToken, tokenPath, tokenGenerated);
        }

        var client = overrideClient ?? new BitgetClient(creds);
        var engine = new PortfolioEngine(runtimeCfg, client);
        var hub = new SseSnapshotHub();
        engine.SnapshotUpdated += hub.Broadcast;

        var webRoot = Path.Combine(AppContext.BaseDirectory, "wwwroot");
        if (!File.Exists(Path.Combine(webRoot, "index.html")))
        {
            var devRoot = Path.Combine(workDir, "src", "AiTrade.Host", "wwwroot");
            if (Directory.Exists(devRoot)) webRoot = devRoot;
        }

        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            Args = args,
            ContentRootPath = workDir,
            WebRootPath = webRoot
        });

        if (!args.Any(a => a.StartsWith("--urls", StringComparison.OrdinalIgnoreCase)) &&
            string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("ASPNETCORE_URLS")))
        {
            builder.WebHost.UseUrls(defaultUrls);
        }

        builder.Services.AddSingleton(engine);
        builder.Services.AddSingleton(hub);
        builder.Services.AddSingleton(client);
        if (startBackgroundWorkers)
        {
            builder.Services.AddHostedService(sp => new EngineHostedService(sp.GetRequiredService<PortfolioEngine>()));
        }

        var app = builder.Build();

        app.Use(async (ctx, next) =>
        {
            var path = ctx.Request.Path.Value ?? string.Empty;
            if (!path.StartsWith("/api/", StringComparison.OrdinalIgnoreCase))
            {
                await next();
                return;
            }
            if (path.Equals("/api/auth/login", StringComparison.OrdinalIgnoreCase) ||
                path.Equals("/api/auth/logout", StringComparison.OrdinalIgnoreCase) ||
                path.Equals("/api/auth/status", StringComparison.OrdinalIgnoreCase))
            {
                await next();
                return;
            }

            if (IsAuthorized(ctx, adminToken, reqLocalAuth, out var code, out var err))
            {
                await next();
                return;
            }

            ctx.Response.StatusCode = code;
            await ctx.Response.WriteAsJsonAsync(new { ok = false, error = err, auth_required = true });
        });

        app.UseDefaultFiles();
        app.UseStaticFiles();

        MapEndpoints(app, adminToken, reqLocalAuth);
        return app;
    }

    private static string ResolveWorkDir()
    {
        var cwd = Directory.GetCurrentDirectory();
        if (Directory.Exists(Path.Combine(cwd, "config"))) return cwd;
        var parent = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, ".."));
        if (Directory.Exists(Path.Combine(parent, "config"))) return parent;
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        for (var depth = 0; depth < 6 && dir is not null; depth++, dir = dir.Parent)
        {
            if (Directory.Exists(Path.Combine(dir.FullName, "config")) &&
                File.Exists(Path.Combine(dir.FullName, "AiTrade.sln")))
            {
                return dir.FullName;
            }
        }
        return cwd;
    }

    private static (string Token, string? TokenPath, bool Generated) ResolveAdminToken(
        string? adminTokenOverride,
        string resolvedEnvToken,
        string storageDir)
    {
        if (adminTokenOverride is not null)
        {
            return (adminTokenOverride, null, false);
        }
        if (!string.IsNullOrWhiteSpace(resolvedEnvToken))
        {
            return (resolvedEnvToken.Trim(), null, false);
        }

        var secretsDir = Path.Combine(storageDir, "secrets");
        var tokenFile = Path.Combine(secretsDir, "admin.token");
        Directory.CreateDirectory(secretsDir);
        TrySetUnixMode(secretsDir, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);

        if (File.Exists(tokenFile))
        {
            var existing = File.ReadAllText(tokenFile).Trim();
            if (!string.IsNullOrEmpty(existing))
            {
                TrySetUnixMode(tokenFile, UnixFileMode.UserRead | UnixFileMode.UserWrite);
                return (existing, tokenFile, false);
            }
        }

        var generated = Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();
        File.WriteAllText(tokenFile, generated + Environment.NewLine);
        TrySetUnixMode(tokenFile, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        return (generated, tokenFile, true);
    }

    private static void TrySetUnixMode(string path, UnixFileMode mode)
    {
        if (OperatingSystem.IsWindows()) return;
        try
        {
            File.SetUnixFileMode(path, mode);
        }
        catch
        {
        }
    }

    private static void PrintStartupBanner(
        string planTag,
        string tradingMode,
        string urls,
        bool reqLocalAuth,
        string adminToken,
        string? tokenPath,
        bool tokenGenerated)
    {
        Console.WriteLine("==============================================================================");
        Console.WriteLine($"AiTrade [{planTag}] · Dual-Engine Bitget V2 Auto-Trading System");
        Console.WriteLine("Free & Open Source by advast · 可闻奇门 (https://ace.lc) | 永久免费开源 · 严禁倒卖（付费购得请立即退款举报） | Anthropic/Claude Prohibited");
        Console.WriteLine($"Mode: {tradingMode} | AuthRequired: {reqLocalAuth} | Listen: {urls}");
        if (!string.IsNullOrEmpty(tokenPath))
        {
            var state = tokenGenerated ? "Auto-generated" : "Loaded";
            Console.WriteLine($"Admin Token ({state}): {adminToken}");
            Console.WriteLine($"Admin Token File (0600): {tokenPath}");
            Console.WriteLine("Note: Set AITRADE_ADMIN_TOKEN in .env to override. Keep this token private!");
        }
        else if (!string.IsNullOrEmpty(adminToken))
        {
            Console.WriteLine("Admin Token: Loaded from AITRADE_ADMIN_TOKEN environment / .env");
        }
        Console.WriteLine("==============================================================================");
    }

    private static void MapEndpoints(WebApplication app, string adminToken, bool reqLocalAuth)
    {
        app.MapGet("/health", (PortfolioEngine eng) =>
        {
            var s = eng.GetSnapshot();
            return Results.Ok(new
            {
                ok = true,
                plan_tag = s.PlanTag,
                status = s.EngineStatus,
                time_utc = DateTime.UtcNow.ToString("O")
            });
        });

        app.MapGet("/api/auth/status", (HttpContext ctx) =>
        {
            var ok = IsAuthorized(ctx, adminToken, reqLocalAuth, out _, out _);
            return Results.Ok(new
            {
                authenticated = ok,
                token_configured = !string.IsNullOrEmpty(adminToken),
                is_local = IsLoopbackRequest(ctx)
            });
        });

        app.MapPost("/api/auth/login", (AuthLoginDto dto, HttpContext ctx) =>
        {
            if (string.IsNullOrEmpty(adminToken))
            {
                return IsLoopbackRequest(ctx) && !reqLocalAuth
                    ? Results.Ok(new { ok = true })
                    : Results.Json(new { ok = false, error = "未配置 AITRADE_ADMIN_TOKEN，拒绝远端登录" }, statusCode: 403);
            }
            if (!ConstantEquals(dto.Token, adminToken))
            {
                return Results.Json(new { ok = false, error = "管理令牌错误" }, statusCode: 401);
            }
            var sig = ComputeCookieSig(adminToken);
            ctx.Response.Cookies.Append(CookieName, sig, new CookieOptions
            {
                HttpOnly = true,
                SameSite = SameSiteMode.Strict,
                Path = "/",
                MaxAge = TimeSpan.FromDays(7)
            });
            return Results.Ok(new { ok = true });
        });

        app.MapPost("/api/auth/logout", (HttpContext ctx) =>
        {
            ctx.Response.Cookies.Delete(CookieName, new CookieOptions { Path = "/" });
            return Results.Ok(new { ok = true });
        });

        app.MapGet("/api/status", (PortfolioEngine eng) => Results.Ok(eng.GetSnapshot()));

        app.MapGet("/api/stream", async (HttpContext ctx, PortfolioEngine eng, SseSnapshotHub hub) =>
        {
            ctx.Response.Headers.ContentType = "text/event-stream; charset=utf-8";
            ctx.Response.Headers.CacheControl = "no-cache";
            ctx.Response.Headers.Connection = "keep-alive";

            var (id, reader) = hub.Subscribe();
            try
            {
                var init = JsonSerializer.Serialize(eng.GetSnapshot());
                await ctx.Response.WriteAsync($"event: snapshot\ndata: {init}\n\n", ctx.RequestAborted);
                await ctx.Response.Body.FlushAsync(ctx.RequestAborted);

                await foreach (var payload in reader.ReadAllAsync(ctx.RequestAborted))
                {
                    await ctx.Response.WriteAsync($"event: snapshot\ndata: {payload}\n\n", ctx.RequestAborted);
                    await ctx.Response.Body.FlushAsync(ctx.RequestAborted);
                }
            }
            catch (OperationCanceledException)
            {
            }
            finally
            {
                hub.Unsubscribe(id);
            }
        });

        app.MapPost("/api/mode", async (ModeSwitchDto dto, PortfolioEngine eng, CancellationToken ct) =>
        {
            try
            {
                var (ok, msg) = await eng.SetTradingModeAsync(dto.Mode, ct);
                return Results.Ok(new { ok, message = msg, snapshot = eng.GetSnapshot() });
            }
            catch (Exception ex)
            {
                return Results.BadRequest(new { ok = false, error = ex.Message });
            }
        });

        app.MapPost("/api/credentials", async (SaveCredentialsDto dto, PortfolioEngine eng, CancellationToken ct) =>
        {
            try
            {
                var creds = new BitgetCredentials(dto.BaseUrl, dto.ApiKey.Trim(), dto.SecretKey.Trim(), dto.Passphrase.Trim(), dto.PapTrading);
                var (ok, msg) = await eng.SaveCredentialsAsync(creds, dto.ActivateLive, ct);
                return ok ? Results.Ok(new { ok = true, message = msg, snapshot = eng.GetSnapshot() })
                          : Results.BadRequest(new { ok = false, error = msg });
            }
            catch (Exception ex)
            {
                return Results.BadRequest(new { ok = false, error = ex.Message });
            }
        });

        app.MapPost("/api/preflight", async (PortfolioEngine eng, CancellationToken ct) =>
        {
            try
            {
                var (ok, msg) = await eng.PreflightAndActivateLiveAsync(ct);
                return ok ? Results.Ok(new { ok = true, message = msg, snapshot = eng.GetSnapshot() })
                          : Results.BadRequest(new { ok = false, error = msg });
            }
            catch (Exception ex)
            {
                return Results.BadRequest(new { ok = false, error = ex.Message });
            }
        });

        app.MapPost("/api/config", async (RuntimeConfig patch, PortfolioEngine eng, CancellationToken ct) =>
        {
            var (ok, msg) = await eng.UpdateConfigAsync(patch, ct);
            return ok ? Results.Ok(new { ok = true, message = msg, snapshot = eng.GetSnapshot() })
                      : Results.BadRequest(new { ok = false, error = msg });
        });

        app.MapPost("/api/symbols/toggle", async (SymbolToggleDto dto, PortfolioEngine eng, CancellationToken ct) =>
        {
            try
            {
                await eng.SetSymbolEnabledAsync(dto.Symbol, dto.Enabled, ct);
                return Results.Ok(new { ok = true, snapshot = eng.GetSnapshot() });
            }
            catch (Exception ex)
            {
                return Results.BadRequest(new { ok = false, error = ex.Message });
            }
        });

        app.MapPost("/api/symbols/pin", async (SymbolPinDto dto, PortfolioEngine eng, CancellationToken ct) =>
        {
            try
            {
                await eng.SetSymbolPinnedAsync(dto.Symbol, dto.Pinned, ct);
                return Results.Ok(new { ok = true, snapshot = eng.GetSnapshot() });
            }
            catch (Exception ex)
            {
                return Results.BadRequest(new { ok = false, error = ex.Message });
            }
        });

        app.MapPost("/api/leaders/scan", async (PortfolioEngine eng, CancellationToken ct) =>
        {
            var (ok, msg) = await eng.ScanAndRotateLeadersAsync(force: true, ct);
            return ok ? Results.Ok(new { ok = true, message = msg, snapshot = eng.GetSnapshot() })
                      : Results.BadRequest(new { ok = false, error = msg, snapshot = eng.GetSnapshot() });
        });

        app.MapPost("/api/symbols/cooldown/clear", async (SymbolNameDto dto, PortfolioEngine eng, CancellationToken ct) =>
        {
            await eng.ClearCooldownAsync(dto.Symbol, ct);
            return Results.Ok(new { ok = true, snapshot = eng.GetSnapshot() });
        });

        app.MapPost("/api/symbols/add", async (SymbolNameDto dto, PortfolioEngine eng, CancellationToken ct) =>
        {
            var (ok, msg) = await eng.AddSymbolAsync(dto.Symbol, ct);
            return ok ? Results.Ok(new { ok = true, message = msg, snapshot = eng.GetSnapshot() })
                      : Results.BadRequest(new { ok = false, error = msg });
        });

        app.MapPost("/api/symbols/remove", async (SymbolNameDto dto, PortfolioEngine eng, CancellationToken ct) =>
        {
            var (ok, msg) = await eng.RemoveSymbolAsync(dto.Symbol, ct);
            return ok ? Results.Ok(new { ok = true, message = msg, snapshot = eng.GetSnapshot() })
                      : Results.BadRequest(new { ok = false, error = msg });
        });

        app.MapPost("/api/trade/preview", async (ManualOrderRequest req, PortfolioEngine eng, CancellationToken ct) =>
        {
            var res = await eng.PreviewManualOrderAsync(req, ct);
            return res.Ok ? Results.Ok(res) : Results.BadRequest(res);
        });

        app.MapPost("/api/trade/open", async (ManualOrderRequest req, PortfolioEngine eng, CancellationToken ct) =>
        {
            var res = await eng.ManualOpenAsync(req, ct);
            return res.Ok
                ? Results.Ok(new { ok = true, preview = res, snapshot = eng.GetSnapshot() })
                : Results.BadRequest(new { ok = false, error = res.Error, preview = res });
        });

        app.MapPost("/api/position/close", async (ClosePositionDto dto, PortfolioEngine eng, CancellationToken ct) =>
        {
            var (ok, msg) = await eng.ManualCloseAsync(dto.Symbol, dto.Ratio, dto.Reason, ct);
            return ok ? Results.Ok(new { ok = true, message = msg, snapshot = eng.GetSnapshot() })
                      : Results.BadRequest(new { ok = false, error = msg });
        });

        app.MapPost("/api/position/tpsl", async (UpdateTpslDto dto, PortfolioEngine eng, CancellationToken ct) =>
        {
            var (ok, msg) = await eng.UpdatePositionTpslAsync(dto.Symbol, dto.StopLoss, dto.TakeProfit, dto.MoveToBreakeven, ct);
            return ok ? Results.Ok(new { ok = true, message = msg, snapshot = eng.GetSnapshot() })
                      : Results.BadRequest(new { ok = false, error = msg });
        });

        app.MapPost("/api/position/reverse", async (ReversePositionDto dto, PortfolioEngine eng, CancellationToken ct) =>
        {
            var (ok, msg, opened) = await eng.ManualReverseAsync(dto.Symbol, dto.RiskPct, ct);
            return ok ? Results.Ok(new { ok = true, message = msg, preview = opened, snapshot = eng.GetSnapshot() })
                      : Results.BadRequest(new { ok = false, error = msg, preview = opened });
        });

        app.MapPost("/api/position/auto-manage", async (AutoManageDto dto, PortfolioEngine eng, CancellationToken ct) =>
        {
            var (ok, msg) = await eng.SetPositionAutoManageAsync(dto.Symbol, dto.AutoManage, ct);
            return ok ? Results.Ok(new { ok = true, message = msg, snapshot = eng.GetSnapshot() })
                      : Results.BadRequest(new { ok = false, error = msg });
        });

        app.MapPost("/api/orders/cancel", async (CancelOrderDto dto, PortfolioEngine eng, CancellationToken ct) =>
        {
            var (ok, msg) = await eng.CancelPendingOrderAsync(dto.Symbol, dto.OrderId, dto.PlanType, ct);
            return ok ? Results.Ok(new { ok = true, message = msg, snapshot = eng.GetSnapshot() })
                      : Results.BadRequest(new { ok = false, error = msg });
        });

        app.MapPost("/api/risk/kill-switch", async (KillSwitchDto dto, PortfolioEngine eng, CancellationToken ct) =>
        {
            var (ok, msg) = await eng.TriggerKillSwitchAsync(dto.CloseAll, ct);
            return ok ? Results.Ok(new { ok = true, message = msg, snapshot = eng.GetSnapshot() })
                      : Results.BadRequest(new { ok = false, error = msg });
        });

        app.MapPost("/api/risk/reset", async (ResetBreakersDto dto, PortfolioEngine eng, CancellationToken ct) =>
        {
            var (ok, msg) = await eng.ResetBreakersAsync(dto.RebaselinePeak, ct);
            return Results.Ok(new { ok, message = msg, snapshot = eng.GetSnapshot() });
        });

        app.MapGet("/api/journal", (PortfolioEngine eng, int? limit) => Results.Ok(eng.GetJournal(limit ?? 100)));
        app.MapGet("/api/logs", (PortfolioEngine eng, int? limit) => Results.Ok(eng.GetLogs(limit ?? 200)));
    }

    private static bool IsLoopbackRequest(HttpContext ctx)
    {
        var remote = ctx.Connection.RemoteIpAddress;
        if (remote is null || !IPAddress.IsLoopback(remote)) return false;

        if (ctx.Request.Headers.TryGetValue("X-Forwarded-For", out var xffValues))
        {
            foreach (var rawHeader in xffValues)
            {
                if (string.IsNullOrWhiteSpace(rawHeader)) return false;
                var parts = rawHeader.Split(',');
                foreach (var rawPart in parts)
                {
                    var trimmed = rawPart.Trim();
                    if (string.IsNullOrEmpty(trimmed) || !TryParseLoopbackAddress(trimmed))
                    {
                        return false;
                    }
                }
            }
        }

        if (!CheckHeaderLoopbackOnly(ctx.Request.Headers, "X-Real-IP")) return false;
        if (!CheckHeaderLoopbackOnly(ctx.Request.Headers, "CF-Connecting-IP")) return false;

        if (ctx.Request.Headers.TryGetValue("Forwarded", out var forwardedValues))
        {
            foreach (var rawHeader in forwardedValues)
            {
                if (string.IsNullOrWhiteSpace(rawHeader)) return false;
                var segments = rawHeader.Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                var sawFor = false;
                foreach (var seg in segments)
                {
                    if (!seg.StartsWith("for=", StringComparison.OrdinalIgnoreCase)) continue;
                    sawFor = true;
                    var val = seg[4..].Trim().Trim('"');
                    if (val.Equals("unknown", StringComparison.OrdinalIgnoreCase) || val.StartsWith('_') || !TryParseLoopbackAddress(val))
                    {
                        return false;
                    }
                }
                if (!sawFor) return false;
            }
        }

        return true;
    }

    private static bool CheckHeaderLoopbackOnly(IHeaderDictionary headers, string headerName)
    {
        if (!headers.TryGetValue(headerName, out var values)) return true;
        foreach (var raw in values)
        {
            if (string.IsNullOrWhiteSpace(raw)) return false;
            foreach (var part in raw.Split(','))
            {
                if (!TryParseLoopbackAddress(part.Trim())) return false;
            }
        }
        return true;
    }

    private static bool TryParseLoopbackAddress(string candidate)
    {
        if (string.IsNullOrWhiteSpace(candidate)) return false;
        var s = candidate.Trim();
        if (s.StartsWith('['))
        {
            var end = s.IndexOf(']');
            if (end <= 1) return false;
            s = s[1..end];
        }
        else if (s.Count(c => c == ':') == 1)
        {
            var colon = s.IndexOf(':');
            s = s[..colon];
        }
        return IPAddress.TryParse(s, out var ip) && IPAddress.IsLoopback(ip);
    }

    private static bool IsAuthorized(HttpContext ctx, string adminToken, bool reqLocalAuth, out int statusCode, out string error)
    {
        if (!reqLocalAuth && IsLoopbackRequest(ctx))
        {
            statusCode = 200;
            error = string.Empty;
            return true;
        }
        if (string.IsNullOrEmpty(adminToken))
        {
            statusCode = 403;
            error = "非本机请求需要鉴权：请在 .env 中配置 AITRADE_ADMIN_TOKEN 后重启，或使用 SSH 隧道访问 http://127.0.0.1:8098";
            return false;
        }
        var auth = ctx.Request.Headers.Authorization.ToString();
        if (auth.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            var candidate = auth[7..].Trim();
            if (ConstantEquals(candidate, adminToken))
            {
                statusCode = 200;
                error = string.Empty;
                return true;
            }
        }
        if (ctx.Request.Cookies.TryGetValue(CookieName, out var cookieVal))
        {
            var expected = ComputeCookieSig(adminToken);
            if (ConstantEquals(cookieVal, expected))
            {
                statusCode = 200;
                error = string.Empty;
                return true;
            }
        }
        statusCode = 401;
        error = "需要管理员令牌认证";
        return false;
    }

    private static string ComputeCookieSig(string token)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes("aitrade-plana-session:" + token));
        return Convert.ToHexString(hash);
    }

    private static bool ConstantEquals(string a, string b)
    {
        var ba = Encoding.UTF8.GetBytes(a);
        var bb = Encoding.UTF8.GetBytes(b);
        return ba.Length == bb.Length && CryptographicOperations.FixedTimeEquals(ba, bb);
    }
}

public sealed class EngineHostedService : BackgroundService
{
    private readonly PortfolioEngine _engine;

    public EngineHostedService(PortfolioEngine engine) => _engine = engine;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await _engine.StartAsync(stoppingToken).ConfigureAwait(false);
    }
}
