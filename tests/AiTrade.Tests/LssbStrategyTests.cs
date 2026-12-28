using AiTrade.Core.Bitget;
using AiTrade.Core.Strategy;
using Xunit;

namespace AiTrade.Tests;

public sealed class LssbStrategyTests
{
    private static List<Candle> Build15mBars(int count, double startPx, double step, double wick = 0.15, int compressLastN = 0, double compressWick = 0.04)
    {
        const long m15 = 900_000;
        var baseTs = 1_700_000_000_000L - (1_700_000_000_000L % 3_600_000L);
        var list = new List<Candle>(count);
        var px = startPx;
        for (var i = 0; i < count; i++)
        {
            var o = px;
            var c = px + step;
            var w = compressLastN > 0 && i >= count - compressLastN ? compressWick : wick;
            var hi = Math.Max(o, c) + w;
            var lo = Math.Min(o, c) - w;
            list.Add(new Candle(baseTs + i * m15, o, hi, lo, c, 100.0));
            px = c;
        }
        return list;
    }

    [Fact]
    public void CausalResamplingExcludesIncompleteHourBucket()
    {
        var bars = Build15mBars(6, 10.0, 0.1); // 4 complete + 2 forming next hour
        var (anchor, align, is1HClose) = PreparedLssb.ResampleCompleted1H(bars, 900_000);
        Assert.Single(anchor);
        Assert.Equal(-1, align[0]);
        Assert.Equal(-1, align[2]);
        Assert.Equal(0, align[3]);
        Assert.True(is1HClose[3]);
        Assert.Equal(0, align[5]);
        Assert.False(is1HClose[5]);
    }

    [Fact]
    public void BullBreakoutAndTwoBarShortTrapAndDisableTrapLongWork()
    {
        var bull = Build15mBars(5400, 10.0, 0.004, wick: 0.45, compressLastN: 72, compressWick: 0.04);
        var n = bull.Count;
        var prev = bull[n - 2];
        bull[n - 1] = new Candle(bull[n - 1].Ts, prev.Close, prev.Close + 0.85, prev.Close - 0.05, prev.Close + 0.80, 300.0);

        var p = LssbParams.DefaultLssbParams();
        var pr = PreparedLssb.Prepare(bull, "15m", p);
        var tel = pr.BuildTelemetry("15m", bull[^1].Close);
        Assert.True(tel.WarmupReady);
        Assert.Equal("up50d", tel.Regime);
        Assert.True(tel.SuggestedLongSl < bull[^1].Close);
        Assert.True(tel.SuggestedShortSl > bull[^1].Close);

        var sig = pr.EvalAtOpen(n - 1, bull[^1].Close);
        Assert.Equal(PositionSide.Long, sig.Side);
        Assert.Equal("breakout_long", sig.Mode);

        // Bear trend -> 2bar short trap
        var bear = Build15mBars(5400, 200.0, -0.025);
        var bn = bear.Count;
        var warmPrep = PreparedLssb.Prepare(bear.Take(bn - 2).ToList(), "15m", p);
        var trap48 = warmPrep.BuildTelemetry("15m", bear[bn - 3].Close).TrapHigh48h;
        Assert.True(trap48 > 0);

        bear[bn - 2] = new Candle(bear[bn - 2].Ts, bear[bn - 3].Close, trap48 + 0.5, bear[bn - 3].Close - 0.05, trap48 + 0.1, 220.0);
        var midPrev = 0.5 * (bear[bn - 2].Open + bear[bn - 2].Close);
        var cClose = Math.Min(trap48 - 0.2, midPrev - 0.2);
        bear[bn - 1] = new Candle(bear[bn - 1].Ts, bear[bn - 2].Close, bear[bn - 2].Close + 0.05, cClose - 0.05, cClose, 220.0);

        var prBear = PreparedLssb.Prepare(bear, "15m", p);
        var bearSig = prBear.EvalAtOpen(bn - 1, bear[^1].Close);
        Assert.Equal(PositionSide.Short, bearSig.Side);
        Assert.Equal("trap_short", bearSig.Mode);

        // DisableTrapLong blocks trap_long
        var trapBull = Build15mBars(5400, 10.0, 0.004);
        var tn = trapBull.Count;
        var trap24 = PreparedLssb.Prepare(trapBull.Take(tn - 1).ToList(), "15m", p).BuildTelemetry("15m", trapBull[tn - 2].Close).TrapLow24h;
        trapBull[tn - 1] = new Candle(trapBull[tn - 1].Ts, trap24 + 0.1, trap24 + 0.8, trap24 - 1.5, trap24 + 0.65, 200.0);

        var pAllow = LssbParams.DefaultLssbParams();
        pAllow.DisableTrapLong = false;
        var sOn = PreparedLssb.Prepare(trapBull, "15m", pAllow).EvalSignal(tn - 1);
        Assert.Equal(PositionSide.Long, sOn.Side);
        Assert.Equal("trap_long", sOn.Mode);

        var pBlock = LssbParams.DefaultLssbParams();
        pBlock.DisableTrapLong = true;
        var sOff = PreparedLssb.Prepare(trapBull, "15m", pBlock).EvalSignal(tn - 1);
        Assert.Equal(PositionSide.Flat, sOff.Side);
    }
}
