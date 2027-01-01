using System.Text.Json;
using System.Text.Json.Serialization;
using AiTrade.Core.Bitget;
using AiTrade.Core.Strategy;

namespace AiTrade.Core.Engine;

public sealed class ManagedPositionState
{
    [JsonPropertyName("symbol")] public string Symbol { get; set; } = string.Empty;
    [JsonPropertyName("side")] public string Side { get; set; } = "long"; // long | short
    [JsonPropertyName("size")] public double Size { get; set; }
    [JsonPropertyName("entry")] public double Entry { get; set; }
    [JsonPropertyName("stop")] public double Stop { get; set; }
    [JsonPropertyName("tp")] public double Tp { get; set; }
    [JsonPropertyName("peak")] public double Peak { get; set; }
    [JsonPropertyName("initial_stop_dist")] public double InitialStopDist { get; set; }
    [JsonPropertyName("last_ratchet_utc")] public string LastRatchetUtc { get; set; } = string.Empty;
    [JsonPropertyName("stop_effective_bar_ts")] public long StopEffectiveBarTs { get; set; }
    [JsonPropertyName("mode")] public string Mode { get; set; } = string.Empty;
    [JsonPropertyName("entry_bar_ts")] public long EntryBarTs { get; set; }
    [JsonPropertyName("bars_since_entry")] public int BarsSinceEntry { get; set; }
    [JsonPropertyName("fee_cost")] public double FeeCost { get; set; }
    [JsonPropertyName("auto_manage")] public bool AutoManage { get; set; } = true;
    [JsonPropertyName("manual_origin")] public bool ManualOrigin { get; set; }
    [JsonPropertyName("protective_stop_verified")] public bool ProtectiveStopVerified { get; set; }
    [JsonPropertyName("entry_at_utc")] public string EntryAtUtc { get; set; } = string.Empty;

    [JsonIgnore] public PositionSide SideEnum => PositionSideExtensions.ParseSide(Side);

    public double UnrealizedPnl(double mark)
    {
        if (mark <= 0 || Entry <= 0 || Size <= 0) return 0;
        return SideEnum == PositionSide.Long ? (mark - Entry) * Size : (Entry - mark) * Size;
    }

    public double Notional(double mark)
    {
        var px = mark > 0 ? mark : Entry;
        return Size * px;
    }
}

public sealed class PendingSignalState
{
    [JsonPropertyName("side")] public string Side { get; set; } = string.Empty;
    [JsonPropertyName("mode")] public string Mode { get; set; } = string.Empty;
    [JsonPropertyName("atr_1h")] public double Atr1H { get; set; }
    [JsonPropertyName("stop_atr_mult")] public double StopAtrMult { get; set; }
    [JsonPropertyName("min_stop_pct")] public double MinStopPct { get; set; }
    [JsonPropertyName("max_stop_pct")] public double MaxStopPct { get; set; }
    [JsonPropertyName("client_oid")] public string ClientOid { get; set; } = string.Empty;
    [JsonPropertyName("bar_ts")] public long BarTs { get; set; }

    public LssbSignal ToSignal() => new(
        PositionSideExtensions.ParseSide(Side), Mode, Atr1H, StopAtrMult, MinStopPct, MaxStopPct, Mode);
}

public sealed class SymbolRuntimeState
{
    [JsonPropertyName("symbol")] public string Symbol { get; set; } = string.Empty;
    [JsonPropertyName("last_bar_ts")] public long LastBarTs { get; set; }
    [JsonPropertyName("cooldown_bars")] public int CooldownBars { get; set; }
    [JsonPropertyName("cooldown_until_ms")] public long CooldownUntilMs { get; set; }
    [JsonPropertyName("position")] public ManagedPositionState? Position { get; set; }
    [JsonPropertyName("pending")] public PendingSignalState? Pending { get; set; }
}

public sealed class DryLimitOrder
{
    [JsonPropertyName("order_id")] public string OrderId { get; set; } = string.Empty;
    [JsonPropertyName("symbol")] public string Symbol { get; set; } = string.Empty;
    [JsonPropertyName("side")] public string Side { get; set; } = "long";
    [JsonPropertyName("price")] public double Price { get; set; }
    [JsonPropertyName("qty")] public double Qty { get; set; }
    [JsonPropertyName("stop")] public double Stop { get; set; }
    [JsonPropertyName("tp")] public double Tp { get; set; }
    [JsonPropertyName("auto_manage")] public bool AutoManage { get; set; } = true;
    [JsonPropertyName("created_at_utc")] public string CreatedAtUtc { get; set; } = string.Empty;
}

public sealed class PortfolioState
{
    [JsonPropertyName("dry_cash")] public double DryCash { get; set; } = 1000.0;
    [JsonPropertyName("day_ymd")] public string DayYmd { get; set; } = string.Empty;
    [JsonPropertyName("day_start_equity")] public double DayStartEquity { get; set; }
    [JsonPropertyName("equity_peak")] public double EquityPeak { get; set; }
    [JsonPropertyName("halted")] public bool Halted { get; set; }
    [JsonPropertyName("halt_reason")] public string HaltReason { get; set; } = string.Empty;
    [JsonPropertyName("halt_at_utc")] public string HaltAtUtc { get; set; } = string.Empty;
    [JsonPropertyName("halt_until_ms")] public long HaltUntilMs { get; set; }
    [JsonPropertyName("leader_loss_streak")] public int LeaderLossStreak { get; set; }
    [JsonPropertyName("leader_risk_throttle_until_ms")] public long LeaderRiskThrottleUntilMs { get; set; }
    [JsonPropertyName("symbols")] public Dictionary<string, SymbolRuntimeState> Symbols { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    [JsonPropertyName("dry_limit_orders")] public List<DryLimitOrder> DryLimitOrders { get; set; } = [];
    [JsonPropertyName("updated_at_utc")] public string UpdatedAtUtc { get; set; } = string.Empty;

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    public SymbolRuntimeState GetOrCreateSymbol(string symbol)
    {
        var key = symbol.Trim().ToUpperInvariant();
        if (!Symbols.TryGetValue(key, out var st))
        {
            st = new SymbolRuntimeState { Symbol = key };
            Symbols[key] = st;
        }
        return st;
    }

    public void SetHalt(string reason, long untilMs)
    {
        Halted = true;
        HaltReason = reason;
        HaltAtUtc = DateTime.UtcNow.ToString("O");
        HaltUntilMs = untilMs;
    }

    public void ClearHalt()
    {
        Halted = false;
        HaltReason = string.Empty;
        HaltAtUtc = string.Empty;
        HaltUntilMs = 0;
    }

    public void ClearLeaderThrottle()
    {
        LeaderLossStreak = 0;
        LeaderRiskThrottleUntilMs = 0;
    }

    public static PortfolioState LoadOrNew(string path, double defaultDryCash)
    {
        if (File.Exists(path))
        {
            try
            {
                var loaded = JsonSerializer.Deserialize<PortfolioState>(File.ReadAllText(path), JsonOpts);
                if (loaded is not null)
                {
                    loaded.Symbols = new Dictionary<string, SymbolRuntimeState>(loaded.Symbols, StringComparer.OrdinalIgnoreCase);
                    if (loaded.DryCash <= 0) loaded.DryCash = defaultDryCash;
                    return loaded;
                }
            }
            catch
            {
                // start cleanly if state file was corrupted
            }
        }
        return new PortfolioState { DryCash = defaultDryCash };
    }

    public void SaveAtomic(string path)
    {
        var dir = Path.GetDirectoryName(path)!;
        Directory.CreateDirectory(dir);
        UpdatedAtUtc = DateTime.UtcNow.ToString("O");
        var tmp = Path.Combine(dir, $".portfolio_state.{Guid.NewGuid():N}.tmp");
        File.WriteAllText(tmp, JsonSerializer.Serialize(this, JsonOpts));
        File.Move(tmp, path, overwrite: true);
    }
}

public sealed record TradeJournalEntry(
    [property: JsonPropertyName("time_utc")] string TimeUtc,
    [property: JsonPropertyName("symbol")] string Symbol,
    [property: JsonPropertyName("action")] string Action, // open | partial_close | close | reverse | tpsl
    [property: JsonPropertyName("side")] string Side,
    [property: JsonPropertyName("mode")] string Mode,
    [property: JsonPropertyName("qty")] double Qty,
    [property: JsonPropertyName("entry_price")] double EntryPrice,
    [property: JsonPropertyName("exit_price")] double ExitPrice,
    [property: JsonPropertyName("pnl_usdt")] double PnlUsdt,
    [property: JsonPropertyName("reason")] string Reason,
    [property: JsonPropertyName("dry_run")] bool DryRun,
    [property: JsonPropertyName("plan_tag")] string PlanTag = "Plan-A");

public sealed record EngineLogEntry(
    [property: JsonPropertyName("time_utc")] string TimeUtc,
    [property: JsonPropertyName("level")] string Level,
    [property: JsonPropertyName("message")] string Message);

public sealed class ManualOrderRequest
{
    [JsonPropertyName("symbol")] public string Symbol { get; set; } = string.Empty;
    [JsonPropertyName("side")] public string Side { get; set; } = "long"; // long | short
    [JsonPropertyName("order_type")] public string OrderType { get; set; } = "market"; // market | limit
    [JsonPropertyName("limit_price")] public double? LimitPrice { get; set; }
    [JsonPropertyName("sizing_mode")] public string SizingMode { get; set; } = "risk_pct"; // risk_pct | notional | qty
    [JsonPropertyName("sizing_value")] public double? SizingValue { get; set; }
    [JsonPropertyName("stop_loss")] public double? StopLoss { get; set; }
    [JsonPropertyName("take_profit")] public double? TakeProfit { get; set; }
    [JsonPropertyName("auto_struct_stop")] public bool AutoStructStop { get; set; } = true;
    [JsonPropertyName("auto_manage")] public bool AutoManage { get; set; } = true;
}

public sealed class OrderPreviewResult
{
    [JsonPropertyName("ok")] public bool Ok { get; init; }
    [JsonPropertyName("error")] public string Error { get; init; } = string.Empty;
    [JsonPropertyName("symbol")] public string Symbol { get; init; } = string.Empty;
    [JsonPropertyName("side")] public string Side { get; init; } = string.Empty;
    [JsonPropertyName("order_type")] public string OrderType { get; init; } = string.Empty;
    [JsonPropertyName("entry_price")] public double EntryPrice { get; init; }
    [JsonPropertyName("stop_loss")] public double StopLoss { get; init; }
    [JsonPropertyName("take_profit")] public double TakeProfit { get; init; }
    [JsonPropertyName("qty")] public double Qty { get; init; }
    [JsonPropertyName("formatted_qty")] public string FormattedQty { get; init; } = string.Empty;
    [JsonPropertyName("notional_usdt")] public double NotionalUsdt { get; init; }
    [JsonPropertyName("risk_usdt")] public double RiskUsdt { get; init; }
    [JsonPropertyName("risk_pct_of_equity")] public double RiskPctOfEquity { get; init; }
    [JsonPropertyName("current_total_mult")] public double CurrentTotalMult { get; init; }
    [JsonPropertyName("after_total_mult")] public double AfterTotalMult { get; init; }
    [JsonPropertyName("max_total_mult")] public double MaxTotalMult { get; init; }
    [JsonPropertyName("warning")] public string Warning { get; init; } = string.Empty;
}

public sealed class AccountSummaryDto
{
    [JsonPropertyName("equity")] public double Equity { get; init; }
    [JsonPropertyName("available")] public double Available { get; init; }
    [JsonPropertyName("unrealized_pl")] public double UnrealizedPl { get; init; }
    [JsonPropertyName("day_start_equity")] public double DayStartEquity { get; init; }
    [JsonPropertyName("today_pnl")] public double TodayPnl { get; init; }
    [JsonPropertyName("today_pnl_pct")] public double TodayPnlPct { get; init; }
    [JsonPropertyName("equity_peak")] public double EquityPeak { get; init; }
    [JsonPropertyName("drawdown_pct")] public double DrawdownPct { get; init; }
    [JsonPropertyName("total_open_notional")] public double TotalOpenNotional { get; init; }
    [JsonPropertyName("total_notional_mult")] public double TotalNotionalMult { get; init; }
    [JsonPropertyName("max_total_notional")] public double MaxTotalNotional { get; init; }
    [JsonPropertyName("max_symbol_notional")] public double MaxSymbolNotional { get; init; }
    [JsonPropertyName("max_open_positions")] public int MaxOpenPositions { get; init; }
    [JsonPropertyName("open_positions_count")] public int OpenPositionsCount { get; init; }
    [JsonPropertyName("daily_loss_pct")] public double DailyLossPct { get; init; }
    [JsonPropertyName("max_dd_pct")] public double MaxDdPct { get; init; }
    [JsonPropertyName("halted")] public bool Halted { get; init; }
    [JsonPropertyName("halt_reason")] public string HaltReason { get; init; } = string.Empty;
    [JsonPropertyName("halt_at_utc")] public string HaltAtUtc { get; init; } = string.Empty;
    [JsonPropertyName("halt_until_ms")] public long HaltUntilMs { get; init; }
    [JsonPropertyName("leader_loss_streak")] public int LeaderLossStreak { get; init; }
    [JsonPropertyName("leader_risk_throttle_until_ms")] public long LeaderRiskThrottleUntilMs { get; init; }
    [JsonPropertyName("effective_leader_risk_pct")] public double EffectiveLeaderRiskPct { get; init; }
}

public sealed class SymbolDashboardDto
{
    [JsonPropertyName("symbol")] public string Symbol { get; init; } = string.Empty;
    [JsonPropertyName("engine_role")] public string EngineRole { get; init; } = string.Empty;
    [JsonPropertyName("enabled")] public bool Enabled { get; init; }
    [JsonPropertyName("pinned")] public bool Pinned { get; init; }
    [JsonPropertyName("last_price")] public double LastPrice { get; init; }
    [JsonPropertyName("change_24h")] public double Change24h { get; init; }
    [JsonPropertyName("volume_24h_usdt")] public double Volume24hUsdt { get; init; }
    [JsonPropertyName("cooldown_bars")] public int CooldownBars { get; init; }
    [JsonPropertyName("warmup_pct")] public double WarmupPct { get; init; }
    [JsonPropertyName("telemetry")] public SymbolTelemetry Telemetry { get; init; } = new();
    [JsonPropertyName("rule")] public SymbolRule? Rule { get; init; }
}

public sealed class PositionDashboardDto
{
    [JsonPropertyName("symbol")] public string Symbol { get; init; } = string.Empty;
    [JsonPropertyName("side")] public string Side { get; init; } = string.Empty;
    [JsonPropertyName("size")] public double Size { get; init; }
    [JsonPropertyName("entry")] public double Entry { get; init; }
    [JsonPropertyName("mark")] public double Mark { get; init; }
    [JsonPropertyName("notional_usdt")] public double NotionalUsdt { get; init; }
    [JsonPropertyName("notional_mult")] public double NotionalMult { get; init; }
    [JsonPropertyName("unrealized_pl")] public double UnrealizedPl { get; init; }
    [JsonPropertyName("roe_pct")] public double RoePct { get; init; }
    [JsonPropertyName("stop")] public double Stop { get; init; }
    [JsonPropertyName("tp")] public double Tp { get; init; }
    [JsonPropertyName("peak")] public double Peak { get; init; }
    [JsonPropertyName("stop_dist_pct")] public double StopDistPct { get; init; }
    [JsonPropertyName("mode")] public string Mode { get; init; } = string.Empty;
    [JsonPropertyName("auto_manage")] public bool AutoManage { get; init; }
    [JsonPropertyName("manual_origin")] public bool ManualOrigin { get; init; }
    [JsonPropertyName("bars_since_entry")] public int BarsSinceEntry { get; init; }
    [JsonPropertyName("protective_stop_verified")] public bool ProtectiveStopVerified { get; init; }
    [JsonPropertyName("entry_at_utc")] public string EntryAtUtc { get; init; } = string.Empty;
}

public sealed class DashboardSnapshot
{
    [JsonPropertyName("plan_tag")] public string PlanTag { get; init; } = "Plan-A";
    [JsonPropertyName("generated_at_utc")] public string GeneratedAtUtc { get; init; } = string.Empty;
    [JsonPropertyName("engine_status")] public string EngineStatus { get; init; } = "live_wait_keys"; // live | live_wait_keys | dry_run | halted
    [JsonPropertyName("trading_mode")] public string TradingMode { get; init; } = "live";
    [JsonPropertyName("pos_mode")] public string PosMode { get; init; } = "unknown";
    [JsonPropertyName("pap_trading")] public int PapTrading { get; init; }
    [JsonPropertyName("credentials_configured")] public bool CredentialsConfigured { get; init; }
    [JsonPropertyName("masked_api_key")] public string MaskedApiKey { get; init; } = string.Empty;
    [JsonPropertyName("base_url")] public string BaseUrl { get; init; } = string.Empty;
    [JsonPropertyName("last_error")] public string LastError { get; init; } = string.Empty;
    [JsonPropertyName("last_leader_scan_utc")] public string LastLeaderScanUtc { get; init; } = string.Empty;
    [JsonPropertyName("market_bull_pct")] public double MarketBullPct { get; init; } = 50.0;
    [JsonPropertyName("btc_4h_trend")] public int Btc4hTrend { get; init; }
    [JsonPropertyName("account")] public AccountSummaryDto Account { get; init; } = new();
    [JsonPropertyName("config")] public RuntimeConfig Config { get; init; } = new();
    [JsonPropertyName("symbols")] public List<SymbolDashboardDto> Symbols { get; init; } = [];
    [JsonPropertyName("positions")] public List<PositionDashboardDto> Positions { get; init; } = [];
    [JsonPropertyName("pending_orders")] public List<PendingOrder> PendingOrders { get; init; } = [];
    [JsonPropertyName("plan_orders")] public List<PlanOrder> PlanOrders { get; init; } = [];
    [JsonPropertyName("journal")] public List<TradeJournalEntry> Journal { get; init; } = [];
    [JsonPropertyName("logs")] public List<EngineLogEntry> Logs { get; init; } = [];
}
