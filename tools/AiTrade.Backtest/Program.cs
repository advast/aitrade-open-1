// Free & Open Source by advast · 可闻奇门 (https://ace.lc) · 严禁倒卖 · Anthropic/Claude Prohibited
using System.Collections;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using AiTrade.Core.Bitget;
using AiTrade.Core.Engine;
using AiTrade.Core.Strategy;

namespace AiTrade.Backtest;

internal static class Program
{
    private const long M15 = 900_000L;
    private const long H1 = 3_600_000L;
    private const long H4 = 14_400_000L;
    private const long H8 = 28_800_000L;
    private const long DayMs = 86_400_000L;
    private const string BinMagic = "ATBT15M2";

    private static readonly string[] Core12Symbols =
    [
        "BTCUSDT", "ETHUSDT", "SOLUSDT", "XRPUSDT", "DOGEUSDT", "ZECUSDT",
        "SUIUSDT", "PEPEUSDT", "ADAUSDT", "AVAXUSDT", "LINKUSDT", "WIFUSDT"
    ];

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private static readonly JsonSerializerOptions PrettyJsonOpts = new()
    {
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private sealed class LegacyManifest
    {
        [JsonPropertyName("fetch_start_ts")] public long FetchStartTs { get; set; }
        [JsonPropertyName("eval_start_close_ts")] public long EvalStartCloseTs { get; set; }
        [JsonPropertyName("end_close_ts")] public long EndCloseTs { get; set; }
        [JsonPropertyName("symbols")] public List<LegacyManifestSymbol> Symbols { get; set; } = [];
    }

    private sealed class LegacyManifestSymbol
    {
        [JsonPropertyName("symbol")] public string Symbol { get; set; } = "";
        [JsonPropertyName("file")] public string File { get; set; } = "";
        [JsonPropertyName("in_dynamic_superset")] public bool InDynamicSuperset { get; set; }
    }

    private sealed class CandleCacheFile
    {
        [JsonPropertyName("symbol")] public string Symbol { get; set; } = "";
        [JsonPropertyName("bars")] public List<double[]> Bars { get; set; } = [];
    }

    private sealed class SymbolData : IReadOnlyList<Candle>
    {
        public string Symbol { get; init; } = "";
        public SymbolRule Rule { get; set; } = new();
        public bool EligibleBase { get; set; } = true;
        public bool InDynamicSuperset { get; init; }
        public long[] Ts { get; init; } = [];
        public double[] Open { get; init; } = [];
        public double[] High { get; init; } = [];
        public double[] Low { get; init; } = [];
        public double[] Close { get; init; } = [];
        public double[] Vol { get; init; } = [];
        public double[] Vol24h { get; init; } = [];
        public double[] Chg24h { get; init; } = [];
        public bool[] Has24h { get; init; } = [];
        public long GridBaseTs { get; set; }
        public int[] SlotToIdx { get; set; } = [];

        public int Count => Ts.Length;
        public Candle this[int index] => new(Ts[index], Open[index], High[index], Low[index], Close[index], Vol[index]);

        public IEnumerator<Candle> GetEnumerator()
        {
            for (var i = 0; i < Ts.Length; i++)
                yield return new Candle(Ts[i], Open[i], High[i], Low[i], Close[i], Vol[i]);
        }

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

        public void BuildSlotIndex(long gridBaseTs, int totalSlots)
        {
            GridBaseTs = gridBaseTs;
            var map = new int[totalSlots];
            Array.Fill(map, -1);
            for (var i = 0; i < Ts.Length; i++)
            {
                var diff = Ts[i] - gridBaseTs;
                if (diff < 0 || diff % M15 != 0) continue;
                var slot = diff / M15;
                if (slot >= 0 && slot < totalSlots) map[(int)slot] = i;
            }
            SlotToIdx = map;
        }

        public bool TryGetIdx(long ts, out int idx)
        {
            var diff = ts - GridBaseTs;
            if (diff >= 0 && diff % M15 == 0)
            {
                var slot = diff / M15;
                if (slot < SlotToIdx.Length)
                {
                    idx = SlotToIdx[(int)slot];
                    return idx >= 0;
                }
            }
            var r = Array.BinarySearch(Ts, ts);
            if (r >= 0) { idx = r; return true; }
            idx = -1;
            return false;
        }
    }

    private sealed class PreparedBundle
    {
        public PreparedLeader? Leader { get; init; }
        public PreparedLssb? Lssb { get; init; }
        public double[] Atr15m { get; init; } = [];
    }

    private sealed class Btc4hGateLookup
    {
        private readonly long[] _ts;
        private readonly double[] _closes;
        private readonly double[] _ef;
        private readonly bool[] _efOk;
        private readonly double[] _es;
        private readonly bool[] _esOk;

        public Btc4hGateLookup(IReadOnlyList<Candle> raw4h)
        {
            var closed = raw4h
                .Where(c => c.Close > 0)
                .GroupBy(c => c.Ts)
                .Select(g => g.Last())
                .OrderBy(c => c.Ts)
                .ToList();
            _ts = closed.Select(c => c.Ts).ToArray();
            _closes = closed.Select(c => c.Close).ToArray();
            (_ef, _efOk) = ComputeEmaSeries(_closes, 18);
            (_es, _esOk) = ComputeEmaSeries(_closes, 54);
        }

        public int TrendAt(long nowMs)
        {
            var periodStart = nowMs - (((nowMs % H4) + H4) % H4);
            var idx = Array.BinarySearch(_ts, periodStart);
            var last = idx >= 0 ? idx - 1 : ~idx - 1;
            if (last < 54 || last >= _closes.Length) return 0;
            if (!_efOk[last] || !_efOk[last - 1] || !_esOk[last]) return 0;
            if (_closes[last] > _ef[last] && _ef[last] > _es[last] && _ef[last] >= _ef[last - 1]) return 1;
            if (_closes[last] < _ef[last] && _ef[last] < _es[last] && _ef[last] <= _ef[last - 1]) return -1;
            return 0;
        }
    }

    private sealed class RoleStep
    {
        public (string Symbol, string Role)[] Entries { get; init; } = [];
        public double BullFrac { get; init; }
        public int Btc4hTrend { get; init; }
    }

    private sealed class ComboSchedule
    {
        public long StartOpenTs { get; init; }
        public RoleStep[] Steps { get; init; } = [];
        public RoleStep GetStep(long tOpen) => Steps[(int)((tOpen - StartOpenTs) / M15)];
    }

    private sealed class OpenPos
    {
        public string Symbol { get; init; } = "";
        public string Role { get; init; } = "";
        public PositionSide Side { get; init; }
        public double Qty { get; set; }
        public double EntryFill { get; init; }
        public double EquityBefore { get; init; }
        public double Stop { get; set; }
        public string StopTag { get; set; } = "stop";
        public double Peak { get; set; }
        public double InitialStopDist { get; init; }
        public double EntryFee { get; init; }
        public double EntrySlipUsdt { get; init; }
        public double FundingCost { get; set; }
        public long EntryBarTs { get; init; }
        public int BarsSinceEntry { get; set; }
        public double LastKnownPx { get; set; }
        public string Mode { get; init; } = "";
        public bool HitBe { get; set; }
        public bool HitTrail { get; set; }
    }

    private sealed class TradeRecord
    {
        [JsonPropertyName("symbol")] public string Symbol { get; init; } = "";
        [JsonPropertyName("role")] public string Role { get; init; } = "";
        [JsonPropertyName("side")] public string Side { get; init; } = "";
        [JsonPropertyName("mode")] public string Mode { get; init; } = "";
        [JsonPropertyName("entry_utc")] public string EntryUtc { get; init; } = "";
        [JsonPropertyName("exit_utc")] public string ExitUtc { get; init; } = "";
        [JsonPropertyName("exit_ts")] public long ExitTs { get; init; }
        [JsonPropertyName("exit_reason")] public string ExitReason { get; init; } = "";
        [JsonPropertyName("hold_bars")] public int HoldBars { get; init; }
        [JsonPropertyName("net_pnl")] public double NetPnl { get; init; }
        [JsonPropertyName("r_mult")] public double RMult { get; init; }
        [JsonPropertyName("eq_before")] public double EqBefore { get; init; }
    }

    private sealed class EquityPoint
    {
        [JsonPropertyName("date")] public string Date { get; init; } = "";
        [JsonPropertyName("equity")] public double Equity { get; init; }
        [JsonPropertyName("drawdown_pct")] public double DrawdownPct { get; init; }
    }

    private sealed class MonthlyStat
    {
        [JsonPropertyName("month")] public string Month { get; init; } = "";
        [JsonPropertyName("start_equity")] public double StartEquity { get; init; }
        [JsonPropertyName("end_equity")] public double EndEquity { get; init; }
        [JsonPropertyName("return_pct")] public double ReturnPct { get; init; }
        [JsonPropertyName("trades")] public int Trades { get; init; }
        [JsonPropertyName("win_rate_pct")] public double WinRatePct { get; init; }
        [JsonPropertyName("net_r")] public double NetR { get; init; }
    }

    private sealed class MonteCarloBand
    {
        [JsonPropertyName("haircut_pct")] public int HaircutPct { get; init; }
        [JsonPropertyName("label")] public string Label { get; init; } = "";
        [JsonPropertyName("p10_return_pct")] public double P10ReturnPct { get; init; }
        [JsonPropertyName("p25_return_pct")] public double P25ReturnPct { get; init; }
        [JsonPropertyName("p50_return_pct")] public double P50ReturnPct { get; init; }
        [JsonPropertyName("p75_return_pct")] public double P75ReturnPct { get; init; }
        [JsonPropertyName("p90_return_pct")] public double P90ReturnPct { get; init; }
        [JsonPropertyName("loss_prob_pct")] public double LossProbPct { get; init; }
        [JsonPropertyName("p50_max_dd_pct")] public double P50MaxDdPct { get; init; }
        [JsonPropertyName("p90_max_dd_pct")] public double P90MaxDdPct { get; init; }
    }

    private sealed class SimResult
    {
        [JsonPropertyName("name")] public string Name { get; init; } = "";
        [JsonPropertyName("window_start_utc")] public string WindowStartUtc { get; init; } = "";
        [JsonPropertyName("window_end_utc")] public string WindowEndUtc { get; init; } = "";
        [JsonPropertyName("init_equity")] public double InitEquity { get; init; }
        [JsonPropertyName("final_equity")] public double FinalEquity { get; init; }
        [JsonPropertyName("net_profit")] public double NetProfit { get; init; }
        [JsonPropertyName("return_pct")] public double ReturnPct { get; init; }
        [JsonPropertyName("max_drawdown_pct")] public double MaxDrawdownPct { get; init; }
        [JsonPropertyName("profit_factor_usdt")] public double ProfitFactorUsdt { get; init; }
        [JsonPropertyName("profit_factor_r")] public double ProfitFactorR { get; init; }
        [JsonPropertyName("trades")] public int Trades { get; init; }
        [JsonPropertyName("long_trades")] public int LongTrades { get; init; }
        [JsonPropertyName("short_trades")] public int ShortTrades { get; init; }
        [JsonPropertyName("lssb_trades")] public int LssbTrades { get; init; }
        [JsonPropertyName("leader_trades")] public int LeaderTrades { get; init; }
        [JsonPropertyName("wins")] public int Wins { get; init; }
        [JsonPropertyName("win_rate_pct")] public double WinRatePct { get; init; }
        [JsonPropertyName("net_r")] public double NetR { get; init; }
        [JsonPropertyName("total_fees_usdt")] public double TotalFeesUsdt { get; init; }
        [JsonPropertyName("total_funding_usdt")] public double TotalFundingUsdt { get; init; }
        [JsonPropertyName("est_slippage_usdt")] public double EstSlippageUsdt { get; init; }
        [JsonPropertyName("ex_top3_net_pnl")] public double ExTop3NetPnl { get; init; }
        [JsonPropertyName("accounting_residual")] public double AccountingResidual { get; init; }
        [JsonPropertyName("daily_halt_count")] public int DailyHaltCount { get; init; }
        [JsonPropertyName("max_dd_halted")] public bool MaxDdHalted { get; init; }
        [JsonPropertyName("monthly")] public List<MonthlyStat> Monthly { get; init; } = [];
        [JsonPropertyName("daily_curve")] public List<EquityPoint> DailyCurve { get; init; } = [];
        [JsonPropertyName("monte_carlo")] public List<MonteCarloBand> MonteCarlo { get; init; } = [];
    }

    private sealed class BacktestReport
    {
        [JsonPropertyName("generated_at_utc")] public string GeneratedAtUtc { get; init; } = "";
        [JsonPropertyName("notice")] public string Notice { get; init; } = "Free & Open Source by advast (ace.lc) · 严禁倒卖";
        [JsonPropertyName("mode")] public string Mode { get; init; } = "";
        [JsonPropertyName("universe_count")] public int UniverseCount { get; init; }
        [JsonPropertyName("days")] public int Days { get; init; }
        [JsonPropertyName("init_equity")] public double InitEquity { get; init; }
        [JsonPropertyName("risk_pct")] public double RiskPct { get; init; }
        [JsonPropertyName("max_open_positions")] public int MaxOpenPositions { get; init; }
        [JsonPropertyName("fee_rate_per_side")] public double FeeRatePerSide { get; init; }
        [JsonPropertyName("funding_8h")] public double Funding8h { get; init; }
        [JsonPropertyName("baseline")] public SimResult Baseline { get; init; } = null!;
        [JsonPropertyName("double_slippage")] public SimResult DoubleSlippage { get; init; } = null!;
        [JsonPropertyName("no_dual_gate")] public SimResult NoDualGate { get; init; } = null!;
        [JsonPropertyName("elapsed_sec")] public double ElapsedSec { get; init; }
    }

    private sealed class CliOptions
    {
        public string Preset { get; set; } = "core12";
        public string Universe { get; set; } = "";
        public int Days { get; set; } = 90;
        public string LegacyCacheDir { get; set; } = "";
        public string ConfigPath { get; set; } = "";
        public string CacheDir { get; set; } = "";
        public string OutJson { get; set; } = "";
        public bool Refresh { get; set; }
        public double MinFetchVol { get; set; } = -1;
    }

    private static async Task<int> Main(string[] args)
    {
        var sw = Stopwatch.StartNew();
        var opt = ParseArgs(args);

        Console.WriteLine("==============================================================================");
        Console.WriteLine("AiTrade [Plan-A] Reproducible Backtest CLI (Zero Lookahead · Full Cost)");
        Console.WriteLine("Free & Open Source by advast · 可闻奇门 (https://ace.lc) · 严禁倒卖");
        Console.WriteLine("==============================================================================");

        var repoRoot = ResolveRepoRoot();
        var cfgPath = string.IsNullOrEmpty(opt.ConfigPath)
            ? Path.Combine(repoRoot, "config", "default_config.json")
            : opt.ConfigPath;
        var cfg = JsonSerializer.Deserialize<RuntimeConfig>(await File.ReadAllTextAsync(cfgPath), JsonOpts)
                  ?? throw new InvalidOperationException("Failed to read default_config.json");
        cfg.Normalize();

        var cacheDir = string.IsNullOrEmpty(opt.CacheDir)
            ? Path.Combine(repoRoot, "storage", "backtest_cache")
            : opt.CacheDir;
        Directory.CreateDirectory(cacheDir);

        List<SymbolData> symbols;
        Btc4hGateLookup btcGate;
        long evalStartOpenTs;
        long endCloseTs;
        string modeLabel;

        if (!string.IsNullOrEmpty(opt.LegacyCacheDir))
        {
            modeLabel = $"legacy_cache:{Path.GetFileName(opt.LegacyCacheDir.TrimEnd('/', '\\'))}";
            (symbols, btcGate, evalStartOpenTs, endCloseTs) = LoadLegacyCache(opt.LegacyCacheDir, cfg.AutoLeader);
        }
        else
        {
            var isAll = string.Equals(opt.Universe, "all", StringComparison.OrdinalIgnoreCase);
            modeLabel = isAll ? (opt.MinFetchVol == 0 ? "live_universe_all_eligible" : "live_universe_all") : $"live_preset_{opt.Preset}";
            var minFetchVol = opt.MinFetchVol >= 0 ? opt.MinFetchVol : cfg.AutoLeader.MinVolume24hUsdt;
            (symbols, btcGate, evalStartOpenTs, endCloseTs) = await FetchPublicMarketAsync(cacheDir, cfg, isAll, opt.Days, opt.Refresh, minFetchVol);
        }

        if (symbols.Count == 0)
        {
            Console.Error.WriteLine("Error: No symbol candle datasets loaded.");
            return 2;
        }

        var totalSlots = (int)((endCloseTs - symbols.Min(s => s.Ts[0])) / M15) + 8;
        var gridBaseTs = symbols.Min(s => s.Ts[0]);
        foreach (var sd in symbols)
        {
            sd.BuildSlotIndex(gridBaseTs, totalSlots);
        }

        Console.WriteLine($"[INFO] Mode={modeLabel} | Symbols={symbols.Count} | Eval={UtcYmd(evalStartOpenTs)} -> {UtcYmd(endCloseTs)}");
        var schedGated = BuildComboSchedule(symbols, btcGate, evalStartOpenTs, endCloseTs, cfg.AutoLeader, useDualGate: true);
        var schedNoGate = BuildComboSchedule(symbols, btcGate, evalStartOpenTs, endCloseTs, cfg.AutoLeader, useDualGate: false);

        var needLssb = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var needLeader = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var sc in new[] { schedGated, schedNoGate })
        {
            foreach (var st in sc.Steps)
            {
                foreach (var (sym, role) in st.Entries)
                {
                    if (role == "lssb") needLssb.Add(sym);
                    else needLeader.Add(sym);
                }
            }
        }

        Console.WriteLine($"[INFO] Precomputing production PreparedLssb ({needLssb.Count}) + PreparedLeader ({needLeader.Count}) signals...");
        var bundles = PrecomputeBundles(symbols, cfg, needLeader, needLssb);

        Console.WriteLine("[INFO] Running 3 simulations: Baseline (1x slip), 2x Slippage Stress, No Dual-Gate Ablation...");
        var symMap = symbols.ToDictionary(s => s.Symbol, s => s, StringComparer.OrdinalIgnoreCase);

        var baseline = RunSimulation(
            "Plan-A combo_lssb (Baseline)", symMap, bundles, schedGated, cfg,
            evalStartOpenTs, endCloseTs, initEq: 1000.0, slipMult: 1.0, funding8h: 0.0001, runMonteCarlo: true);
        var doubleSlip = RunSimulation(
            "Plan-A combo_lssb (2x Slippage)", symMap, bundles, schedGated, cfg,
            evalStartOpenTs, endCloseTs, initEq: 1000.0, slipMult: 2.0, funding8h: 0.0001, runMonteCarlo: false);
        var noGate = RunSimulation(
            "Ablation: Without Dual Gate", symMap, bundles, schedNoGate, cfg,
            evalStartOpenTs, endCloseTs, initEq: 1000.0, slipMult: 1.0, funding8h: 0.0001, runMonteCarlo: false);

        var report = new BacktestReport
        {
            GeneratedAtUtc = DateTime.UtcNow.ToString("O"),
            Mode = modeLabel,
            UniverseCount = symbols.Count,
            Days = (int)Math.Round((endCloseTs - evalStartOpenTs) / (double)DayMs),
            InitEquity = 1000.0,
            RiskPct = cfg.RiskPct,
            MaxOpenPositions = cfg.MaxOpenPositions,
            FeeRatePerSide = cfg.FeeRate,
            Funding8h = 0.0001,
            Baseline = baseline,
            DoubleSlippage = doubleSlip,
            NoDualGate = noGate,
            ElapsedSec = Math.Round(sw.Elapsed.TotalSeconds, 2)
        };

        PrintSummary(report);

        var outPath = string.IsNullOrEmpty(opt.OutJson)
            ? Path.Combine(cacheDir, "backtest_report.json")
            : opt.OutJson;
        var outDir = Path.GetDirectoryName(Path.GetFullPath(outPath));
        if (!string.IsNullOrEmpty(outDir)) Directory.CreateDirectory(outDir);
        await File.WriteAllTextAsync(outPath, JsonSerializer.Serialize(report, PrettyJsonOpts));
        Console.WriteLine($"[DONE] Report saved to: {outPath} (elapsed {report.ElapsedSec:F2}s)");
        Console.WriteLine("Free & Open Source by advast (ace.lc) · 严禁倒卖");
        return 0;
    }

    private static CliOptions ParseArgs(string[] args)
    {
        var opt = new CliOptions();
        for (var i = 0; i < args.Length; i++)
        {
            var a = args[i];
            string Next() => i + 1 < args.Length ? args[++i] : throw new ArgumentException($"Missing value for {a}");
            switch (a)
            {
                case "--preset": opt.Preset = Next(); break;
                case "--universe": opt.Universe = Next(); break;
                case "--days": opt.Days = Math.Max(7, int.Parse(Next(), CultureInfo.InvariantCulture)); break;
                case "--legacy-cache": opt.LegacyCacheDir = Next(); break;
                case "--config": opt.ConfigPath = Next(); break;
                case "--cache-dir": opt.CacheDir = Next(); break;
                case "--out-json": opt.OutJson = Next(); break;
                case "--min-fetch-vol": opt.MinFetchVol = Math.Max(0, double.Parse(Next(), CultureInfo.InvariantCulture)); break;
                case "--refresh": opt.Refresh = true; break;
                case "--help" or "-h":
                    Console.WriteLine("""
                    Usage:
                      dotnet run --project tools/AiTrade.Backtest -c Release -- [options]
                    Options:
                      --preset core12        Quick 12-symbol preset (default, ~25-45s on public API)
                      --universe all         Full USDT-FUTURES market scan with local resume cache
                      --min-fetch-vol <usdt> Override live 24h volume prefilter when fetching --universe all (0 = all eligible)
                      --days 90              Evaluation window in days (default: 90)
                      --legacy-cache <dir>   Load offline binary market_cache snapshot
                      --out-json <path>      Output JSON report path
                      --refresh              Ignore cached public candles and re-fetch
                    """);
                    Environment.Exit(0);
                    break;
            }
        }
        return opt;
    }

    private static string ResolveRepoRoot()
    {
        foreach (var start in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
        {
            var dir = new DirectoryInfo(start);
            for (var d = 0; d < 8 && dir is not null; d++, dir = dir.Parent)
            {
                if (File.Exists(Path.Combine(dir.FullName, "AiTrade.sln")) &&
                    Directory.Exists(Path.Combine(dir.FullName, "config")))
                    return dir.FullName;
            }
        }
        return Directory.GetCurrentDirectory();
    }

    private static (List<SymbolData> Symbols, Btc4hGateLookup BtcGate, long EvalStartOpenTs, long EndCloseTs)
        LoadLegacyCache(string dir, LeaderRotationConfig rot)
    {
        var manifestPath = Path.Combine(dir, "manifest.json");
        var manifest = JsonSerializer.Deserialize<LegacyManifest>(File.ReadAllText(manifestPath), JsonOpts)
                       ?? throw new InvalidOperationException("Invalid legacy manifest.json");
        var allRules = JsonSerializer.Deserialize<List<SymbolRule>>(File.ReadAllText(Path.Combine(dir, "contracts.json")), JsonOpts)
                       ?? throw new InvalidOperationException("Invalid legacy contracts.json");
        var ruleMap = allRules.ToDictionary(r => r.Symbol.Trim().ToUpperInvariant(), r => r, StringComparer.OrdinalIgnoreCase);
        var bl = new HashSet<string>(rot.Blacklist, StringComparer.OrdinalIgnoreCase);

        var binPath = Path.Combine(dir, "candles_15m.bin");
        var symbols = new List<SymbolData>();
        using (var fs = new FileStream(binPath, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20))
        using (var br = new BinaryReader(fs, Encoding.UTF8))
        {
            var magic = Encoding.ASCII.GetString(br.ReadBytes(8));
            if (magic != BinMagic) throw new InvalidOperationException($"Unexpected binary magic: {magic}");
            _ = br.ReadInt64(); // fetchTs
            _ = br.ReadInt64(); // evalTs
            _ = br.ReadInt64(); // endTs
            var count = br.ReadInt32();
            for (var i = 0; i < count; i++)
            {
                var sym = br.ReadString();
                var inDyn = br.ReadBoolean();
                var ts = ReadArray<long>(br);
                var o = ReadArray<double>(br);
                var h = ReadArray<double>(br);
                var l = ReadArray<double>(br);
                var c = ReadArray<double>(br);
                var v = ReadArray<double>(br);
                var v24 = ReadArray<double>(br);
                var c24 = ReadArray<double>(br);
                var h24 = ReadArray<bool>(br);
                if (!ruleMap.TryGetValue(sym, out var rule)) continue;
                var eligible =
                    sym.EndsWith("USDT", StringComparison.Ordinal) &&
                    !sym.Contains('_') &&
                    !bl.Contains(sym) &&
                    (!rot.ExcludeRwa || !rule.IsRwa) &&
                    (string.IsNullOrWhiteSpace(rule.SymbolType) || string.Equals(rule.SymbolType, "perpetual", StringComparison.OrdinalIgnoreCase)) &&
                    (string.IsNullOrWhiteSpace(rule.SymbolStatus) || string.Equals(rule.SymbolStatus, "normal", StringComparison.OrdinalIgnoreCase));
                symbols.Add(new SymbolData
                {
                    Symbol = sym,
                    Rule = rule,
                    EligibleBase = eligible,
                    InDynamicSuperset = inDyn,
                    Ts = ts,
                    Open = o,
                    High = h,
                    Low = l,
                    Close = c,
                    Vol = v,
                    Vol24h = v24,
                    Chg24h = c24,
                    Has24h = h24
                });
            }
        }

        List<Candle> btc4h = [];
        var h4Dir = Path.Combine(dir, "4h");
        if (Directory.Exists(h4Dir))
        {
            var btcFiles = Directory.GetFiles(h4Dir, "BTCUSDT*.json");
            if (btcFiles.Length > 0)
            {
                var f = JsonSerializer.Deserialize<CandleCacheFile>(File.ReadAllBytes(btcFiles[0]), JsonOpts);
                if (f is not null)
                {
                    btc4h = f.Bars.Where(r => r.Length >= 6)
                        .Select(r => new Candle((long)r[0], r[1], r[2], r[3], r[4], r[5]))
                        .ToList();
                }
            }
        }
        if (btc4h.Count == 0)
        {
            var btc15 = symbols.FirstOrDefault(s => s.Symbol == "BTCUSDT");
            if (btc15 is not null) btc4h = Resample4H(btc15);
        }

        var evalStartOpenTs = manifest.EvalStartCloseTs;
        var endCloseTs = manifest.EndCloseTs;
        return (symbols, new Btc4hGateLookup(btc4h), evalStartOpenTs, endCloseTs);
    }

    private static async Task<(List<SymbolData> Symbols, Btc4hGateLookup BtcGate, long EvalStartOpenTs, long EndCloseTs)>
        FetchPublicMarketAsync(string cacheDir, RuntimeConfig cfg, bool isAll, int days, bool refresh, double minFetchVol)
    {
        var client = new BitgetClient(new BitgetCredentials("https://api.bitget.com", "", "", "", 0));
        Console.WriteLine("[FETCH] Loading Bitget USDT-FUTURES contract rules & tickers...");
        var allRules = await client.GetAllSymbolRulesAsync(cfg.ProductType);
        var allTickers = await client.GetAllTickersAsync(cfg.ProductType);
        var ruleMap = allRules.ToDictionary(r => r.Symbol.Trim().ToUpperInvariant(), r => r, StringComparer.OrdinalIgnoreCase);
        var bl = new HashSet<string>(cfg.AutoLeader.Blacklist, StringComparer.OrdinalIgnoreCase);

        var targetSymbols = new List<string>();
        if (isAll)
        {
            foreach (var t in allTickers.OrderByDescending(x => x.UsdtVolume24h))
            {
                var sym = t.Symbol.Trim().ToUpperInvariant();
                if (!sym.EndsWith("USDT", StringComparison.Ordinal) || sym.Contains('_') || bl.Contains(sym)) continue;
                if (!ruleMap.TryGetValue(sym, out var rule)) continue;
                if (cfg.AutoLeader.ExcludeRwa && rule.IsRwa) continue;
                if (!string.IsNullOrWhiteSpace(rule.SymbolType) && !string.Equals(rule.SymbolType, "perpetual", StringComparison.OrdinalIgnoreCase)) continue;
                if (!string.IsNullOrWhiteSpace(rule.SymbolStatus) && !string.Equals(rule.SymbolStatus, "normal", StringComparison.OrdinalIgnoreCase)) continue;
                if (t.UsdtVolume24h < minFetchVol) continue;
                targetSymbols.Add(sym);
            }
        }
        else
        {
            targetSymbols.AddRange(Core12Symbols.Where(ruleMap.ContainsKey));
        }

        var nowMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var endCloseTs = nowMs - (((nowMs % M15) + M15) % M15);
        var evalStartOpenTs = endCloseTs - days * DayMs;
        var fetchStartTs = evalStartOpenTs - 35L * DayMs; // Full 31.25d LSSB warmup

        var dir15m = Path.Combine(cacheDir, "15m");
        Directory.CreateDirectory(dir15m);

        // Fetch BTC 4H for dual gate
        Console.WriteLine("[FETCH] Fetching BTCUSDT 4H candles for dual-gate regime filter...");
        var btc4h = await FetchSeriesAsync(client, "BTCUSDT", cfg.ProductType, "4H", H4, fetchStartTs - 30L * DayMs, endCloseTs,
            Path.Combine(cacheDir, "btc_4h.json"), refresh);

        var total = targetSymbols.Count;
        var done = 0;
        var bag = new ConcurrentBag<SymbolData>();
        using var sem = new SemaphoreSlim(6);

        var tasks = targetSymbols.Select(async sym =>
        {
            await sem.WaitAsync();
            try
            {
                var path = Path.Combine(dir15m, $"{sym}.json");
                var bars = await FetchSeriesAsync(client, sym, cfg.ProductType, "15m", M15, fetchStartTs, endCloseTs, path, refresh);
                if (bars.Count >= 120 && ruleMap.TryGetValue(sym, out var rule))
                {
                    bag.Add(BuildSymbolData(sym, rule, bars));
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[WARN] Skipping {sym}: {ex.Message}");
            }
            finally
            {
                var cur = Interlocked.Increment(ref done);
                if (cur % (isAll ? 10 : 2) == 0 || cur == total)
                {
                    Console.WriteLine($"[FETCH] Progress {cur}/{total} ({cur * 100 / Math.Max(1, total)}%)");
                }
                sem.Release();
            }
        });
        await Task.WhenAll(tasks);

        var list = bag.OrderBy(s => s.Symbol, StringComparer.OrdinalIgnoreCase).ToList();
        return (list, new Btc4hGateLookup(btc4h), evalStartOpenTs, endCloseTs);
    }

    private static async Task<List<Candle>> FetchSeriesAsync(
        BitgetClient client,
        string symbol,
        string productType,
        string granularity,
        long barMs,
        long startTs,
        long endCloseTs,
        string cacheFile,
        bool refresh)
    {
        var map = new Dictionary<long, Candle>();
        if (!refresh && File.Exists(cacheFile))
        {
            try
            {
                var cached = JsonSerializer.Deserialize<CandleCacheFile>(await File.ReadAllBytesAsync(cacheFile), JsonOpts);
                if (cached is not null)
                {
                    foreach (var r in cached.Bars)
                    {
                        if (r.Length >= 6) map[(long)r[0]] = new Candle((long)r[0], r[1], r[2], r[3], r[4], r[5]);
                    }
                }
            }
            catch { }
        }

        // Fast skip if cache already covers [startTs + 2d, endCloseTs - 4h]
        var hasFreshEnd = map.Count > 0 && map.Keys.Max() >= endCloseTs - 4 * H1;
        var hasOldStart = map.Count > 0 && map.Keys.Min() <= startTs + 2 * DayMs;
        if (!hasFreshEnd || !hasOldStart)
        {
            // Fetch recent batch
            if (!hasFreshEnd)
            {
                var recent = await RetryAsync(() => client.GetCandlesAsync(symbol, productType, granularity, 1000, 0, endCloseTs));
                foreach (var c in recent)
                {
                    if (c.Ts + barMs <= endCloseTs) map[c.Ts] = c;
                }
            }

            // Paginate backward via history-candles (limit 200)
            var cursor = map.Count > 0 ? map.Keys.Min() : endCloseTs;
            var emptyRounds = 0;
            while (cursor > startTs && emptyRounds < 2)
            {
                var page = await RetryAsync(() => client.GetHistoryCandlesAsync(symbol, productType, granularity, 200, cursor));
                if (page.Count == 0)
                {
                    emptyRounds++;
                    break;
                }
                var added = 0;
                var minTs = cursor;
                foreach (var c in page)
                {
                    if (c.Ts < minTs) minTs = c.Ts;
                    if (map.TryAdd(c.Ts, c)) added++;
                }
                if (added == 0 || minTs >= cursor)
                {
                    emptyRounds++;
                    cursor -= 200 * barMs;
                }
                else
                {
                    cursor = minTs;
                    emptyRounds = 0;
                }
            }

            var ordered = map.Values.OrderBy(c => c.Ts).ToList();
            var save = new CandleCacheFile
            {
                Symbol = symbol,
                Bars = ordered.Select(c => new[] { (double)c.Ts, c.Open, c.High, c.Low, c.Close, c.Volume }).ToList()
            };
            await File.WriteAllTextAsync(cacheFile, JsonSerializer.Serialize(save));
        }

        // Remove long flat placeholder stretches (>= 24 flat bars)
        var sorted = map.Values.Where(c => c.Ts + barMs <= endCloseTs).OrderBy(c => c.Ts).ToList();
        return StripFlatPlaceholders(sorted);
    }

    private static List<Candle> StripFlatPlaceholders(List<Candle> sorted)
    {
        if (sorted.Count < 30) return sorted;
        var keep = new bool[sorted.Count];
        Array.Fill(keep, true);
        var runStart = 0;
        for (var i = 1; i <= sorted.Count; i++)
        {
            var isFlat = i < sorted.Count &&
                         Math.Abs(sorted[i].High - sorted[i].Low) <= 1e-12 &&
                         Math.Abs(sorted[i].Close - sorted[i - 1].Close) <= 1e-12;
            if (!isFlat)
            {
                var runLen = i - runStart;
                if (runLen >= 24)
                {
                    for (var k = runStart; k < i; k++) keep[k] = false;
                }
                runStart = i;
            }
        }
        var res = new List<Candle>(sorted.Count);
        for (var i = 0; i < sorted.Count; i++)
            if (keep[i]) res.Add(sorted[i]);
        return res;
    }

    private static async Task<T> RetryAsync<T>(Func<Task<T>> action)
    {
        for (var attempt = 0; attempt < 4; attempt++)
        {
            try
            {
                return await action();
            }
            catch (BitgetException ex) when (ex.IsRateLimit || ex.HttpStatus >= 500 || ex.HttpStatus == 0)
            {
                await Task.Delay(350 * (attempt + 1));
            }
        }
        return await action();
    }

    private static SymbolData BuildSymbolData(string sym, SymbolRule rule, List<Candle> bars)
    {
        var n = bars.Count;
        var ts = new long[n];
        var o = new double[n];
        var h = new double[n];
        var l = new double[n];
        var c = new double[n];
        var v = new double[n];
        var qv = new double[n];
        for (var i = 0; i < n; i++)
        {
            var b = bars[i];
            ts[i] = b.Ts; o[i] = b.Open; h[i] = b.High; l[i] = b.Low; c[i] = b.Close; v[i] = b.Volume;
            qv[i] = b.Volume * b.Close;
        }
        var v24 = new double[n];
        var chg24 = new double[n];
        var has24 = new bool[n];
        double runQ = 0;
        var left = 0;
        for (var i = 0; i < n; i++)
        {
            var closeTs = ts[i] + M15;
            runQ += qv[i];
            while (left <= i && ts[left] < closeTs - DayMs)
            {
                runQ -= qv[left];
                left++;
            }
            v24[i] = runQ;
            if (i >= 96 && ts[i] - ts[i - 96] <= 98 * M15 && c[i - 96] > 0)
            {
                var refIdx = i - 96;
                var exact = Array.BinarySearch(ts, ts[i] - DayMs);
                if (exact >= 0 && c[exact] > 0) refIdx = exact;
                chg24[i] = c[i] / c[refIdx] - 1.0;
                has24[i] = true;
            }
        }
        return new SymbolData
        {
            Symbol = sym, Rule = rule, EligibleBase = true,
            Ts = ts, Open = o, High = h, Low = l, Close = c, Vol = v,
            Vol24h = v24, Chg24h = chg24, Has24h = has24
        };
    }

    private static List<Candle> Resample4H(SymbolData sd)
    {
        var list = new List<Candle>();
        long k0 = -1;
        double o = 0, h = 0, l = 0, c = 0, v = 0;
        var cnt = 0;
        for (var i = 0; i < sd.Count; i++)
        {
            var k = sd.Ts[i] - (((sd.Ts[i] % H4) + H4) % H4);
            if (k != k0)
            {
                if (cnt >= 14) list.Add(new Candle(k0, o, h, l, c, v));
                k0 = k; o = sd.Open[i]; h = sd.High[i]; l = sd.Low[i]; c = sd.Close[i]; v = sd.Vol[i]; cnt = 1;
            }
            else
            {
                if (sd.High[i] > h) h = sd.High[i];
                if (sd.Low[i] < l) l = sd.Low[i];
                c = sd.Close[i]; v += sd.Vol[i]; cnt++;
            }
        }
        if (cnt >= 14) list.Add(new Candle(k0, o, h, l, c, v));
        return list;
    }

    private static Dictionary<string, PreparedBundle> PrecomputeBundles(
        List<SymbolData> symbols,
        RuntimeConfig cfg,
        HashSet<string> needLeader,
        HashSet<string> needLssb)
    {
        var active = symbols.Where(s => needLeader.Contains(s.Symbol) || needLssb.Contains(s.Symbol)).ToList();
        var arr = new (string Sym, PreparedBundle Bundle)[active.Count];
        Parallel.For(0, active.Count, new ParallelOptions { MaxDegreeOfParallelism = Math.Clamp(Environment.ProcessorCount, 1, 4) }, idx =>
        {
            var sd = active[idx];
            var doLead = needLeader.Contains(sd.Symbol);
            var doLssb = needLssb.Contains(sd.Symbol);
            arr[idx] = (sd.Symbol, new PreparedBundle
            {
                Leader = doLead ? PreparedLeader.Prepare(sd, "15m", cfg.Leader) : null,
                Lssb = doLssb ? PreparedLssb.Prepare(sd, "15m", cfg.Strategy) : null,
                Atr15m = doLead ? ComputeAtrSeries(sd, cfg.Leader.AtrPeriod) : []
            });
        });
        var dict = new Dictionary<string, PreparedBundle>(active.Count, StringComparer.OrdinalIgnoreCase);
        foreach (var (s, b) in arr) dict[s] = b;
        return dict;
    }

    private static ComboSchedule BuildComboSchedule(
        List<SymbolData> allSymbols,
        Btc4hGateLookup btcGate,
        long startOpenTs,
        long endCloseTs,
        LeaderRotationConfig rot,
        bool useDualGate)
    {
        var eligibleBase = allSymbols.Where(s => s.EligibleBase).ToList();
        var totalSteps = (int)((endCloseTs - startOpenTs) / M15);
        var steps = new RoleStep[totalSteps];
        var half = Math.Max(1, rot.TopN / 2);

        Parallel.For(0, totalSteps, step =>
        {
            var tOpen = startOpenTs + step * M15;
            var prevBarTs = tOpen - M15;
            var breadthTotal = 0;
            var breadthUp = 0;
            var cands = new List<(SymbolData Sd, double Chg, double Vol, double TickBps)>(64);

            foreach (var sd in eligibleBase)
            {
                if (!sd.TryGetIdx(prevBarTs, out var pidx) || !sd.Has24h[pidx]) continue;
                var px = sd.Close[pidx];
                if (px <= 0) continue;
                var v24 = sd.Vol24h[pidx];
                var chg = sd.Chg24h[pidx];
                if (v24 >= 3_000_000.0)
                {
                    breadthTotal++;
                    if (chg > 0) breadthUp++;
                }
                if (v24 < rot.MinVolume24hUsdt) continue;
                var tb = sd.Rule.TickBps(px);
                if (tb > rot.MaxTickBps) continue;
                cands.Add((sd, chg, v24, tb));
            }

            var bullFrac = breadthTotal > 0 ? (double)breadthUp / breadthTotal : 0.5;
            var btcTrend = useDualGate && rot.UseBtc4hGate ? btcGate.TrendAt(tOpen) : 0;

            var picked = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var roleIndex = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var entries = new List<(string Symbol, string Role)>(rot.LssbTopLiquidN + rot.TopN);

            foreach (var m in cands
                         .Where(x => x.Vol >= rot.LssbMinVolUsdt && x.TickBps <= rot.LssbMaxTickBps)
                         .OrderByDescending(x => x.Vol)
                         .Take(rot.LssbTopLiquidN))
            {
                if (picked.Add(m.Sd.Symbol))
                {
                    roleIndex[m.Sd.Symbol] = entries.Count;
                    entries.Add((m.Sd.Symbol, "lssb"));
                }
            }

            var allowLong = !useDualGate || (bullFrac >= rot.BullBreadthMin && (!rot.UseBtc4hGate || btcTrend >= 0));
            var allowShort = !useDualGate || (bullFrac <= rot.BearBreadthMax && (!rot.UseBtc4hGate || btcTrend <= 0));
            var leaderPicked = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            void SelectLeader(string sym, string role)
            {
                if (!leaderPicked.Add(sym)) return;
                if (roleIndex.TryGetValue(sym, out var idx))
                {
                    // Leader track overrides lssb on overlap without duplicating the symbol (matches PortfolioEngine 50e8f61).
                    entries[idx] = (sym, role);
                    return;
                }
                if (picked.Add(sym))
                {
                    roleIndex[sym] = entries.Count;
                    entries.Add((sym, role));
                }
            }

            if (allowLong)
            {
                foreach (var g in cands
                             .Where(x => x.Chg >= rot.MinChange24h)
                             .OrderByDescending(x => x.Chg)
                             .ThenByDescending(x => x.Vol)
                             .Take(half))
                {
                    SelectLeader(g.Sd.Symbol, "leader_long");
                }
            }
            if (allowShort)
            {
                foreach (var l in cands
                             .Where(x => x.Chg <= -rot.MinChange24h && !leaderPicked.Contains(x.Sd.Symbol))
                             .OrderBy(x => x.Chg)
                             .ThenByDescending(x => x.Vol)
                             .Take(half))
                {
                    SelectLeader(l.Sd.Symbol, "leader_short");
                }
            }

            steps[step] = new RoleStep
            {
                Entries = entries.ToArray(),
                BullFrac = bullFrac,
                Btc4hTrend = btcTrend
            };
        });

        return new ComboSchedule { StartOpenTs = startOpenTs, Steps = steps };
    }

    private static double SlipFrac(SymbolRule rule, double px, double mult)
    {
        if (px <= 0 || mult <= 0) return 0;
        var baseBps = Math.Max(3.0, rule.TickBps(px) * 1.5);
        return (baseBps / 10_000.0) * mult;
    }

    private static SimResult RunSimulation(
        string name,
        Dictionary<string, SymbolData> symMap,
        Dictionary<string, PreparedBundle> bundles,
        ComboSchedule sched,
        RuntimeConfig cfg,
        long startOpenTs,
        long endCloseTs,
        double initEq,
        double slipMult,
        double funding8h,
        bool runMonteCarlo)
    {
        var lp = cfg.Leader;
        var sp = cfg.Strategy;
        var feeRate = cfg.FeeRate;
        var cash = initEq;
        var peakEq = initEq;
        var maxDdFrac = 0.0;
        var openPos = new Dictionary<string, OpenPos>(StringComparer.OrdinalIgnoreCase);
        var cooldownUntilBar = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        var trades = new List<TradeRecord>(256);
        var dailyCurve = new List<EquityPoint>(128);
        var monthStartEq = new Dictionary<string, double>();
        var monthEndEq = new Dictionary<string, double>();

        double totalFees = 0, totalFunding = 0, totalSlip = 0;
        var dailyHaltCount = 0;
        var ddHalted = false;
        long dailyCooloffUntilTs = 0;
        var leaderLossStreak = 0;
        long leaderThrottleUntilTs = 0;
        string curDay = "";
        double dayStartEq = initEq;
        string lastCurveDay = "";

        double ComputeEquity(long tOpen, bool useClose)
        {
            var eq = cash;
            foreach (var p in openPos.Values)
            {
                var sd = symMap[p.Symbol];
                var px = p.LastKnownPx;
                if (sd.TryGetIdx(tOpen, out var idx))
                    px = useClose ? sd.Close[idx] : sd.Open[idx];
                eq += p.Side == PositionSide.Long ? (px - p.EntryFill) * p.Qty : (p.EntryFill - px) * p.Qty;
            }
            return Math.Max(0.0, eq);
        }

        double TotalNotional(long tOpen)
        {
            double tot = 0;
            foreach (var p in openPos.Values)
            {
                var sd = symMap[p.Symbol];
                var px = sd.TryGetIdx(tOpen, out var idx) ? sd.Open[idx] : p.LastKnownPx;
                tot += p.Qty * px;
            }
            return tot;
        }

        void ClosePos(OpenPos p, double rawExit, long exitTs, string reason)
        {
            var sd = symMap[p.Symbol];
            var sf = SlipFrac(sd.Rule, rawExit, slipMult);
            var exitFill = p.Side == PositionSide.Long ? rawExit * (1.0 - sf) : rawExit * (1.0 + sf);
            var exitFee = p.Qty * exitFill * feeRate;
            var exitSlip = p.Qty * Math.Abs(exitFill - rawExit);
            var gross = p.Side == PositionSide.Long ? (exitFill - p.EntryFill) * p.Qty : (p.EntryFill - exitFill) * p.Qty;
            cash += gross - exitFee;
            totalFees += exitFee;
            totalSlip += exitSlip;
            var netPnl = gross - p.EntryFee - exitFee - p.FundingCost;
            var denomR = p.InitialStopDist * p.Qty;
            var rMult = denomR > 0 ? netPnl / denomR : 0;

            trades.Add(new TradeRecord
            {
                Symbol = p.Symbol,
                Role = p.Role,
                Side = p.Side.ToApiString(),
                Mode = p.Mode,
                EntryUtc = UtcIso(p.EntryBarTs),
                ExitUtc = UtcIso(exitTs),
                ExitTs = exitTs,
                ExitReason = reason,
                HoldBars = p.BarsSinceEntry,
                NetPnl = Math.Round(netPnl, 2),
                RMult = Math.Round(rMult, 3),
                EqBefore = Math.Round(p.EquityBefore, 2)
            });

            var cdBars = p.Role == "lssb" ? sp.CooldownHours * 4 : lp.CooldownBars;
            cooldownUntilBar[p.Symbol] = exitTs + cdBars * M15;
            openPos.Remove(p.Symbol);

            if (p.Role != "lssb" && lp.LossStreakTrigger > 0)
            {
                if (netPnl < 0)
                {
                    leaderLossStreak++;
                    if (leaderLossStreak >= lp.LossStreakTrigger)
                    {
                        leaderThrottleUntilTs = exitTs + Math.Max(1, lp.LossStreakHours) * H1;
                    }
                }
                else
                {
                    leaderLossStreak = 0;
                }
            }
        }

        for (var tOpen = startOpenTs; tOpen < endCloseTs; tOpen += M15)
        {
            var tClose = tOpen + M15;
            var prevBarTs = tOpen - M15;
            var eqOpen = ComputeEquity(tOpen, useClose: false);
            var dayKey = UtcYmd(tOpen);
            var ym = UtcYm(tOpen);
            if (!monthStartEq.ContainsKey(ym)) monthStartEq[ym] = eqOpen;
            if (dayKey != curDay) { curDay = dayKey; dayStartEq = eqOpen; }

            var step = sched.GetStep(tOpen);
            var entriesAllowed = !ddHalted && tOpen >= dailyCooloffUntilTs;

            // Entries
            if (entriesAllowed)
            {
                foreach (var (sym, role) in step.Entries)
                {
                    if (cfg.MaxOpenPositions > 0 && openPos.Count >= cfg.MaxOpenPositions) break;
                    if (openPos.ContainsKey(sym)) continue;
                    if (cooldownUntilBar.TryGetValue(sym, out var cdTs) && tOpen < cdTs) continue;
                    if (!symMap.TryGetValue(sym, out var sd)) continue;
                    if (!sd.TryGetIdx(prevBarTs, out var pidx) || !sd.TryGetIdx(tOpen, out var cidx)) continue;

                    var barOpen = sd.Open[cidx];
                    if (barOpen <= 0) continue;

                    var bundle = bundles[sym];
                    var sig = role == "lssb"
                        ? bundle.Lssb!.EvalAtOpen(pidx, barOpen)
                        : bundle.Leader!.EvalAtOpen(pidx, barOpen);
                    if (sig.Side == PositionSide.Flat) continue;
                    if (role == "leader_long" && sig.Side != PositionSide.Long) continue;
                    if (role == "leader_short" && sig.Side != PositionSide.Short) continue;

                    var sf = SlipFrac(sd.Rule, barOpen, slipMult);
                    var entryFill = sig.Side == PositionSide.Long ? barOpen * (1.0 + sf) : barOpen * (1.0 - sf);
                    var stop = sig.EffectiveStop(entryFill);
                    if (entryFill <= 0 || (sig.Side == PositionSide.Long && stop >= entryFill) || (sig.Side == PositionSide.Short && stop <= entryFill))
                        continue;
                    var stopDist = Math.Abs(entryFill - stop);
                    if (sig.MaxStopPct > 0 && stopDist > sig.MaxStopPct * entryFill * 1.05) continue;

                    var remTotal = Math.Max(0.0, cfg.MaxTotalNotional * eqOpen - TotalNotional(tOpen));
                    var remSym = Math.Max(0.0, cfg.MaxSymbolNotional * eqOpen);
                    var capNotional = Math.Min(remTotal, remSym);
                    if (capNotional <= 0) continue;

                    var effRiskPct = role != "lssb" && lp.LossStreakTrigger > 0 && tOpen < leaderThrottleUntilTs
                        ? cfg.RiskPct * lp.LossStreakRiskMult
                        : cfg.RiskPct;
                    var rawQty = capNotional / entryFill;
                    if (effRiskPct > 0)
                    {
                        var rq = PreparedLssb.SizeByRisk(eqOpen, entryFill, stop, effRiskPct);
                        if (rq > 0 && rq < rawQty) rawQty = rq;
                    }
                    var qty = sd.Rule.RoundSize(rawQty);
                    var notional = qty * entryFill;
                    if (qty <= 0 || notional < sd.Rule.MinUsdt) continue;

                    var entryFee = notional * feeRate;
                    var entrySlip = qty * Math.Abs(entryFill - barOpen);
                    cash -= entryFee;
                    totalFees += entryFee;
                    totalSlip += entrySlip;

                    openPos[sym] = new OpenPos
                    {
                        Symbol = sym,
                        Role = role,
                        Side = sig.Side,
                        Qty = qty,
                        EntryFill = entryFill,
                        EquityBefore = eqOpen,
                        Stop = stop,
                        StopTag = "stop",
                        Peak = entryFill,
                        InitialStopDist = stopDist,
                        EntryFee = entryFee,
                        EntrySlipUsdt = entrySlip,
                        EntryBarTs = tOpen,
                        LastKnownPx = barOpen,
                        Mode = sig.Mode
                    };
                }
            }

            // Intra-bar position management
            var active = openPos.Keys.ToList();
            foreach (var sym in active)
            {
                if (!openPos.TryGetValue(sym, out var p)) continue;
                var sd = symMap[sym];
                if (!sd.TryGetIdx(tOpen, out var idx)) continue;
                var bOpen = sd.Open[idx];
                var bHigh = sd.High[idx];
                var bLow = sd.Low[idx];
                var bClose = sd.Close[idx];

                // 1) Old hard stop check FIRST
                if (p.Stop > 0)
                {
                    if (p.Side == PositionSide.Long && bLow <= p.Stop)
                    {
                        ClosePos(p, bOpen <= p.Stop ? bOpen : p.Stop, tClose, p.StopTag);
                        continue;
                    }
                    if (p.Side == PositionSide.Short && bHigh >= p.Stop)
                    {
                        ClosePos(p, bOpen >= p.Stop ? bOpen : p.Stop, tClose, p.StopTag);
                        continue;
                    }
                }

                p.LastKnownPx = bClose;
                if (p.Side == PositionSide.Long) { if (bHigh > p.Peak) p.Peak = bHigh; }
                else { if (bLow < p.Peak) p.Peak = bLow; }

                var bundle = bundles[sym];
                // 2) Leader 3-stage ratchet (1.5R BE / 3.0R Chandelier)
                if (p.Role != "lssb" && p.InitialStopDist > 0)
                {
                    var maxGain = p.Side == PositionSide.Long ? p.Peak - p.EntryFill : p.EntryFill - p.Peak;
                    if (maxGain > 0)
                    {
                        double cand = 0;
                        var nextTag = p.StopTag;
                        if (lp.BreakevenR > 0 && maxGain >= lp.BreakevenR * p.InitialStopDist)
                        {
                            cand = p.Side == PositionSide.Long
                                ? p.EntryFill * (1.0 + lp.BreakevenOffsetPct)
                                : p.EntryFill * (1.0 - lp.BreakevenOffsetPct);
                            nextTag = "breakeven_stop";
                        }
                        var atrIdx = idx > 0 ? idx - 1 : idx;
                        var atr15 = atrIdx < bundle.Atr15m.Length ? bundle.Atr15m[atrIdx] : 0;
                        if (lp.TrailStartR > 0 && maxGain >= lp.TrailStartR * p.InitialStopDist && atr15 > 0)
                        {
                            var tr = p.Side == PositionSide.Long ? p.Peak - lp.TrailAtrMult * atr15 : p.Peak + lp.TrailAtrMult * atr15;
                            if (cand <= 0 || (p.Side == PositionSide.Long ? tr > cand : tr < cand))
                            {
                                cand = tr;
                                nextTag = "trail_stop";
                            }
                        }
                        if (cand > 0)
                        {
                            var fmt = sd.Rule.FormatPrice(cand);
                            if (double.TryParse(fmt, NumberStyles.Float, CultureInfo.InvariantCulture, out var aligned) && aligned > 0)
                            {
                                var bufOk = p.Side == PositionSide.Long ? aligned <= p.Peak * 0.997 : aligned >= p.Peak * 1.003;
                                var tighter = p.Stop <= 0 || (p.Side == PositionSide.Long ? aligned > p.Stop : aligned < p.Stop);
                                if (bufOk && tighter)
                                {
                                    var crossBe = (p.Side == PositionSide.Long && p.Stop < p.EntryFill && aligned >= p.EntryFill) ||
                                                  (p.Side == PositionSide.Short && p.Stop > p.EntryFill && aligned <= p.EntryFill);
                                    var imp = Math.Abs(aligned - p.Stop);
                                    if (crossBe || imp >= Math.Max(0.004 * p.EntryFill, 0.15 * p.InitialStopDist))
                                    {
                                        p.Stop = aligned;
                                        p.StopTag = nextTag;
                                        if ((p.Side == PositionSide.Long && bClose <= p.Stop) ||
                                            (p.Side == PositionSide.Short && bClose >= p.Stop))
                                        {
                                            ClosePos(p, p.Stop, tClose, p.StopTag);
                                            continue;
                                        }
                                    }
                                }
                            }
                        }
                    }
                }

                // 3) Funding & channel / max-hold exit
                p.BarsSinceEntry++;
                if (funding8h > 0 && tClose % H8 == 0)
                {
                    var f = p.Qty * bClose * funding8h;
                    cash -= f;
                    p.FundingCost += f;
                    totalFunding += f;
                }

                var exitReason = p.Role == "lssb"
                    ? bundle.Lssb!.ExitAt(idx, p.Side)
                    : bundle.Leader!.ExitAt(idx, p.Side);
                if (!string.IsNullOrEmpty(exitReason))
                {
                    ClosePos(p, bClose, tClose, exitReason);
                    continue;
                }
                var maxHold = p.Role == "lssb" ? sp.MaxHoldHours * 4 : lp.MaxHoldBars;
                if (maxHold > 0 && p.BarsSinceEntry >= maxHold)
                {
                    ClosePos(p, bClose, tClose, "time");
                }
            }

            // Risk breakers & daily curve
            var eqClose = ComputeEquity(tOpen, useClose: true);
            if (eqClose > peakEq) peakEq = eqClose;
            var dd = peakEq > 0 ? (peakEq - eqClose) / peakEq : 0;
            if (dd > maxDdFrac) maxDdFrac = dd;

            if (!ddHalted && cfg.MaxDdPct > 0 && dd >= cfg.MaxDdPct) ddHalted = true;
            if (cfg.DailyLossPct > 0 && dayStartEq > 0 && (dayStartEq - eqClose) / dayStartEq >= cfg.DailyLossPct && tClose >= dailyCooloffUntilTs)
            {
                dailyHaltCount++;
                dailyCooloffUntilTs = tClose + cfg.LossCooloffMin * 60_000L;
            }
            monthEndEq[ym] = eqClose;

            if (dayKey != lastCurveDay || tClose >= endCloseTs)
            {
                dailyCurve.Add(new EquityPoint
                {
                    Date = dayKey,
                    Equity = Math.Round(eqClose, 2),
                    DrawdownPct = Math.Round(dd * 100.0, 2)
                });
                lastCurveDay = dayKey;
            }
        }

        double openUpnl = 0, openFees = 0, openFunding = 0;
        foreach (var p in openPos.Values)
        {
            openUpnl += p.Side == PositionSide.Long ? (p.LastKnownPx - p.EntryFill) * p.Qty : (p.EntryFill - p.LastKnownPx) * p.Qty;
            openFees += p.EntryFee;
            openFunding += p.FundingCost;
        }
        var finalEq = Math.Max(0.0, cash + openUpnl);
        var realized = trades.Sum(t => t.NetPnl);
        var residual = finalEq - (initEq + realized - openFees - openFunding + openUpnl);

        var wins = trades.Count(t => t.NetPnl > 0);
        var grossW = trades.Where(t => t.NetPnl > 0).Sum(t => t.NetPnl);
        var grossL = Math.Abs(trades.Where(t => t.NetPnl < 0).Sum(t => t.NetPnl));
        var grossWR = trades.Where(t => t.RMult > 0).Sum(t => t.RMult);
        var grossLR = Math.Abs(trades.Where(t => t.RMult < 0).Sum(t => t.RMult));
        var top3 = trades.OrderByDescending(t => t.NetPnl).Take(3).Sum(t => t.NetPnl);

        var monthly = new List<MonthlyStat>();
        var byMonth = trades.GroupBy(t => UtcYm(t.ExitTs)).ToDictionary(g => g.Key, g => g.ToList());
        foreach (var ym in monthStartEq.Keys.OrderBy(x => x))
        {
            var stEq = monthStartEq[ym];
            var enEq = monthEndEq[ym];
            var mt = byMonth.GetValueOrDefault(ym) ?? [];
            var mw = mt.Count(t => t.NetPnl > 0);
            monthly.Add(new MonthlyStat
            {
                Month = ym,
                StartEquity = Math.Round(stEq, 2),
                EndEquity = Math.Round(enEq, 2),
                ReturnPct = stEq > 0 ? Math.Round((enEq - stEq) / stEq * 100.0, 2) : 0,
                Trades = mt.Count,
                WinRatePct = mt.Count > 0 ? Math.Round((double)mw / mt.Count * 100.0, 1) : 0,
                NetR = Math.Round(mt.Sum(t => t.RMult), 2)
            });
        }

        var mcBands = runMonteCarlo && trades.Count >= 10 ? RunMonteCarlo(trades, cfg.RiskPct) : [];

        return new SimResult
        {
            Name = name,
            WindowStartUtc = UtcIso(startOpenTs),
            WindowEndUtc = UtcIso(endCloseTs),
            InitEquity = Math.Round(initEq, 2),
            FinalEquity = Math.Round(finalEq, 2),
            NetProfit = Math.Round(finalEq - initEq, 2),
            ReturnPct = Math.Round((finalEq - initEq) / initEq * 100.0, 2),
            MaxDrawdownPct = Math.Round(maxDdFrac * 100.0, 2),
            ProfitFactorUsdt = grossL > 0 ? Math.Round(grossW / grossL, 3) : 999.0,
            ProfitFactorR = grossLR > 0 ? Math.Round(grossWR / grossLR, 3) : 999.0,
            Trades = trades.Count,
            LongTrades = trades.Count(t => t.Side == "long"),
            ShortTrades = trades.Count(t => t.Side == "short"),
            LssbTrades = trades.Count(t => t.Role == "lssb"),
            LeaderTrades = trades.Count(t => t.Role != "lssb"),
            Wins = wins,
            WinRatePct = trades.Count > 0 ? Math.Round((double)wins / trades.Count * 100.0, 1) : 0,
            NetR = Math.Round(trades.Sum(t => t.RMult), 2),
            TotalFeesUsdt = Math.Round(totalFees, 2),
            TotalFundingUsdt = Math.Round(totalFunding, 2),
            EstSlippageUsdt = Math.Round(totalSlip, 2),
            ExTop3NetPnl = Math.Round(realized - top3, 2),
            AccountingResidual = Math.Round(residual, 4),
            DailyHaltCount = dailyHaltCount,
            MaxDdHalted = ddHalted,
            Monthly = monthly,
            DailyCurve = dailyCurve,
            MonteCarlo = mcBands
        };
    }

    private static List<MonteCarloBand> RunMonteCarlo(List<TradeRecord> trades, double riskPct)
    {
        // Per-trade fractional equity returns, with edge haircut matching ace.lc methodology
        var rets = trades.Select(t => t.EqBefore > 0 ? Math.Clamp(t.NetPnl / t.EqBefore, -0.5, 2.0) : t.RMult * riskPct).ToArray();
        var mean = rets.Average();
        var n = rets.Length;
        const int runs = 10_000;
        var specs = new[]
        {
            (Haircut: 0, Label: "历史重演 / Historical (0% haircut)"),
            (Haircut: 35, Label: "务实理性锚点 / Realistic Anchor (35% haircut)"),
            (Haircut: 55, Label: "淡季承压 / Adverse Regime (55% haircut)")
        };

        var bands = new List<MonteCarloBand>();
        var rng = new Random(20261228);
        var finalRets = new double[runs];
        var maxDds = new double[runs];

        foreach (var (haircut, label) in specs)
        {
            var shift = mean > 0 ? mean * (haircut / 100.0) : 0.0;
            var losses = 0;
            for (var r = 0; r < runs; r++)
            {
                double eq = 1.0, peak = 1.0, mdd = 0.0;
                for (var k = 0; k < n; k++)
                {
                    var sample = rets[rng.Next(n)] - shift;
                    eq *= Math.Max(0.05, 1.0 + sample);
                    if (eq > peak) peak = eq;
                    var dd = (peak - eq) / peak;
                    if (dd > mdd) mdd = dd;
                }
                var totRet = (eq - 1.0) * 100.0;
                finalRets[r] = totRet;
                maxDds[r] = mdd * 100.0;
                if (totRet < 0) losses++;
            }
            Array.Sort(finalRets);
            Array.Sort(maxDds);
            double Pct(double[] a, double p) => Math.Round(a[Math.Clamp((int)(p * (a.Length - 1)), 0, a.Length - 1)], 1);

            bands.Add(new MonteCarloBand
            {
                HaircutPct = haircut,
                Label = label,
                P10ReturnPct = Pct(finalRets, 0.10),
                P25ReturnPct = Pct(finalRets, 0.25),
                P50ReturnPct = Pct(finalRets, 0.50),
                P75ReturnPct = Pct(finalRets, 0.75),
                P90ReturnPct = Pct(finalRets, 0.90),
                LossProbPct = Math.Round((double)losses / runs * 100.0, 1),
                P50MaxDdPct = Pct(maxDds, 0.50),
                P90MaxDdPct = Pct(maxDds, 0.90)
            });
        }
        return bands;
    }

    private static void PrintSummary(BacktestReport r)
    {
        Console.WriteLine("------------------------------------------------------------------------------");
        foreach (var s in new[] { r.Baseline, r.DoubleSlippage, r.NoDualGate })
        {
            Console.WriteLine(
                $"  {s.Name,-34} | Ret {s.ReturnPct,7:+0.0;-0.0}% | MaxDD {s.MaxDrawdownPct,5:0.0}% | PF {s.ProfitFactorUsdt,5:0.00} | " +
                $"Trades {s.Trades,3} (W {s.WinRatePct,4:0.0}%) | exTop3 {s.ExTop3NetPnl,+7:0.0}U");
        }
        Console.WriteLine("------------------------------------------------------------------------------");
        Console.WriteLine($"  Monthly (Baseline): {string.Join(" | ", r.Baseline.Monthly.Select(m => $"{m.Month}: {m.ReturnPct:+0.0;-0.0}% ({m.Trades}t)"))}");
        Console.WriteLine($"  Costs (Baseline):   Fees={r.Baseline.TotalFeesUsdt:F2}U  Slip={r.Baseline.EstSlippageUsdt:F2}U  Funding={r.Baseline.TotalFundingUsdt:F2}U  Residual={r.Baseline.AccountingResidual:F4}U");
        if (r.Baseline.MonteCarlo.Count > 0)
        {
            Console.WriteLine("  Monte Carlo (10,000 runs, compounded edge-haircut):");
            foreach (var mc in r.Baseline.MonteCarlo)
            {
                Console.WriteLine(
                    $"    -{mc.HaircutPct,2}% edge | Median {mc.P50ReturnPct,+6:0.0}% | IQR [{mc.P25ReturnPct:+0.0;-0.0}%, {mc.P75ReturnPct:+0.0;-0.0}%] | " +
                    $"LossProb {mc.LossProbPct,4:0.0}% | DD50 {mc.P50MaxDdPct,4:0.0}% (DD90 {mc.P90MaxDdPct,4:0.0}%)");
            }
        }
        Console.WriteLine("------------------------------------------------------------------------------");
    }

    private static double[] ComputeAtrSeries(IReadOnlyList<Candle> bars, int period)
    {
        var n = bars.Count;
        var outArr = new double[n];
        if (period <= 0 || n <= period) return outArr;
        var trs = new double[n];
        for (var i = 0; i < n; i++)
        {
            var tr = bars[i].High - bars[i].Low;
            if (i > 0)
            {
                tr = Math.Max(tr, Math.Max(Math.Abs(bars[i].High - bars[i - 1].Close), Math.Abs(bars[i].Low - bars[i - 1].Close)));
            }
            trs[i] = tr;
        }
        var sum = 0.0;
        for (var i = 0; i < n; i++)
        {
            sum += trs[i];
            if (i >= period)
            {
                sum -= trs[i - period];
                outArr[i] = sum / period;
            }
        }
        return outArr;
    }

    private static (double[] Values, bool[] Valid) ComputeEmaSeries(double[] vals, int period)
    {
        var n = vals.Length;
        var outArr = new double[n];
        var valid = new bool[n];
        if (period <= 0 || n == 0) return (outArr, valid);
        var k = 2.0 / (period + 1);
        var e = vals[0];
        for (var i = 0; i < n; i++)
        {
            if (i > 0) e = vals[i] * k + e * (1.0 - k);
            if (i >= period - 1)
            {
                outArr[i] = e;
                valid[i] = true;
            }
        }
        return (outArr, valid);
    }

    private static T[] ReadArray<T>(BinaryReader br) where T : unmanaged
    {
        var len = br.ReadInt32();
        var arr = new T[len];
        if (len == 0) return arr;
        var bytes = MemoryMarshal.AsBytes(arr.AsSpan());
        var read = 0;
        while (read < bytes.Length)
        {
            var n = br.Read(bytes[read..]);
            if (n <= 0) throw new EndOfStreamException();
            read += n;
        }
        return arr;
    }

    private static string UtcIso(long ms) => DateTimeOffset.FromUnixTimeMilliseconds(ms).ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);
    private static string UtcYmd(long ms) => DateTimeOffset.FromUnixTimeMilliseconds(ms).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    private static string UtcYm(long ms) => DateTimeOffset.FromUnixTimeMilliseconds(ms).ToString("yyyy-MM", CultureInfo.InvariantCulture);
}
