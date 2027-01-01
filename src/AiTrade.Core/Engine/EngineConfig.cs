using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using AiTrade.Core.Bitget;
using AiTrade.Core.Strategy;

namespace AiTrade.Core.Engine;

public sealed class SymbolToggle
{
    [JsonPropertyName("symbol")] public string Symbol { get; set; } = string.Empty;
    [JsonPropertyName("enabled")] public bool Enabled { get; set; } = true;
    [JsonPropertyName("pinned")] public bool Pinned { get; set; }
    [JsonPropertyName("engine_role")] public string EngineRole { get; set; } = string.Empty; // "" | "leader_long" | "leader_short" | "lssb"
}

public sealed class LeaderRotationConfig
{
    public static List<string> DefaultBlacklist() =>
    [
        "USDCUSDT", "FDUSDUSDT", "USDEUSDT", "DAIUSDT", "TUSDUSDT",
        "PYUSDUSDT", "EURUSDT", "XAUTUSDT", "PAXGUSDT"
    ];

    [JsonPropertyName("enabled")] public bool Enabled { get; set; } = true;
    [JsonPropertyName("direction_mode")] public string DirectionMode { get; set; } = "gainers_only"; // gainers_only | bidir_breadth | combo_lssb
    [JsonPropertyName("scan_interval_min")] public int ScanIntervalMin { get; set; } = 15;
    [JsonPropertyName("top_n")] public int TopN { get; set; } = 6;
    [JsonPropertyName("min_volume_24h_usdt")] public double MinVolume24hUsdt { get; set; } = 3_000_000.0;
    [JsonPropertyName("min_change_24h")] public double MinChange24h { get; set; } = 0.04;
    [JsonPropertyName("max_tick_bps")] public double MaxTickBps { get; set; } = 15.0;
    [JsonPropertyName("max_spread_bps")] public double MaxSpreadBps { get; set; } = 25.0;
    [JsonPropertyName("exclude_rwa")] public bool ExcludeRwa { get; set; } = true;
    [JsonPropertyName("bull_breadth_min")] public double BullBreadthMin { get; set; } = 0.55;
    [JsonPropertyName("bear_breadth_max")] public double BearBreadthMax { get; set; } = 0.45;
    [JsonPropertyName("use_btc_4h_gate")] public bool UseBtc4hGate { get; set; } = true;
    [JsonPropertyName("lssb_top_liquid_n")] public int LssbTopLiquidN { get; set; } = 6;
    [JsonPropertyName("lssb_min_vol_usdt")] public double LssbMinVolUsdt { get; set; } = 10_000_000.0;
    [JsonPropertyName("lssb_max_tick_bps")] public double LssbMaxTickBps { get; set; } = 3.5;
    [JsonPropertyName("blacklist")] public List<string> Blacklist { get; set; } = DefaultBlacklist();

    public LeaderRotationConfig CloneWithDefaults()
    {
        var bl = (Blacklist ?? DefaultBlacklist())
            .Select(s => s?.Trim().ToUpperInvariant() ?? string.Empty)
            .Where(s => s.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        var dm = (DirectionMode ?? "gainers_only").Trim().ToLowerInvariant();
        if (dm is not ("gainers_only" or "bidir_breadth" or "combo_lssb")) dm = "gainers_only";
        return new LeaderRotationConfig
        {
            Enabled = Enabled,
            DirectionMode = dm,
            ScanIntervalMin = ScanIntervalMin >= 1 ? ScanIntervalMin : 15,
            TopN = TopN is >= 1 and <= 20 ? TopN : 6,
            MinVolume24hUsdt = MinVolume24hUsdt >= 0 ? MinVolume24hUsdt : 3_000_000.0,
            MinChange24h = MinChange24h >= 0 ? MinChange24h : 0.04,
            MaxTickBps = MaxTickBps > 0 ? MaxTickBps : 15.0,
            MaxSpreadBps = MaxSpreadBps > 0 ? MaxSpreadBps : 25.0,
            ExcludeRwa = ExcludeRwa,
            BullBreadthMin = BullBreadthMin is >= 0.0 and <= 1.0 ? BullBreadthMin : 0.55,
            BearBreadthMax = BearBreadthMax is >= 0.0 and <= 1.0 ? BearBreadthMax : 0.45,
            UseBtc4hGate = UseBtc4hGate,
            LssbTopLiquidN = LssbTopLiquidN is >= 1 and <= 16 ? LssbTopLiquidN : 6,
            LssbMinVolUsdt = LssbMinVolUsdt > 0 ? LssbMinVolUsdt : 10_000_000.0,
            LssbMaxTickBps = LssbMaxTickBps > 0 ? LssbMaxTickBps : 3.5,
            Blacklist = bl
        };
    }
}

public sealed class RuntimeConfig
{
    [JsonPropertyName("plan_tag")] public string PlanTag { get; set; } = "Plan-A";
    [JsonPropertyName("trading_mode")] public string TradingMode { get; set; } = "live"; // live | dry_run
    [JsonPropertyName("dry_equity")] public double DryEquity { get; set; } = 1000.0;
    [JsonPropertyName("product_type")] public string ProductType { get; set; } = "USDT-FUTURES";
    [JsonPropertyName("margin_coin")] public string MarginCoin { get; set; } = "USDT";
    [JsonPropertyName("margin_mode")] public string MarginMode { get; set; } = "crossed";
    [JsonPropertyName("leverage")] public int Leverage { get; set; } = 4;
    [JsonPropertyName("bar_interval")] public string BarInterval { get; set; } = "15m";
    [JsonPropertyName("poll_seconds")] public int PollSeconds { get; set; } = 10;
    [JsonPropertyName("ticker_seconds")] public int TickerSeconds { get; set; } = 3;
    [JsonPropertyName("fee_rate")] public double FeeRate { get; set; } = 0.0006;
    [JsonPropertyName("exchange_stop_loss")] public bool ExchangeStopLoss { get; set; } = true;

    [JsonPropertyName("max_total_notional")] public double MaxTotalNotional { get; set; } = 4.0;
    [JsonPropertyName("max_symbol_notional")] public double MaxSymbolNotional { get; set; } = 2.0;
    [JsonPropertyName("max_open_positions")] public int MaxOpenPositions { get; set; }
    [JsonPropertyName("risk_pct")] public double RiskPct { get; set; } = 0.02;
    [JsonPropertyName("daily_loss_pct")] public double DailyLossPct { get; set; } = 0.08;
    [JsonPropertyName("loss_cooloff_min")] public int LossCooloffMin { get; set; } = 120;
    [JsonPropertyName("max_dd_pct")] public double MaxDdPct { get; set; } = 0.42;

    [JsonPropertyName("strategy_type")] public string StrategyType { get; set; } = "leader_2h15m"; // leader_2h15m | lssb
    [JsonPropertyName("leader")] public LeaderParams Leader { get; set; } = LeaderParams.Default();
    [JsonPropertyName("auto_leader")] public LeaderRotationConfig AutoLeader { get; set; } = new();
    [JsonPropertyName("strategy")] public LssbParams Strategy { get; set; } = LssbParams.DefaultLssbParams();
    [JsonPropertyName("symbols")] public List<SymbolToggle> Symbols { get; set; } =
    [
        new() { Symbol = "AVAXUSDT", Enabled = true },
        new() { Symbol = "SOLUSDT", Enabled = true },
        new() { Symbol = "ZECUSDT", Enabled = true }
    ];
    [JsonPropertyName("storage_dir")] public string StorageDir { get; set; } = "storage";

    [JsonIgnore] public bool IsLeaderStrategy => !string.Equals(StrategyType?.Trim(), "lssb", StringComparison.OrdinalIgnoreCase);

    public RuntimeConfig Clone()
    {
        var json = JsonSerializer.Serialize(this);
        return JsonSerializer.Deserialize<RuntimeConfig>(json)!;
    }

    public void Normalize()
    {
        PlanTag = string.IsNullOrWhiteSpace(PlanTag) ? "Plan-A" : PlanTag.Trim();
        TradingMode = string.Equals(TradingMode?.Trim(), "dry_run", StringComparison.OrdinalIgnoreCase)
            ? "dry_run"
            : "live";
        if (string.IsNullOrWhiteSpace(ProductType)) ProductType = "USDT-FUTURES";
        if (string.IsNullOrWhiteSpace(MarginCoin)) MarginCoin = "USDT";
        MarginMode = string.Equals(MarginMode?.Trim(), "isolated", StringComparison.OrdinalIgnoreCase)
            ? "isolated"
            : "crossed";
        if (string.IsNullOrWhiteSpace(BarInterval)) BarInterval = "15m";
        if (PollSeconds < 5) PollSeconds = 10;
        if (TickerSeconds < 2) TickerSeconds = 3;
        if (FeeRate <= 0) FeeRate = 0.0006;
        if (string.IsNullOrWhiteSpace(StorageDir)) StorageDir = "storage";

        StrategyType = string.Equals(StrategyType?.Trim(), "lssb", StringComparison.OrdinalIgnoreCase)
            ? "lssb"
            : "leader_2h15m";
        Leader = (Leader ?? LeaderParams.Default()).CloneWithDefaults();
        AutoLeader = (AutoLeader ?? new LeaderRotationConfig()).CloneWithDefaults();
        Strategy = (Strategy ?? LssbParams.DefaultLssbParams()).CloneWithDefaults();

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var cleanSyms = new List<SymbolToggle>();
        foreach (var s in Symbols ?? [])
        {
            var code = s.Symbol.Trim().ToUpperInvariant();
            if (string.IsNullOrEmpty(code) || !seen.Add(code)) continue;
            var role = (s.EngineRole ?? string.Empty).Trim().ToLowerInvariant();
            if (role is not ("" or "leader_long" or "leader_short" or "lssb")) role = string.Empty;
            cleanSyms.Add(new SymbolToggle { Symbol = code, Enabled = s.Enabled, Pinned = s.Pinned, EngineRole = role });
        }
        Symbols = cleanSyms;
    }

    public void ValidateOrThrow()
    {
        Normalize();
        if (DryEquity <= 0) throw new ArgumentException("DryEquity 必须大于 0");
        if (Leverage is < 1 or > 50) throw new ArgumentException($"杠杆倍数 {Leverage} 超出 [1, 50] 范围");
        if (MaxTotalNotional is < 0.1 or > 10.0) throw new ArgumentException($"总名义杠杆上限 {MaxTotalNotional} 超出 [0.1, 10.0]");
        if (MaxSymbolNotional is < 0.1 or > 10.0) throw new ArgumentException($"单币名义上限 {MaxSymbolNotional} 超出 [0.1, 10.0]");
        if (MaxOpenPositions is < 0 or > 20) throw new ArgumentException($"最大同时持仓笔数 {MaxOpenPositions} 超出 [0, 20]（0 表示不限）");
        if (RiskPct is < 0 or > 0.20) throw new ArgumentException($"单笔风险比例 {RiskPct:P2} 超出 [0%, 20%]");
        if (DailyLossPct is < 0 or > 0.50) throw new ArgumentException($"日内止损熔断比例 {DailyLossPct:P2} 超出 [0%, 50%]");
        if (LossCooloffMin is < 0 or > 10080) throw new ArgumentException($"冷却分钟数 {LossCooloffMin} 超出 [0, 10080]");
        if (MaxDdPct is < 0 or > 0.90) throw new ArgumentException($"总回撤熔断比例 {MaxDdPct:P2} 超出 [0%, 90%]");
        _ = PreparedLssb.ParseBarIntervalMs(BarInterval);
        if (Strategy.Mode is not ("trap" or "breakout" or "hybrid"))
            throw new ArgumentException($"策略模式 {Strategy.Mode} 必须为 trap | breakout | hybrid");
        if (Strategy.ShortTrapStyle is not ("2bar" or "climax"))
            throw new ArgumentException($"空头诱多模式 {Strategy.ShortTrapStyle} 必须为 2bar | climax");
        if (Leader.MinStopPct >= Leader.MaxStopPct)
            throw new ArgumentException($"龙头策略最小止损比例 {Leader.MinStopPct:P2} 必须小于最大止损比例 {Leader.MaxStopPct:P2}");
        if (Leader.LossStreakTrigger is < 0 or > 20)
            throw new ArgumentException($"龙头连亏降险触发笔数 {Leader.LossStreakTrigger} 超出 [0, 20]");
        if (Leader.LossStreakHours is < 1 or > 720)
            throw new ArgumentException($"龙头连亏降险持续小时数 {Leader.LossStreakHours} 超出 [1, 720]");
        if (Leader.LossStreakRiskMult is <= 0.0 or > 1.0)
            throw new ArgumentException($"龙头连亏风险缩放系数 {Leader.LossStreakRiskMult:F2} 必须在 (0, 1.0] 范围内");
        if (AutoLeader.TopN is < 1 or > 20)
            throw new ArgumentException($"自动轮换数量 TopN={AutoLeader.TopN} 超出 [1, 20]");
        if (Symbols.Count == 0 && !AutoLeader.Enabled)
            throw new ArgumentException("至少需要保留 1 个交易标的");
    }
}

public static class ConfigStore
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    public static Dictionary<string, string> LoadDotEnv(string? envPath)
    {
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        if (string.IsNullOrWhiteSpace(envPath) || !File.Exists(envPath)) return map;
        foreach (var rawLine in File.ReadAllLines(envPath))
        {
            var line = rawLine.Trim();
            if (line.Length == 0 || line.StartsWith('#')) continue;
            var eq = line.IndexOf('=');
            if (eq <= 0) continue;
            var key = line[..eq].Trim();
            var val = line[(eq + 1)..].Trim();
            if (val.Length >= 2 && ((val.StartsWith('"') && val.EndsWith('"')) || (val.StartsWith('\'') && val.EndsWith('\''))))
            {
                val = val[1..^1];
            }
            map[key] = val;
        }
        return map;
    }

    public static RuntimeConfig LoadRuntimeConfig(string defaultConfigPath, string baseDir)
    {
        RuntimeConfig cfg;
        if (File.Exists(defaultConfigPath))
        {
            var raw = File.ReadAllText(defaultConfigPath);
            cfg = JsonSerializer.Deserialize<RuntimeConfig>(raw, JsonOpts) ?? new RuntimeConfig();
        }
        else
        {
            cfg = new RuntimeConfig();
        }

        var resolvedStorage = Path.IsPathRooted(cfg.StorageDir)
            ? cfg.StorageDir
            : Path.GetFullPath(Path.Combine(baseDir, cfg.StorageDir));

        var overridePath = Path.Combine(resolvedStorage, "runtime_config.json");
        if (File.Exists(overridePath))
        {
            var raw = File.ReadAllText(overridePath);
            var ov = JsonSerializer.Deserialize<RuntimeConfig>(raw, JsonOpts);
            if (ov is not null)
            {
                cfg = ov;
                if (string.IsNullOrWhiteSpace(cfg.StorageDir)) cfg.StorageDir = resolvedStorage;
            }
        }

        cfg.StorageDir = Path.IsPathRooted(cfg.StorageDir)
            ? cfg.StorageDir
            : Path.GetFullPath(Path.Combine(baseDir, cfg.StorageDir));
        Directory.CreateDirectory(cfg.StorageDir);
        cfg.ValidateOrThrow();
        return cfg;
    }

    public static void SaveRuntimeConfigAtomic(RuntimeConfig cfg)
    {
        cfg.ValidateOrThrow();
        Directory.CreateDirectory(cfg.StorageDir);
        var target = Path.Combine(cfg.StorageDir, "runtime_config.json");
        var tmp = Path.Combine(cfg.StorageDir, $".runtime_config.{Guid.NewGuid():N}.tmp");
        File.WriteAllText(tmp, JsonSerializer.Serialize(cfg, JsonOpts));
        File.Move(tmp, target, overwrite: true);
    }

    public static BitgetCredentials LoadCredentials(string storageDir, IReadOnlyDictionary<string, string>? dotEnv = null)
    {
        var credFile = Path.Combine(storageDir, "secrets", "credentials.json");
        if (File.Exists(credFile))
        {
            try
            {
                var c = JsonSerializer.Deserialize<BitgetCredentials>(File.ReadAllText(credFile), JsonOpts);
                if (c is not null && c.IsConfigured)
                {
                    return c with { BaseUrl = c.NormalizedBaseUrl };
                }
            }
            catch
            {
                // fall back to environment variables if file is corrupted
            }
        }

        string ReadVar(string name)
        {
            var envVal = Environment.GetEnvironmentVariable(name);
            if (!string.IsNullOrWhiteSpace(envVal)) return envVal.Trim();
            return dotEnv is not null && dotEnv.TryGetValue(name, out var dv) ? dv.Trim() : string.Empty;
        }

        var papRaw = ReadVar("BITGET_PAPTRADING");
        var pap = int.TryParse(papRaw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var pv) ? pv : 0;
        var baseUrl = ReadVar("BITGET_BASE_URL");
        return new BitgetCredentials(
            string.IsNullOrWhiteSpace(baseUrl) ? "https://api.bitget.com" : baseUrl,
            ReadVar("BITGET_API_KEY"),
            ReadVar("BITGET_SECRET_KEY"),
            ReadVar("BITGET_PASSPHRASE"),
            pap);
    }

    public static void SaveCredentialsSecure(string storageDir, BitgetCredentials creds)
    {
        var secretsDir = Path.Combine(storageDir, "secrets");
        Directory.CreateDirectory(secretsDir);
        if (OperatingSystem.IsLinux())
        {
            File.SetUnixFileMode(secretsDir, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        var target = Path.Combine(secretsDir, "credentials.json");
        var tmp = Path.Combine(secretsDir, $".credentials.{Guid.NewGuid():N}.tmp");
        var clean = creds with { BaseUrl = creds.NormalizedBaseUrl };
        File.WriteAllText(tmp, JsonSerializer.Serialize(clean, JsonOpts));
        if (OperatingSystem.IsLinux())
        {
            File.SetUnixFileMode(tmp, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
        File.Move(tmp, target, overwrite: true);
    }
}
