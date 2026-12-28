using AiTrade.Core.Bitget;

namespace AiTrade.Core.Strategy;

public sealed class PreparedLeader : IPreparedStrategy
{
    public const long TwoHourMs = 7_200_000;

    private readonly IReadOnlyList<Candle> _bars;
    private readonly LeaderParams _p;
    private readonly IReadOnlyList<Candle> _anchor2H;
    private readonly int[] _align2H;

    private readonly double[] _hEmaFast;
    private readonly bool[] _hEmaFastOk;
    private readonly double[] _hEmaSlow;
    private readonly bool[] _hEmaSlowOk;

    private readonly double[] _primAtr;
    private readonly double[] _volSma;
    private readonly bool[] _volSmaOk;
    private readonly double[] _hEntry;
    private readonly bool[] _hEntryOk;
    private readonly double[] _lEntry;
    private readonly bool[] _lEntryOk;
    private readonly double[] _lExit;
    private readonly bool[] _lExitOk;
    private readonly double[] _hExit;
    private readonly bool[] _hExitOk;

    private PreparedLeader(
        IReadOnlyList<Candle> bars,
        LeaderParams p,
        IReadOnlyList<Candle> anchor2H,
        int[] align2H,
        double[] hEmaFast,
        bool[] hEmaFastOk,
        double[] hEmaSlow,
        bool[] hEmaSlowOk,
        double[] primAtr,
        double[] volSma,
        bool[] volSmaOk,
        double[] hEntry,
        bool[] hEntryOk,
        double[] lEntry,
        bool[] lEntryOk,
        double[] lExit,
        bool[] lExitOk,
        double[] hExit,
        bool[] hExitOk)
    {
        _bars = bars;
        _p = p;
        _anchor2H = anchor2H;
        _align2H = align2H;
        _hEmaFast = hEmaFast;
        _hEmaFastOk = hEmaFastOk;
        _hEmaSlow = hEmaSlow;
        _hEmaSlowOk = hEmaSlowOk;
        _primAtr = primAtr;
        _volSma = volSma;
        _volSmaOk = volSmaOk;
        _hEntry = hEntry;
        _hEntryOk = hEntryOk;
        _lEntry = lEntry;
        _lEntryOk = lEntryOk;
        _lExit = lExit;
        _lExitOk = lExitOk;
        _hExit = hExit;
        _hExitOk = hExitOk;
    }

    public int Completed2HCount => _anchor2H.Count;

    public static int RequiredWarmupBars(string granularity, LeaderParams rawParams)
    {
        var barMs = PreparedLssb.ParseBarIntervalMs(granularity);
        var scale2H = Math.Max(1, (int)(TwoHourMs / barMs));
        var p = rawParams.CloneWithDefaults();
        var needHtf = (p.HtfEmaSlow + 8) * scale2H + scale2H;
        var needPrim = Math.Max(p.EntryBars, p.ExitBars) + p.AtrPeriod + 20;
        return Math.Max(needHtf, needPrim);
    }

    public static (List<Candle> Anchor, int[] AlignIdx) ResampleCompleted2H(IReadOnlyList<Candle> bars, long barMs)
    {
        var n = bars.Count;
        var alignIdx = new int[n];
        Array.Fill(alignIdx, -1);
        if (n == 0 || barMs <= 0 || barMs > TwoHourMs)
        {
            return ([], alignIdx);
        }

        if (barMs == TwoHourMs)
        {
            var copy = bars.ToList();
            for (var i = 0; i < n; i++) alignIdx[i] = i;
            return (copy, alignIdx);
        }

        var need = (int)(TwoHourMs / barMs);
        var minCount = Math.Max(1, need - 2);
        var anchor = new List<Candle>(n / need + 4);
        var grp = new List<int>(need + 1);
        long k0 = -1;

        void Flush()
        {
            if (grp.Count < minCount) return;
            var last = bars[grp[^1]];
            if (last.Ts + barMs != k0 + TwoHourMs) return;
            var first = bars[grp[0]];
            var hi = first.High;
            var lo = first.Low;
            var vol = 0.0;
            foreach (var idx in grp)
            {
                var c = bars[idx];
                if (c.High > hi) hi = c.High;
                if (c.Low < lo) lo = c.Low;
                vol += c.Volume;
            }
            anchor.Add(new Candle(k0, first.Open, hi, lo, last.Close, vol));
        }

        for (var i = 0; i < n; i++)
        {
            var c = bars[i];
            var rem = ((c.Ts % TwoHourMs) + TwoHourMs) % TwoHourMs;
            var k = c.Ts - rem;
            if (k != k0)
            {
                if (grp.Count > 0) Flush();
                k0 = k;
                grp.Clear();
            }
            grp.Add(i);
        }
        if (grp.Count > 0) Flush();

        var hPtr = -1;
        var nh = anchor.Count;
        for (var i = 0; i < n; i++)
        {
            var barClose = bars[i].Ts + barMs;
            while (hPtr + 1 < nh && anchor[hPtr + 1].Ts + TwoHourMs <= barClose)
            {
                hPtr++;
            }
            alignIdx[i] = hPtr;
        }
        return (anchor, alignIdx);
    }

    public static PreparedLeader Prepare(IReadOnlyList<Candle> bars, string granularity, LeaderParams rawParams)
    {
        var p = rawParams.CloneWithDefaults();
        var barMs = PreparedLssb.ParseBarIntervalMs(granularity);
        var (anchor2H, align2H) = ResampleCompleted2H(bars, barMs);

        var aCloses = new double[anchor2H.Count];
        for (var i = 0; i < anchor2H.Count; i++) aCloses[i] = anchor2H[i].Close;

        var nB = bars.Count;
        var bHighs = new double[nB];
        var bLows = new double[nB];
        var bVols = new double[nB];
        for (var i = 0; i < nB; i++)
        {
            bHighs[i] = bars[i].High;
            bLows[i] = bars[i].Low;
            bVols[i] = bars[i].Volume;
        }

        var (hEmaFast, hEmaFastOk) = PreparedLssb.EmaSeries(aCloses, p.HtfEmaFast);
        var (hEmaSlow, hEmaSlowOk) = PreparedLssb.EmaSeries(aCloses, p.HtfEmaSlow);
        var primAtr = PreparedLssb.AtrSeries(bars, p.AtrPeriod);
        var (volSma, volSmaOk) = PreparedLssb.SmaSeries(bVols, 20);
        var (hEntry, _, hEntryOk) = PreparedLssb.PriorExtWithAge(bHighs, p.EntryBars, findMax: true);
        var (lEntry, _, lEntryOk) = PreparedLssb.PriorExtWithAge(bLows, p.EntryBars, findMax: false);
        var (lExit, _, lExitOk) = PreparedLssb.PriorExtWithAge(bLows, p.ExitBars, findMax: false);
        var (hExit, _, hExitOk) = PreparedLssb.PriorExtWithAge(bHighs, p.ExitBars, findMax: true);

        return new PreparedLeader(
            bars, p, anchor2H, align2H,
            hEmaFast, hEmaFastOk, hEmaSlow, hEmaSlowOk,
            primAtr, volSma, volSmaOk,
            hEntry, hEntryOk, lEntry, lEntryOk,
            lExit, lExitOk, hExit, hExitOk);
    }

    public LssbSignal EvalSignal(int i)
    {
        if (i < 1 || i >= _bars.Count)
            return new LssbSignal(PositionSide.Flat, "", 0, _p.StopAtrMult, _p.MinStopPct, _p.MaxStopPct, "insufficient_bars");

        var minBar = Math.Max(_p.AtrPeriod, Math.Max(_p.EntryBars, _p.ExitBars));
        if (i < minBar)
            return new LssbSignal(PositionSide.Flat, "", 0, _p.StopAtrMult, _p.MinStopPct, _p.MaxStopPct, "leader_warmup_bars");

        var hi = _align2H[i];
        if (hi < _p.HtfEmaSlow || hi < 1)
            return new LssbSignal(PositionSide.Flat, "", 0, _p.StopAtrMult, _p.MinStopPct, _p.MaxStopPct, "leader_warmup_2h");
        if (!_hEmaFastOk[hi] || !_hEmaFastOk[hi - 1] || !_hEmaSlowOk[hi])
            return new LssbSignal(PositionSide.Flat, "", 0, _p.StopAtrMult, _p.MinStopPct, _p.MaxStopPct, "leader_warmup_ema");

        var atr = _primAtr[i];
        if (atr <= 0)
            return new LssbSignal(PositionSide.Flat, "", 0, _p.StopAtrMult, _p.MinStopPct, _p.MaxStopPct, "insufficient_atr");
        if (!_hEntryOk[i] || !_lEntryOk[i] || !_lExitOk[i] || !_hExitOk[i])
            return new LssbSignal(PositionSide.Flat, "", atr, _p.StopAtrMult, _p.MinStopPct, _p.MaxStopPct, "leader_warmup_levels");

        var cur = _bars[i];
        var rng = cur.High - cur.Low;
        if (rng <= 0)
            return new LssbSignal(PositionSide.Flat, "", atr, _p.StopAtrMult, _p.MinStopPct, _p.MaxStopPct, "zero_range");

        var c2h = _anchor2H[hi].Close;
        var up2h = c2h > _hEmaFast[hi] && _hEmaFast[hi] > _hEmaSlow[hi] && _hEmaFast[hi] >= _hEmaFast[hi - 1];
        var dn2h = c2h < _hEmaFast[hi] && _hEmaFast[hi] < _hEmaSlow[hi] && _hEmaFast[hi] <= _hEmaFast[hi - 1];
        if (!up2h && !dn2h)
            return new LssbSignal(PositionSide.Flat, "", atr, _p.StopAtrMult, _p.MinStopPct, _p.MaxStopPct, "leader_regime_neutral");

        var volOk = _p.BoVolMult <= 0 || (_volSmaOk[i] && _volSma[i] > 0 && cur.Volume / _volSma[i] >= _p.BoVolMult);
        if (!volOk)
            return new LssbSignal(PositionSide.Flat, "", atr, _p.StopAtrMult, _p.MinStopPct, _p.MaxStopPct, "leader_low_vol");

        if (up2h && cur.Close > _hEntry[i] && (cur.Close - cur.Low) / rng >= _p.BoCloseFrac)
        {
            return new LssbSignal(PositionSide.Long, "leader_bo_long", atr, _p.StopAtrMult, _p.MinStopPct, _p.MaxStopPct, "leader_bo_long");
        }
        if (dn2h && _p.AllowShort && cur.Close < _lEntry[i] && (cur.High - cur.Close) / rng >= _p.BoCloseFrac)
        {
            return new LssbSignal(PositionSide.Short, "leader_bo_short", atr, _p.StopAtrMult, _p.MinStopPct, _p.MaxStopPct, "leader_bo_short");
        }

        return new LssbSignal(PositionSide.Flat, "", atr, _p.StopAtrMult, _p.MinStopPct, _p.MaxStopPct, "leader_no_breakout");
    }

    public LssbSignal EvalAtOpen(int sigIdx, double nextOpen)
    {
        var sig = EvalSignal(sigIdx);
        if (sig.Side == PositionSide.Flat) return sig;
        var stop = sig.EffectiveStop(nextOpen);
        if (nextOpen <= 0 || (sig.Side == PositionSide.Long && stop >= nextOpen) || (sig.Side == PositionSide.Short && stop <= nextOpen))
        {
            return sig with { Side = PositionSide.Flat, Reason = "entry_gap_invalid_stop" };
        }
        var dist = Math.Abs(nextOpen - stop);
        const double eps = 1e-12;
        if (sig.MinStopPct > 0 && dist < sig.MinStopPct * nextOpen * (1.0 - eps))
        {
            return sig with { Side = PositionSide.Flat, Reason = "entry_gap_thin_stop" };
        }
        if (sig.MaxStopPct > 0 && dist > sig.MaxStopPct * nextOpen * (1.0 + eps))
        {
            return sig with { Side = PositionSide.Flat, Reason = "entry_gap_wide_stop" };
        }
        return sig;
    }

    public string ExitAt(int j, PositionSide side)
    {
        if (j < 0 || j >= _bars.Count || side == PositionSide.Flat) return string.Empty;
        if (side == PositionSide.Long && _lExitOk[j] && _bars[j].Close < _lExit[j]) return "channel_10";
        if (side == PositionSide.Short && _hExitOk[j] && _bars[j].Close > _hExit[j]) return "channel_10";
        return string.Empty;
    }

    public SymbolTelemetry BuildTelemetry(string granularity, double mark)
    {
        var need = RequiredWarmupBars(granularity, _p);
        if (_bars.Count == 0)
        {
            return new SymbolTelemetry { StrategyType = "leader_2h15m", NeedBars = need, LastSignalStatus = "no_bars" };
        }

        var i = _bars.Count - 1;
        var hi = _align2H[i];
        var warmupReady = false;
        var regime = "warmup";
        double close2H = 0, emaFast = 0, emaSlow = 0;

        if (hi >= 0 && hi < _anchor2H.Count)
        {
            close2H = _anchor2H[hi].Close;
            if (_hEmaFastOk[hi]) emaFast = _hEmaFast[hi];
            if (_hEmaSlowOk[hi]) emaSlow = _hEmaSlow[hi];
            if (hi >= _p.HtfEmaSlow && hi >= 1 && _hEmaFastOk[hi] && _hEmaFastOk[hi - 1] && _hEmaSlowOk[hi])
            {
                warmupReady = true;
                var up2h = close2H > emaFast && emaFast > emaSlow && emaFast >= _hEmaFast[hi - 1];
                var dn2h = close2H < emaFast && emaFast < emaSlow && emaFast <= _hEmaFast[hi - 1];
                regime = up2h ? "up2h" : dn2h ? "dn2h" : "neutral";
            }
        }

        var atr = _primAtr[i];
        var refPx = mark > 0 ? mark : _bars[i].Close;
        double slLong = 0, slShort = 0, stopPctEst = 0;
        if (refPx > 0)
        {
            var rawDist = Math.Max(_p.StopAtrMult * atr, _p.MinStopPct * refPx);
            stopPctEst = rawDist / refPx;
            var cappedDist = _p.MaxStopPct > 0 && rawDist > _p.MaxStopPct * refPx ? _p.MaxStopPct * refPx : rawDist;
            slLong = refPx - cappedDist;
            slShort = refPx + cappedDist;
        }

        var sig = EvalAtOpen(i, refPx);
        var status = sig.Side != PositionSide.Flat ? $"{sig.Side.ToApiString()}:{sig.Mode}" : sig.Reason;

        return new SymbolTelemetry
        {
            StrategyType = "leader_2h15m",
            WarmupReady = warmupReady,
            BarsCount = _bars.Count,
            NeedBars = need,
            Completed2HBars = _anchor2H.Count,
            LastBarTs = _bars[i].Ts,
            Regime = regime,
            Close2H = close2H,
            Ema20_2H = emaFast,
            Ema50_2H = emaSlow,
            AtrPrim = atr,
            EntryHigh20 = _hEntryOk[i] ? _hEntry[i] : 0,
            EntryLow20 = _lEntryOk[i] ? _lEntry[i] : 0,
            ExitLow10 = _lExitOk[i] ? _lExit[i] : 0,
            ExitHigh10 = _hExitOk[i] ? _hExit[i] : 0,
            StopPctEst = Math.Round(stopPctEst * 100.0, 2),
            RelVol = _volSmaOk[i] && _volSma[i] > 0 ? _bars[i].Volume / _volSma[i] : 0,
            SuggestedLongSl = slLong,
            SuggestedShortSl = slShort,
            LastSignalStatus = status
        };
    }
}
