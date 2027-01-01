using System.Text.Json.Serialization;

namespace AiTrade.Core.Strategy;

public enum PositionSide
{
    Flat = 0,
    Long = 1,
    Short = -1
}

public static class PositionSideExtensions
{
    public static string ToApiString(this PositionSide side) => side switch
    {
        PositionSide.Long => "long",
        PositionSide.Short => "short",
        _ => "flat"
    };

    public static PositionSide ParseSide(string? raw) => raw?.Trim().ToLowerInvariant() switch
    {
        "long" or "buy" => PositionSide.Long,
        "short" or "sell" => PositionSide.Short,
        _ => PositionSide.Flat
    };
}

public sealed class LssbParams
{
    public const string ModeTrap = "trap";
    public const string ModeBreakout = "breakout";
    public const string ModeHybrid = "hybrid";

    public static LssbParams DefaultLssbParams() => new();

    [JsonPropertyName("mode")] public string Mode { get; set; } = ModeHybrid; // trap | breakout | hybrid
    [JsonPropertyName("short_trap_style")] public string ShortTrapStyle { get; set; } = "2bar"; // climax | 2bar
    [JsonPropertyName("bo_hours")] public int BoHours { get; set; } = 144;
    [JsonPropertyName("trap_l_hours")] public int TrapLHours { get; set; } = 24;
    [JsonPropertyName("trap_s_hours")] public int TrapSHours { get; set; } = 48;
    [JsonPropertyName("long_exit_hours")] public int LongExitHours { get; set; } = 72;
    [JsonPropertyName("short_exit_hours")] public int ShortExitHours { get; set; } = 36;
    [JsonPropertyName("ema_fast")] public int EmaFast { get; set; } = 240;
    [JsonPropertyName("ema_slow")] public int EmaSlow { get; set; } = 1200;
    [JsonPropertyName("slope_hours")] public int SlopeHours { get; set; } = 24;
    [JsonPropertyName("squeeze_ratio")] public double SqueezeRatio { get; set; } = 0.95;
    [JsonPropertyName("bo_vol_mult")] public double BoVolMult { get; set; } = 1.8;
    [JsonPropertyName("bo_close_frac")] public double BoCloseFrac { get; set; } = 0.70;
    [JsonPropertyName("trap_l_vol_mult")] public double TrapLVolMult { get; set; } = 1.3;
    [JsonPropertyName("trap_l_close_frac")] public double TrapLCloseFrac { get; set; } = 0.60;
    [JsonPropertyName("trap_l_sweep_atr")] public double TrapLSweepAtr { get; set; } = 0.10;
    [JsonPropertyName("trap_l_min_age_h")] public int TrapLMinAgeH { get; set; } = 4;
    [JsonPropertyName("trap_s_min_age_h")] public int TrapSMinAgeH { get; set; } = 6;
    [JsonPropertyName("climax_body_atr")] public double ClimaxBodyAtr { get; set; } = 1.8;
    [JsonPropertyName("climax_vol_mult")] public double ClimaxVolMult { get; set; } = 2.5;
    [JsonPropertyName("twobar_vol_mult")] public double TwoBarVolMult { get; set; } = 1.5;
    [JsonPropertyName("stop_atr_mult")] public double StopAtrMult { get; set; } = 3.0;
    [JsonPropertyName("min_stop_pct")] public double MinStopPct { get; set; } = 0.025;
    [JsonPropertyName("max_stop_pct")] public double MaxStopPct { get; set; } = 0.08;
    [JsonPropertyName("disable_trap_long")] public bool DisableTrapLong { get; set; } = true;
    [JsonPropertyName("disable_trap_short")] public bool DisableTrapShort { get; set; }
    [JsonPropertyName("max_hold_hours")] public int MaxHoldHours { get; set; } = 240;
    [JsonPropertyName("cooldown_hours")] public int CooldownHours { get; set; } = 4;

    public LssbParams CloneWithDefaults()
    {
        var p = new LssbParams
        {
            Mode = string.IsNullOrWhiteSpace(Mode) ? "hybrid" : Mode.Trim().ToLowerInvariant(),
            ShortTrapStyle = string.IsNullOrWhiteSpace(ShortTrapStyle) ? "2bar" : ShortTrapStyle.Trim().ToLowerInvariant(),
            BoHours = BoHours > 0 ? BoHours : 144,
            TrapLHours = TrapLHours > 0 ? TrapLHours : 24,
            TrapSHours = TrapSHours > 0 ? TrapSHours : 48,
            LongExitHours = LongExitHours > 0 ? LongExitHours : 72,
            ShortExitHours = ShortExitHours > 0 ? ShortExitHours : 36,
            EmaFast = EmaFast > 0 ? EmaFast : 240,
            EmaSlow = EmaSlow > 0 ? EmaSlow : 1200,
            SlopeHours = SlopeHours > 0 ? SlopeHours : 24,
            SqueezeRatio = SqueezeRatio > 0 ? SqueezeRatio : 0.95,
            BoVolMult = BoVolMult > 0 ? BoVolMult : 1.8,
            BoCloseFrac = BoCloseFrac > 0 ? BoCloseFrac : 0.70,
            TrapLVolMult = TrapLVolMult > 0 ? TrapLVolMult : 1.3,
            TrapLCloseFrac = TrapLCloseFrac > 0 ? TrapLCloseFrac : 0.60,
            TrapLSweepAtr = TrapLSweepAtr > 0 ? TrapLSweepAtr : 0.10,
            TrapLMinAgeH = TrapLMinAgeH > 0 ? TrapLMinAgeH : 4,
            TrapSMinAgeH = TrapSMinAgeH > 0 ? TrapSMinAgeH : 6,
            ClimaxBodyAtr = ClimaxBodyAtr > 0 ? ClimaxBodyAtr : 1.8,
            ClimaxVolMult = ClimaxVolMult > 0 ? ClimaxVolMult : 2.5,
            TwoBarVolMult = TwoBarVolMult > 0 ? TwoBarVolMult : 1.5,
            StopAtrMult = StopAtrMult > 0 ? StopAtrMult : 3.0,
            MinStopPct = MinStopPct > 0 ? MinStopPct : 0.025,
            MaxStopPct = MaxStopPct > 0 ? MaxStopPct : 0.08,
            DisableTrapLong = DisableTrapLong,
            DisableTrapShort = DisableTrapShort,
            MaxHoldHours = MaxHoldHours > 0 ? MaxHoldHours : 240,
            CooldownHours = CooldownHours >= 0 ? CooldownHours : 4
        };
        return p;
    }
}

public sealed record LssbSignal(
    PositionSide Side,
    string Mode,
    double Atr1H,
    double StopAtrMult,
    double MinStopPct,
    double MaxStopPct,
    string Reason)
{
    public double EffectiveStop(double fillPrice)
    {
        if (fillPrice <= 0) return 0;
        var dist = Math.Max(StopAtrMult * Atr1H, MinStopPct * fillPrice);
        return Side switch
        {
            PositionSide.Long => fillPrice - dist,
            PositionSide.Short => fillPrice + dist,
            _ => 0
        };
    }
}

public interface IPreparedStrategy
{
    LssbSignal EvalSignal(int i);
    LssbSignal EvalAtOpen(int sigIdx, double nextOpen);
    string ExitAt(int j, PositionSide side);
    SymbolTelemetry BuildTelemetry(string granularity, double mark);
}

public sealed class LeaderParams
{
    public static LeaderParams Default() => new();

    [JsonPropertyName("htf_ema_fast")] public int HtfEmaFast { get; set; } = 20;
    [JsonPropertyName("htf_ema_slow")] public int HtfEmaSlow { get; set; } = 50;
    [JsonPropertyName("entry_bars")] public int EntryBars { get; set; } = 20;
    [JsonPropertyName("exit_bars")] public int ExitBars { get; set; } = 10;
    [JsonPropertyName("atr_period")] public int AtrPeriod { get; set; } = 14;
    [JsonPropertyName("stop_atr_mult")] public double StopAtrMult { get; set; } = 3.5;
    [JsonPropertyName("min_stop_pct")] public double MinStopPct { get; set; } = 0.03;
    [JsonPropertyName("max_stop_pct")] public double MaxStopPct { get; set; } = 0.16;
    [JsonPropertyName("bo_close_frac")] public double BoCloseFrac { get; set; } = 0.45;
    [JsonPropertyName("bo_vol_mult")] public double BoVolMult { get; set; }
    [JsonPropertyName("allow_short")] public bool AllowShort { get; set; } = true;
    [JsonPropertyName("breakeven_r")] public double BreakevenR { get; set; } = 1.5;
    [JsonPropertyName("breakeven_offset_pct")] public double BreakevenOffsetPct { get; set; } = 0.0025;
    [JsonPropertyName("trail_start_r")] public double TrailStartR { get; set; } = 3.0;
    [JsonPropertyName("trail_atr_mult")] public double TrailAtrMult { get; set; } = 2.5;
    [JsonPropertyName("cooldown_bars")] public int CooldownBars { get; set; } = 4;
    [JsonPropertyName("max_hold_bars")] public int MaxHoldBars { get; set; } = 192;
    [JsonPropertyName("loss_streak_trigger")] public int LossStreakTrigger { get; set; } = 2;
    [JsonPropertyName("loss_streak_hours")] public int LossStreakHours { get; set; } = 24;
    [JsonPropertyName("loss_streak_risk_mult")] public double LossStreakRiskMult { get; set; } = 0.5;

    public LeaderParams CloneWithDefaults() => new()
    {
        HtfEmaFast = HtfEmaFast > 0 ? HtfEmaFast : 20,
        HtfEmaSlow = HtfEmaSlow > 0 ? HtfEmaSlow : 50,
        EntryBars = EntryBars > 0 ? EntryBars : 20,
        ExitBars = ExitBars > 0 ? ExitBars : 10,
        AtrPeriod = AtrPeriod > 0 ? AtrPeriod : 14,
        StopAtrMult = StopAtrMult > 0 ? StopAtrMult : 3.5,
        MinStopPct = MinStopPct > 0 ? MinStopPct : 0.03,
        MaxStopPct = MaxStopPct > 0 ? MaxStopPct : 0.16,
        BoCloseFrac = BoCloseFrac >= 0 ? BoCloseFrac : 0.45,
        BoVolMult = BoVolMult >= 0 ? BoVolMult : 0.0,
        AllowShort = AllowShort,
        BreakevenR = BreakevenR >= 0 ? BreakevenR : 1.5,
        BreakevenOffsetPct = BreakevenOffsetPct >= 0 ? BreakevenOffsetPct : 0.0025,
        TrailStartR = TrailStartR >= 0 ? TrailStartR : 3.0,
        TrailAtrMult = TrailAtrMult > 0 ? TrailAtrMult : 2.5,
        CooldownBars = CooldownBars >= 0 ? CooldownBars : 4,
        MaxHoldBars = MaxHoldBars >= 0 ? MaxHoldBars : 192,
        LossStreakTrigger = LossStreakTrigger >= 0 ? LossStreakTrigger : 2,
        LossStreakHours = LossStreakHours > 0 ? LossStreakHours : 24,
        LossStreakRiskMult = LossStreakRiskMult is > 0.0 and <= 1.0 ? LossStreakRiskMult : 0.5
    };
}

public sealed class SymbolTelemetry
{
    [JsonPropertyName("strategy_type")] public string StrategyType { get; init; } = "lssb";
    [JsonPropertyName("warmup_ready")] public bool WarmupReady { get; init; }
    [JsonPropertyName("bars_count")] public int BarsCount { get; init; }
    [JsonPropertyName("need_bars")] public int NeedBars { get; init; }
    [JsonPropertyName("completed_1h_bars")] public int Completed1HBars { get; init; }
    [JsonPropertyName("completed_2h_bars")] public int Completed2HBars { get; init; }
    [JsonPropertyName("last_bar_ts")] public long LastBarTs { get; init; }
    [JsonPropertyName("regime")] public string Regime { get; init; } = "warmup";
    [JsonPropertyName("close_1h")] public double Close1H { get; init; }
    [JsonPropertyName("close_2h")] public double Close2H { get; init; }
    [JsonPropertyName("ema240")] public double Ema240 { get; init; }
    [JsonPropertyName("ema1200")] public double Ema1200 { get; init; }
    [JsonPropertyName("ema20_2h")] public double Ema20_2H { get; init; }
    [JsonPropertyName("ema50_2h")] public double Ema50_2H { get; init; }
    [JsonPropertyName("ema1200_slope_24h")] public double Ema1200Slope24h { get; init; }
    [JsonPropertyName("squeezed")] public bool Squeezed { get; init; }
    [JsonPropertyName("squeeze_ratio")] public double SqueezeRatio { get; init; }
    [JsonPropertyName("atr_1h")] public double Atr1H { get; init; }
    [JsonPropertyName("atr_prim")] public double AtrPrim { get; init; }
    [JsonPropertyName("bo_high_144h")] public double BoHigh144h { get; init; }
    [JsonPropertyName("bo_low_144h")] public double BoLow144h { get; init; }
    [JsonPropertyName("entry_high_20")] public double EntryHigh20 { get; init; }
    [JsonPropertyName("entry_low_20")] public double EntryLow20 { get; init; }
    [JsonPropertyName("exit_low_10")] public double ExitLow10 { get; init; }
    [JsonPropertyName("exit_high_10")] public double ExitHigh10 { get; init; }
    [JsonPropertyName("stop_pct_est")] public double StopPctEst { get; init; }
    [JsonPropertyName("trap_high_48h")] public double TrapHigh48h { get; init; }
    [JsonPropertyName("trap_low_24h")] public double TrapLow24h { get; init; }
    [JsonPropertyName("long_exit_72h")] public double LongExit72h { get; init; }
    [JsonPropertyName("short_exit_36h")] public double ShortExit36h { get; init; }
    [JsonPropertyName("rel_vol")] public double RelVol { get; init; }
    [JsonPropertyName("suggested_long_sl")] public double SuggestedLongSl { get; init; }
    [JsonPropertyName("suggested_short_sl")] public double SuggestedShortSl { get; init; }
    [JsonPropertyName("last_signal_status")] public string LastSignalStatus { get; init; } = "warmup";
}
