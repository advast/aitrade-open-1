using AiTrade.Core.Bitget;

namespace AiTrade.Core.Strategy;

public sealed class PreparedLssb : IPreparedStrategy
{
    public const long HourMs = 3_600_000;

    private readonly IReadOnlyList<Candle> _bars;
    private readonly LssbParams _p;
    private readonly int _scale;
    private readonly IReadOnlyList<Candle> _anchor;
    private readonly int[] _alignIdx;
    private readonly bool[] _is1HClose;

    private readonly double[] _hAtr14;
    private readonly double[] _hAtr56;
    private readonly double[] _hEmaFast;
    private readonly bool[] _hEmaFastOk;
    private readonly double[] _hEmaSlow;
    private readonly bool[] _hEmaSlowOk;
    private readonly double[] _xlExit;
    private readonly bool[] _xlExitOk;
    private readonly double[] _xhExit;
    private readonly bool[] _xhExitOk;

    private readonly double[] _primAtr;
    private readonly double[] _volSma;
    private readonly bool[] _volSmaOk;
    private readonly double[] _hBo;
    private readonly bool[] _hBoOk;
    private readonly double[] _lBo;
    private readonly bool[] _lBoOk;
    private readonly double[] _lTrap;
    private readonly int[] _lTrapAge;
    private readonly bool[] _lTrapOk;
    private readonly double[] _hTrap48;
    private readonly int[] _hTrapAge;
    private readonly bool[] _hTrap48Ok;

    private PreparedLssb(
        IReadOnlyList<Candle> bars,
        LssbParams p,
        int scale,
        IReadOnlyList<Candle> anchor,
        int[] alignIdx,
        bool[] is1HClose,
        double[] hAtr14,
        double[] hAtr56,
        double[] hEmaFast,
        bool[] hEmaFastOk,
        double[] hEmaSlow,
        bool[] hEmaSlowOk,
        double[] xlExit,
        bool[] xlExitOk,
        double[] xhExit,
        bool[] xhExitOk,
        double[] primAtr,
        double[] volSma,
        bool[] volSmaOk,
        double[] hBo,
        bool[] hBoOk,
        double[] lBo,
        bool[] lBoOk,
        double[] lTrap,
        int[] lTrapAge,
        bool[] lTrapOk,
        double[] hTrap48,
        int[] hTrapAge,
        bool[] hTrap48Ok)
    {
        _bars = bars;
        _p = p;
        _scale = scale;
        _anchor = anchor;
        _alignIdx = alignIdx;
        _is1HClose = is1HClose;
        _hAtr14 = hAtr14;
        _hAtr56 = hAtr56;
        _hEmaFast = hEmaFast;
        _hEmaFastOk = hEmaFastOk;
        _hEmaSlow = hEmaSlow;
        _hEmaSlowOk = hEmaSlowOk;
        _xlExit = xlExit;
        _xlExitOk = xlExitOk;
        _xhExit = xhExit;
        _xhExitOk = xhExitOk;
        _primAtr = primAtr;
        _volSma = volSma;
        _volSmaOk = volSmaOk;
        _hBo = hBo;
        _hBoOk = hBoOk;
        _lBo = lBo;
        _lBoOk = lBoOk;
        _lTrap = lTrap;
        _lTrapAge = lTrapAge;
        _lTrapOk = lTrapOk;
        _hTrap48 = hTrap48;
        _hTrapAge = hTrapAge;
        _hTrap48Ok = hTrap48Ok;
    }

    public int Scale => _scale;
    public int Completed1HCount => _anchor.Count;

    public static long ParseBarIntervalMs(string granularity) => granularity.Trim().ToUpperInvariant() switch
    {
        "1M" => 60_000,
        "5M" => 300_000,
        "15M" => 900_000,
        "30M" or "30MIN" => 1_800_000,
        "1H" or "60M" => 3_600_000,
        "2H" or "120M" => 7_200_000,
        _ => throw new ArgumentException($"不支持的 K 线周期 {granularity}（LSSB 需要 <= 1H）", nameof(granularity))
    };

    public static int RequiredWarmupBars(string granularity, LssbParams rawParams)
    {
        var barMs = ParseBarIntervalMs(granularity);
        var scale = Math.Max(1, (int)(HourMs / barMs));
        var p = rawParams.CloneWithDefaults();
        var need = (p.EmaSlow + p.SlopeHours + 126) * scale;
        return Math.Max(need, p.BoHours * scale + 10);
    }

    public static (List<Candle> Anchor, int[] AlignIdx, bool[] Is1HClose) ResampleCompleted1H(IReadOnlyList<Candle> bars, long barMs)
    {
        var n = bars.Count;
        var alignIdx = new int[n];
        var is1HClose = new bool[n];
        if (n == 0 || barMs <= 0 || barMs > HourMs)
        {
            return ([], alignIdx, is1HClose);
        }
        if (barMs == HourMs)
        {
            var copy = bars.ToList();
            for (var i = 0; i < n; i++)
            {
                alignIdx[i] = i;
                is1HClose[i] = true;
            }
            return (copy, alignIdx, is1HClose);
        }

        var need = (int)(HourMs / barMs);
        var minCount = Math.Max(1, need - 1);
        var anchor = new List<Candle>(n / need + 4);
        var grp = new List<int>(need + 1);
        long k0 = -1;

        void Flush()
        {
            if (grp.Count < minCount) return;
            var last = bars[grp[^1]];
            if (last.Ts + barMs != k0 + HourMs) return;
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
            var rem = ((c.Ts % HourMs) + HourMs) % HourMs;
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
            while (hPtr + 1 < nh && anchor[hPtr + 1].Ts + HourMs <= barClose)
            {
                hPtr++;
            }
            alignIdx[i] = hPtr;
            is1HClose[i] = (barClose % HourMs) == 0;
        }
        return (anchor, alignIdx, is1HClose);
    }

    public static PreparedLssb Prepare(IReadOnlyList<Candle> bars, string granularity, LssbParams rawParams)
    {
        var p = rawParams.CloneWithDefaults();
        var barMs = ParseBarIntervalMs(granularity);
        var scale = Math.Max(1, (int)(HourMs / barMs));
        var (anchor, alignIdx, is1HClose) = ResampleCompleted1H(bars, barMs);

        var nA = anchor.Count;
        var aCloses = new double[nA];
        var aHighs = new double[nA];
        var aLows = new double[nA];
        for (var i = 0; i < nA; i++)
        {
            aCloses[i] = anchor[i].Close;
            aHighs[i] = anchor[i].High;
            aLows[i] = anchor[i].Low;
        }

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

        var (hEmaFast, hEmaFastOk) = EmaSeries(aCloses, p.EmaFast);
        var (hEmaSlow, hEmaSlowOk) = EmaSeries(aCloses, p.EmaSlow);
        var (xlExit, _, xlExitOk) = PriorExtWithAge(aLows, p.LongExitHours, findMax: false);
        var (xhExit, _, xhExitOk) = PriorExtWithAge(aHighs, p.ShortExitHours, findMax: true);

        var (volSma, volSmaOk) = SmaSeries(bVols, 20 * scale);
        var (hBo, _, hBoOk) = PriorExtWithAge(bHighs, p.BoHours * scale, findMax: true);
        var (lBo, _, lBoOk) = PriorExtWithAge(bLows, p.BoHours * scale, findMax: false);
        var (lTrap, lTrapAge, lTrapOk) = PriorExtWithAge(bLows, p.TrapLHours * scale, findMax: false);
        var (hTrap48, hTrapAge, hTrap48Ok) = PriorExtWithAge(bHighs, p.TrapSHours * scale, findMax: true);

        return new PreparedLssb(
            bars, p, scale, anchor, alignIdx, is1HClose,
            AtrSeries(anchor, 14), AtrSeries(anchor, 56),
            hEmaFast, hEmaFastOk, hEmaSlow, hEmaSlowOk,
            xlExit, xlExitOk, xhExit, xhExitOk,
            AtrSeries(bars, 14),
            volSma, volSmaOk,
            hBo, hBoOk, lBo, lBoOk,
            lTrap, lTrapAge, lTrapOk, hTrap48, hTrapAge, hTrap48Ok);
    }

    public LssbSignal EvalSignal(int i)
    {
        if (i < 1 || i >= _bars.Count) return new LssbSignal(PositionSide.Flat, "", 0, _p.StopAtrMult, _p.MinStopPct, _p.MaxStopPct, "insufficient_bars");
        var minBar = Math.Max(14, Math.Max(_p.BoHours * _scale, Math.Max(_p.TrapLHours * _scale, Math.Max(_p.TrapSHours * _scale + 1, 20 * _scale + 1))));
        if (i < minBar) return new LssbSignal(PositionSide.Flat, "", 0, _p.StopAtrMult, _p.MinStopPct, _p.MaxStopPct, "lssb_warmup_bars");

        var hi = _alignIdx[i];
        if (hi < _p.EmaSlow + _p.SlopeHours) return new LssbSignal(PositionSide.Flat, "", 0, _p.StopAtrMult, _p.MinStopPct, _p.MaxStopPct, "lssb_warmup_htf");
        if (!_hEmaFastOk[hi] || !_hEmaSlowOk[hi] || !_hEmaSlowOk[hi - _p.SlopeHours]) return new LssbSignal(PositionSide.Flat, "", 0, _p.StopAtrMult, _p.MinStopPct, _p.MaxStopPct, "lssb_warmup_ema");

        var ha = _hAtr14[hi];
        var pa = _primAtr[i];
        if (ha <= 0 || pa <= 0) return new LssbSignal(PositionSide.Flat, "", 0, _p.StopAtrMult, _p.MinStopPct, _p.MaxStopPct, "insufficient_atr");
        if (!_volSmaOk[i] || _volSma[i] <= 0 || !_volSmaOk[i - 1] || _volSma[i - 1] <= 0) return new LssbSignal(PositionSide.Flat, "", 0, _p.StopAtrMult, _p.MinStopPct, _p.MaxStopPct, "insufficient_volume");
        if (!_hBoOk[i] || !_lBoOk[i] || !_lTrapOk[i] || !_hTrap48Ok[i] || !_hTrap48Ok[i - 1]) return new LssbSignal(PositionSide.Flat, "", 0, _p.StopAtrMult, _p.MinStopPct, _p.MaxStopPct, "lssb_warmup_levels");

        var cur = _bars[i];
        var prev = _bars[i - 1];
        var rng = cur.High - cur.Low;
        if (rng <= 0) return new LssbSignal(PositionSide.Flat, "", ha, _p.StopAtrMult, _p.MinStopPct, _p.MaxStopPct, "zero_range");

        var hSq = _is1HClose[i] ? hi - 1 : hi;
        if (hSq < 56 || _hAtr56[hSq] <= 0 || _hAtr14[hSq] <= 0) return new LssbSignal(PositionSide.Flat, "", ha, _p.StopAtrMult, _p.MinStopPct, _p.MaxStopPct, "lssb_warmup_squeeze");

        var up50d = _anchor[hi].Close > _hEmaSlow[hi] && _hEmaFast[hi] > _hEmaSlow[hi] && _hEmaSlow[hi] > _hEmaSlow[hi - _p.SlopeHours];
        var dn50d = _anchor[hi].Close < _hEmaSlow[hi] && _hEmaFast[hi] < _hEmaSlow[hi] && _hEmaSlow[hi] < _hEmaSlow[hi - _p.SlopeHours];
        if (!up50d && !dn50d) return new LssbSignal(PositionSide.Flat, "", ha, _p.StopAtrMult, _p.MinStopPct, _p.MaxStopPct, "lssb_regime_neutral");

        var rv = cur.Volume / _volSma[i];
        var rvPrev = prev.Volume / _volSma[i - 1];
        var squeezed = (_hAtr14[hSq] / _hAtr56[hSq]) <= _p.SqueezeRatio;

        var side = PositionSide.Flat;
        var modeTag = string.Empty;

        if ((_p.Mode is LssbParams.ModeBreakout or LssbParams.ModeHybrid) && squeezed && rv >= _p.BoVolMult)
        {
            if (up50d && cur.Close > _hBo[i] && (cur.Close - cur.Low) / rng >= _p.BoCloseFrac)
            {
                side = PositionSide.Long;
                modeTag = "breakout_long";
            }
            else if (dn50d && cur.Close < _lBo[i] && (cur.High - cur.Close) / rng >= _p.BoCloseFrac)
            {
                side = PositionSide.Short;
                modeTag = "breakout_short";
            }
        }

        if (side == PositionSide.Flat && (_p.Mode is LssbParams.ModeTrap or LssbParams.ModeHybrid))
        {
            var minAgeL = _p.TrapLMinAgeH * _scale;
            var minAgeS = _p.TrapSMinAgeH * _scale;
            if (up50d && !_p.DisableTrapLong && _lTrapAge[i] >= minAgeL)
            {
                if (cur.Low < _lTrap[i] - _p.TrapLSweepAtr * pa && cur.Close > _lTrap[i] &&
                    (cur.Close - cur.Low) / rng >= _p.TrapLCloseFrac && rv >= _p.TrapLVolMult)
                {
                    side = PositionSide.Long;
                    modeTag = "trap_long";
                }
            }
            else if (dn50d && !_p.DisableTrapShort)
            {
                if (_p.ShortTrapStyle == "2bar")
                {
                    var midPrev = 0.5 * (prev.Open + prev.Close);
                    var maxRv = Math.Max(rv, rvPrev);
                    if (_hTrapAge[i - 1] >= minAgeS && prev.High > _hTrap48[i - 1] && cur.Close < _hTrap48[i - 1] &&
                        cur.Close < cur.Open && cur.Close < midPrev && maxRv >= _p.TwoBarVolMult)
                    {
                        side = PositionSide.Short;
                        modeTag = "trap_short";
                    }
                }
                else
                {
                    if (_hTrapAge[i] >= minAgeS && cur.High > _hTrap48[i] && cur.Close > cur.Open &&
                        (cur.Close - cur.Open) >= _p.ClimaxBodyAtr * pa && rv >= _p.ClimaxVolMult)
                    {
                        side = PositionSide.Short;
                        modeTag = "trap_short";
                    }
                }
            }
        }

        return side == PositionSide.Flat
            ? new LssbSignal(PositionSide.Flat, "", ha, _p.StopAtrMult, _p.MinStopPct, _p.MaxStopPct, "lssb_no_setup")
            : new LssbSignal(side, modeTag, ha, _p.StopAtrMult, _p.MinStopPct, _p.MaxStopPct, modeTag);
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
        if (!_is1HClose[j]) return string.Empty;
        var hj = _alignIdx[j];
        if (hj < 0 || hj >= _anchor.Count) return string.Empty;
        if (side == PositionSide.Long && _xlExitOk[hj] && _anchor[hj].Close < _xlExit[hj]) return "channel";
        if (side == PositionSide.Short && _xhExitOk[hj] && _anchor[hj].Close > _xhExit[hj]) return "channel";
        return string.Empty;
    }

    public SymbolTelemetry BuildTelemetry(string granularity, double mark)
    {
        var need = RequiredWarmupBars(granularity, _p);
        if (_bars.Count == 0)
        {
            return new SymbolTelemetry { NeedBars = need, LastSignalStatus = "no_bars" };
        }

        var i = _bars.Count - 1;
        var hi = _alignIdx[i];
        var warmupReady = false;
        var regime = "warmup";
        double close1H = 0, ema240 = 0, ema1200 = 0, slope24h = 0, atr1H = 0, squeezeRatio = 0, longExit = 0, shortExit = 0;
        var squeezed = false;

        if (hi >= 0 && hi < _anchor.Count)
        {
            close1H = _anchor[hi].Close;
            atr1H = _hAtr14[hi];
            if (_hEmaFastOk[hi]) ema240 = _hEmaFast[hi];
            if (_hEmaSlowOk[hi])
            {
                ema1200 = _hEmaSlow[hi];
                if (hi >= _p.EmaSlow + _p.SlopeHours && _hEmaSlowOk[hi - _p.SlopeHours])
                {
                    slope24h = _hEmaSlow[hi] - _hEmaSlow[hi - _p.SlopeHours];
                }
            }
            if (_xlExitOk[hi]) longExit = _xlExit[hi];
            if (_xhExitOk[hi]) shortExit = _xhExit[hi];
            var hSq = _is1HClose[i] ? hi - 1 : hi;
            if (hSq >= 56 && _hAtr56[hSq] > 0 && _hAtr14[hSq] > 0)
            {
                squeezeRatio = _hAtr14[hSq] / _hAtr56[hSq];
                squeezed = squeezeRatio <= _p.SqueezeRatio;
            }
            if (hi >= _p.EmaSlow + _p.SlopeHours && _hEmaFastOk[hi] && _hEmaSlowOk[hi] && _hEmaSlowOk[hi - _p.SlopeHours])
            {
                warmupReady = true;
                var up50d = _anchor[hi].Close > _hEmaSlow[hi] && _hEmaFast[hi] > _hEmaSlow[hi] && slope24h > 0;
                var dn50d = _anchor[hi].Close < _hEmaSlow[hi] && _hEmaFast[hi] < _hEmaSlow[hi] && slope24h < 0;
                regime = up50d ? "up50d" : dn50d ? "dn50d" : "neutral";
            }
        }

        var refPx = mark > 0 ? mark : _bars[i].Close;
        double slLong = 0, slShort = 0;
        if (refPx > 0)
        {
            var dist = Math.Max(_p.StopAtrMult * atr1H, _p.MinStopPct * refPx);
            if (_p.MaxStopPct > 0 && dist > _p.MaxStopPct * refPx) dist = _p.MaxStopPct * refPx;
            slLong = refPx - dist;
            slShort = refPx + dist;
        }

        var sig = EvalAtOpen(i, refPx);
        var status = sig.Side != PositionSide.Flat ? $"{sig.Side.ToApiString()}:{sig.Mode}" : sig.Reason;

        return new SymbolTelemetry
        {
            WarmupReady = warmupReady,
            BarsCount = _bars.Count,
            NeedBars = need,
            Completed1HBars = _anchor.Count,
            LastBarTs = _bars[i].Ts,
            Regime = regime,
            Close1H = close1H,
            Ema240 = ema240,
            Ema1200 = ema1200,
            Ema1200Slope24h = slope24h,
            Squeezed = squeezed,
            SqueezeRatio = squeezeRatio,
            Atr1H = atr1H,
            AtrPrim = _primAtr[i],
            BoHigh144h = _hBoOk[i] ? _hBo[i] : 0,
            BoLow144h = _lBoOk[i] ? _lBo[i] : 0,
            TrapHigh48h = _hTrap48Ok[i] ? _hTrap48[i] : 0,
            TrapLow24h = _lTrapOk[i] ? _lTrap[i] : 0,
            LongExit72h = longExit,
            ShortExit36h = shortExit,
            RelVol = _volSmaOk[i] && _volSma[i] > 0 ? _bars[i].Volume / _volSma[i] : 0,
            SuggestedLongSl = slLong,
            SuggestedShortSl = slShort,
            LastSignalStatus = status
        };
    }

    public static double SizeByNotional(double equity, double price, double notionalMult) =>
        equity > 0 && price > 0 && notionalMult > 0 ? equity * notionalMult / price : 0;

    public static double SizeByRisk(double equity, double entry, double stop, double riskPct)
    {
        if (equity <= 0 || entry <= 0 || stop <= 0 || riskPct <= 0) return 0;
        var riskPerUnit = Math.Abs(entry - stop);
        return riskPerUnit > 0 ? (equity * riskPct) / riskPerUnit : 0;
    }

    internal static double[] AtrSeries(IReadOnlyList<Candle> bars, int period)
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

    internal static (double[] Values, bool[] Valid) EmaSeries(double[] vals, int period)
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

    internal static (double[] Values, bool[] Valid) SmaSeries(double[] vals, int period)
    {
        var n = vals.Length;
        var outArr = new double[n];
        var valid = new bool[n];
        if (period <= 0 || n == 0) return (outArr, valid);
        var sum = 0.0;
        for (var i = 0; i < n; i++)
        {
            sum += vals[i];
            if (i >= period) sum -= vals[i - period];
            if (i >= period - 1)
            {
                outArr[i] = sum / period;
                valid[i] = true;
            }
        }
        return (outArr, valid);
    }

    internal static (double[] Ext, int[] Age, bool[] Valid) PriorExtWithAge(double[] arr, int n, bool findMax)
    {
        var sz = arr.Length;
        var ext = new double[sz];
        var age = new int[sz];
        var valid = new bool[sz];
        if (n <= 0 || sz <= n) return (ext, age, valid);

        var dq = new LinkedList<int>();
        for (var i = 0; i < sz; i++)
        {
            while (dq.Count > 0 && dq.First!.Value < i - n) dq.RemoveFirst();
            if (i >= n && dq.Count > 0)
            {
                var idx = dq.First!.Value;
                ext[i] = arr[idx];
                age[i] = i - idx;
                valid[i] = true;
            }
            if (findMax)
            {
                while (dq.Count > 0 && arr[dq.Last!.Value] < arr[i]) dq.RemoveLast();
            }
            else
            {
                while (dq.Count > 0 && arr[dq.Last!.Value] > arr[i]) dq.RemoveLast();
            }
            dq.AddLast(i);
        }
        return (ext, age, valid);
    }
}
