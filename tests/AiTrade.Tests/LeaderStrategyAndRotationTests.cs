using System.Globalization;
using AiTrade.Core.Bitget;
using AiTrade.Core.Engine;
using AiTrade.Core.Strategy;
using Xunit;

namespace AiTrade.Tests;

public sealed class LeaderStrategyAndRotationTests
{
    private static List<Candle> Build15mUptrend(int count, double startPx, double step, double wick = 0.04)
    {
        const long m15 = 900_000;
        var baseTs = 1_700_000_000_000L - (1_700_000_000_000L % PreparedLeader.TwoHourMs);
        var bars = new List<Candle>(count);
        var px = startPx;
        for (var i = 0; i < count; i++)
        {
            var o = px;
            var c = px + step;
            bars.Add(new Candle(baseTs + i * m15, o, Math.Max(o, c) + wick, Math.Min(o, c) - wick, c, 100.0));
            px = c;
        }
        return bars;
    }

    [Fact]
    public void Leader2HResamplingBreakoutWideStopRejectAndChannel10ExitWork()
    {
        // Incomplete 2H bucket excluded (8 complete + 3 forming)
        var sample = Build15mUptrend(11, 10.0, 0.1);
        var (anchor, align) = PreparedLeader.ResampleCompleted2H(sample, 900_000);
        Assert.Single(anchor);
        Assert.Equal(-1, align[6]);
        Assert.Equal(0, align[7]);
        Assert.Equal(0, align[10]);

        // Valid 2H uptrend + 15m breakout over prior 20 bars
        var bars = Build15mUptrend(520, 10.0, 0.02, wick: 0.03);
        var n = bars.Count;
        var prev = bars[n - 2];
        bars[n - 1] = new Candle(bars[n - 1].Ts, prev.Close, prev.Close + 0.25, prev.Close - 0.02, prev.Close + 0.22, 200.0);

        var lp = LeaderParams.Default();
        Assert.Equal(0.16, lp.MaxStopPct, 6);
        var prep = PreparedLeader.Prepare(bars, "15m", lp);
        var tel = prep.BuildTelemetry("15m", bars[^1].Close);
        Assert.True(tel.WarmupReady);
        Assert.Equal("leader_2h15m", tel.StrategyType);
        Assert.Equal("up2h", tel.Regime);

        var sig = prep.EvalAtOpen(n - 1, bars[^1].Close);
        Assert.Equal(PositionSide.Long, sig.Side);
        Assert.Equal("leader_bo_long", sig.Mode);
        Assert.Equal(tel.AtrPrim, sig.Atr1H, 8);
        // Low volatility -> 3.0% floor applies
        var stopDistPct = (bars[^1].Close - sig.EffectiveStop(bars[^1].Close)) / bars[^1].Close;
        Assert.InRange(stopDistPct, 0.0299, 0.035);

        // Elevated volatility (12%~16% stop width) -> allowed under 16% default cap
        var midWild = Build15mUptrend(520, 10.0, 0.02, wick: 0.40);
        var mn = midWild.Count;
        var mPrev = midWild[mn - 2];
        var mPriorHigh20 = midWild.Skip(mn - 21).Take(20).Max(c => c.High);
        midWild[mn - 1] = new Candle(midWild[mn - 1].Ts, mPrev.Close, mPriorHigh20 + 0.5, mPrev.Close - 0.05, mPriorHigh20 + 0.4, 250.0);
        var midPrep = PreparedLeader.Prepare(midWild, "15m", lp);
        var midSig = midPrep.EvalAtOpen(mn - 1, midWild[^1].Close);
        var midStopPct = (midWild[^1].Close - midSig.EffectiveStop(midWild[^1].Close)) / midWild[^1].Close;
        Assert.InRange(midStopPct, 0.12, 0.16);
        Assert.Equal(PositionSide.Long, midSig.Side);
        Assert.Equal("leader_bo_long", midSig.Mode);

        // Extreme volatility (>16% stop width) -> rejected with entry_gap_wide_stop
        var wild = Build15mUptrend(520, 10.0, 0.02, wick: 0.8);
        var wn = wild.Count;
        var wPrev = wild[wn - 2];
        var priorHigh20 = wild.Skip(wn - 21).Take(20).Max(c => c.High);
        wild[wn - 1] = new Candle(wild[wn - 1].Ts, wPrev.Close, priorHigh20 + 0.5, wPrev.Close - 0.05, priorHigh20 + 0.4, 250.0);
        var wildPrep = PreparedLeader.Prepare(wild, "15m", lp);
        var wildSig = wildPrep.EvalAtOpen(wn - 1, wild[^1].Close);
        Assert.Equal(PositionSide.Flat, wildSig.Side);
        Assert.Equal("entry_gap_wide_stop", wildSig.Reason);

        // Close below prior 10-bar low -> channel_10 exit
        var dropBars = Build15mUptrend(520, 10.0, 0.02, wick: 0.03);
        var dn = dropBars.Count;
        var priorLow10 = dropBars.Skip(dn - 11).Take(10).Min(c => c.Low);
        dropBars[dn - 1] = new Candle(dropBars[dn - 1].Ts, dropBars[dn - 2].Close, dropBars[dn - 2].Close, priorLow10 - 0.5, priorLow10 - 0.4, 200.0);
        var dropPrep = PreparedLeader.Prepare(dropBars, "15m", lp);
        Assert.Equal("channel_10", dropPrep.ExitAt(dn - 1, PositionSide.Long));
        Assert.Equal(string.Empty, dropPrep.ExitAt(dn - 1, PositionSide.Short));
    }

    [Fact]
    public async Task RatchetMovesStopToBreakevenAt1_5RAndChandelierAt3RMonotonically()
    {
        var tmp = Path.Combine(Path.GetTempPath(), $"aitrade_ratchet_{Guid.NewGuid():N}");
        try
        {
            var bars = Build15mUptrend(520, 10.0, 0.01, wick: 0.05);
            var n = bars.Count;
            var prev = bars[n - 2];
            // Trigger fresh breakout_long at last bar
            bars[n - 1] = new Candle(bars[n - 1].Ts, prev.Close, prev.Close + 0.20, prev.Close - 0.02, prev.Close + 0.18, 200.0);

            var cl = new FakeBitgetClient();
            var cfg = new RuntimeConfig
            {
                TradingMode = "live",
                StrategyType = "leader_2h15m",
                AutoLeader = new LeaderRotationConfig { Enabled = false },
                BarInterval = "15m",
                Leverage = 4,
                MaxTotalNotional = 4.0,
                MaxSymbolNotional = 2.0,
                RiskPct = 0.02,
                Symbols = [new SymbolToggle { Symbol = "SKYAIUSDT", Enabled = true }],
                StorageDir = tmp
            };
            cfg.ValidateOrThrow();

            var entryPx = bars[^1].Close;
            cl.CandleFeeds["SKYAIUSDT"] = bars.Take(n - 1).ToList();
            cl.Prices["SKYAIUSDT"] = prev.Close;

            var simNow = DateTimeOffset.FromUnixTimeMilliseconds(prev.Ts + 900_000 + 4_000).UtcDateTime;
            var eng = new PortfolioEngine(cfg, cl, () => simNow);
            await eng.RefreshSymbolRulesAsync();
            await eng.PreflightAndActivateLiveAsync();
            Assert.True(await eng.WarmupSymbolAsync("SKYAIUSDT"));
            await eng.PollCycleAsync();
            Assert.Empty(eng.GetSnapshot().Positions);

            // Next bar closes -> opens long with initial stop ~ 3.5*ATR15m (~0.42 -> ~2.76% -> floored to 3.0%)
            cl.CandleFeeds["SKYAIUSDT"] = bars;
            cl.Prices["SKYAIUSDT"] = entryPx;
            simNow = DateTimeOffset.FromUnixTimeMilliseconds(bars[^1].Ts + 900_000 + 4_000).UtcDateTime;
            await eng.PollCycleAsync();

            var pos = Assert.Single(eng.GetSnapshot().Positions);
            var initStop = pos.Stop;
            var oneR = entryPx - initStop;
            Assert.True(oneR > 0);
            Assert.True(pos.ProtectiveStopVerified);

            // Push price to +1.8R -> triggers +1.5R breakeven ratchet (Entry * 1.0025), places new pos_loss before canceling old
            var px18R = entryPx + 1.8 * oneR;
            cl.Prices["SKYAIUSDT"] = px18R;
            simNow = simNow.AddSeconds(20);
            await eng.PollCycleAsync();

            pos = Assert.Single(eng.GetSnapshot().Positions);
            var expectedBe = entryPx * 1.0025;
            Assert.True(pos.Stop >= expectedBe - 0.001, $"Expected BE >= {expectedBe}, got {pos.Stop}");
            Assert.True(cl.CanceledPlansCount >= 1);
            var beStop = pos.Stop;

            // Push price to +4.0R -> triggers +3.0R chandelier trail (Peak - 2.5*ATR15m)
            var px4R = entryPx + 4.0 * oneR;
            cl.Prices["SKYAIUSDT"] = px4R;
            simNow = simNow.AddSeconds(20);
            await eng.PollCycleAsync();

            pos = Assert.Single(eng.GetSnapshot().Positions);
            Assert.True(pos.Stop > beStop, $"Expected trail stop > {beStop}, got {pos.Stop}");
            var trailStop = pos.Stop;

            // Price pulls back slightly -> stop must NEVER loosen
            cl.Prices["SKYAIUSDT"] = px4R - 0.5 * oneR;
            simNow = simNow.AddSeconds(20);
            await eng.PollCycleAsync();

            pos = Assert.Single(eng.GetSnapshot().Positions);
            Assert.Equal(trailStop, pos.Stop, 6);
        }
        finally
        {
            if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
        }
    }

    [Fact]
    public async Task AutoLeaderRotationFiltersBadCoinsAndProtectsHeldAndPinnedSymbols()
    {
        var tmp = Path.Combine(Path.GetTempPath(), $"aitrade_rot_{Guid.NewGuid():N}");
        try
        {
            var cl = new FakeBitgetClient();
            cl.Tickers.Clear();
            cl.Rules.Clear();

            void AddMarket(string sym, double px, double chg, double vol, string status = "normal", string type = "perpetual", string pricePlace = "4", string priceEndStep = "1", double spreadFrac = 0.0005, string isRwa = "NO")
            {
                var bid = px * (1 - spreadFrac / 2);
                var ask = px * (1 + spreadFrac / 2);
                cl.Prices[sym] = px;
                cl.Tickers[sym] = new TickerInfo
                {
                    Symbol = sym,
                    LastPriceRaw = px.ToString(CultureInfo.InvariantCulture),
                    BidPriceRaw = bid.ToString(CultureInfo.InvariantCulture),
                    AskPriceRaw = ask.ToString(CultureInfo.InvariantCulture),
                    Change24hRaw = chg.ToString(CultureInfo.InvariantCulture),
                    UsdtVolumeRaw = vol.ToString(CultureInfo.InvariantCulture)
                };
                cl.Rules[sym] = new SymbolRule
                {
                    Symbol = sym,
                    MinTradeNumRaw = "1",
                    SizeMultiplierRaw = "1",
                    MinTradeUsdtRaw = "5",
                    PricePlaceRaw = pricePlace,
                    VolumePlaceRaw = "0",
                    PriceEndStepRaw = priceEndStep,
                    SymbolStatus = status,
                    SymbolType = type,
                    IsRwaRaw = isRwa
                };
            }

            // Eligible leaders (ranked by change24h desc)
            AddMarket("龙虾USDT", 0.5, 0.55, 5_000_000);
            AddMarket("LEAD1USDT", 1.0, 0.35, 30_000_000);
            AddMarket("LEAD2USDT", 1.0, 0.25, 25_000_000);
            AddMarket("LEAD3USDT", 1.0, 0.18, 20_000_000);
            // Filtered out coins
            AddMarket("SOXSUSDT", 30.0, 0.45, 120_000_000, isRwa: "YES"); // RWA stock ETF
            AddMarket("LOWVOLUSDT", 1.0, 0.50, 2_000_000);            // low volume
            AddMarket("COARSETICKUSDT", 0.02, 0.45, 40_000_000, pricePlace: "4", priceEndStep: "1"); // 50 bps tick > 15 bps
            AddMarket("USDCUSDT", 1.0, 0.40, 90_000_000);              // blacklisted stablecoin
            AddMarket("DELIVUSDT", 1.0, 0.40, 40_000_000, type: "delivery");
            AddMarket("WIDESPREADUSDT", 1.0, 0.38, 40_000_000, spreadFrac: 0.005); // 50 bps spread > 25 bps
            // Existing protected coins
            AddMarket("HELDUSDT", 2.0, -0.02, 15_000_000);
            AddMarket("PINNEDUSDT", 3.0, 0.01, 15_000_000);
            AddMarket("OLDUSDT", 4.0, 0.00, 15_000_000);

            cl.Positions.Add(new ExchangePosition
            {
                Symbol = "HELDUSDT", HoldSide = "long", TotalRaw = "50",
                OpenPriceAvgRaw = "2.0", MarkPriceRaw = "2.0"
            });

            var cfg = new RuntimeConfig
            {
                TradingMode = "live",
                StrategyType = "leader_2h15m",
                AutoLeader = new LeaderRotationConfig { Enabled = true, TopN = 4, MinVolume24hUsdt = 3_000_000, MinChange24h = 0.04, MaxTickBps = 15, MaxSpreadBps = 25, ExcludeRwa = true },
                Symbols =
                [
                    new SymbolToggle { Symbol = "OLDUSDT", Enabled = true, Pinned = false },
                    new SymbolToggle { Symbol = "PINNEDUSDT", Enabled = true, Pinned = true },
                    new SymbolToggle { Symbol = "HELDUSDT", Enabled = true, Pinned = false }
                ],
                StorageDir = tmp
            };

            var eng = new PortfolioEngine(cfg, cl);
            await eng.PreflightAndActivateLiveAsync();
            var (ok, msg) = await eng.ScanAndRotateLeadersAsync(force: true);
            Assert.True(ok, msg);

            var syms = eng.GetSnapshot().Symbols.Select(s => s.Symbol).ToHashSet(StringComparer.OrdinalIgnoreCase);
            Assert.Contains("龙虾USDT", syms);
            Assert.Contains("LEAD1USDT", syms);
            Assert.Contains("LEAD2USDT", syms);
            Assert.Contains("LEAD3USDT", syms);
            Assert.Contains("HELDUSDT", syms);
            Assert.Contains("PINNEDUSDT", syms);
            Assert.DoesNotContain("SOXSUSDT", syms);
            Assert.DoesNotContain("OLDUSDT", syms);
            Assert.DoesNotContain("LOWVOLUSDT", syms);
            Assert.DoesNotContain("COARSETICKUSDT", syms);
            Assert.DoesNotContain("USDCUSDT", syms);
            Assert.DoesNotContain("DELIVUSDT", syms);
            Assert.DoesNotContain("WIDESPREADUSDT", syms);

            var cjkOid = $"ATO-{PortfolioEngine.OidSymbol("龙虾USDT")}-L-1797946200";
            Assert.True(cjkOid.Length <= 32);
            Assert.All(cjkOid, ch => Assert.True((ch >= 'A' && ch <= 'Z') || (ch >= '0' && ch <= '9') || ch == '-'));
        }
        finally
        {
            if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
        }
    }

    [Fact]
    public async Task MaxOpenPositionsHardLimitBlocksThirdSymbolAndValidatesBounds()
    {
        var bad = new RuntimeConfig { MaxOpenPositions = -1 };
        Assert.Throws<ArgumentException>(() => bad.ValidateOrThrow());
        var tooHigh = new RuntimeConfig { MaxOpenPositions = 21 };
        Assert.Throws<ArgumentException>(() => tooHigh.ValidateOrThrow());

        var tmp = Path.Combine(Path.GetTempPath(), $"aitrade_maxpos_{Guid.NewGuid():N}");
        try
        {
            var bars = Build15mUptrend(520, 10.0, 0.01, wick: 0.05);
            var n = bars.Count;
            var prev = bars[n - 2];
            bars[n - 1] = new Candle(bars[n - 1].Ts, prev.Close, prev.Close + 0.20, prev.Close - 0.02, prev.Close + 0.18, 200.0);

            var cl = new FakeBitgetClient();
            var syms = new[] { "SOLUSDT", "AVAXUSDT", "ZECUSDT" };
            foreach (var s in syms)
            {
                cl.CandleFeeds[s] = bars;
                cl.Prices[s] = bars[^1].Close;
            }

            var cfg = new RuntimeConfig
            {
                TradingMode = "dry_run",
                DryEquity = 1000.0,
                StrategyType = "leader_2h15m",
                AutoLeader = new LeaderRotationConfig { Enabled = false },
                BarInterval = "15m",
                Leverage = 4,
                MaxTotalNotional = 4.0,
                MaxSymbolNotional = 1.4,
                MaxOpenPositions = 2,
                RiskPct = 0.049,
                Symbols = syms.Select(s => new SymbolToggle { Symbol = s, Enabled = true }).ToList(),
                StorageDir = tmp
            };
            cfg.ValidateOrThrow();

            var simNow = DateTimeOffset.FromUnixTimeMilliseconds(bars[^1].Ts + 900_000 + 4_000).UtcDateTime;
            var eng = new PortfolioEngine(cfg, cl, () => simNow);
            foreach (var s in syms) Assert.True(await eng.WarmupSymbolAsync(s));

            await eng.PollCycleAsync();
            var snap = eng.GetSnapshot();
            Assert.Equal(2, snap.Positions.Count);
            Assert.Equal(2, snap.Account.OpenPositionsCount);
            Assert.Equal(2, snap.Account.MaxOpenPositions);
            Assert.Contains(snap.Logs, l => l.Message.Contains("已达上限 2 笔"));

            var preview3rd = await eng.PreviewManualOrderAsync(new ManualOrderRequest
            {
                Symbol = "ZECUSDT",
                Side = "long",
                OrderType = "market",
                SizingMode = "notional",
                SizingValue = 100
            });
            Assert.False(preview3rd.Ok);
            Assert.Contains("已达上限 2 笔", preview3rd.Error);
        }
        finally
        {
            if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
        }
    }

    [Fact]
    public async Task PowerUsdtHistoricalWickAfterBreakevenRatchetNeverFalseClosesLiveRunner()
    {
        var tmp = Path.Combine(Path.GetTempPath(), $"aitrade_power_{Guid.NewGuid():N}");
        try
        {
            const long m15 = 900_000;
            var bars = Build15mUptrend(520, 0.1200, 0.00007, wick: 0.0008);
            var n = bars.Count;
            var sigBar = bars[n - 1];
            var priorHigh = bars.Skip(n - 21).Take(20).Max(c => c.High);
            // 17:30~17:45 breakout signal bar closing at ~0.15861
            bars[n - 1] = new Candle(sigBar.Ts, priorHigh - 0.004, priorHigh + 0.0022, priorHigh - 0.005, 0.15861, 3_800_000);

            var cl = new FakeBitgetClient();
            cl.Rules["POWERUSDT"] = new SymbolRule
            {
                Symbol = "POWERUSDT", MinTradeNumRaw = "1", SizeMultiplierRaw = "1",
                MinTradeUsdtRaw = "5", PricePlaceRaw = "5", VolumePlaceRaw = "0", PriceEndStepRaw = "1"
            };
            cl.CandleFeeds["POWERUSDT"] = bars;
            cl.Prices["POWERUSDT"] = 0.15858;

            var cfg = new RuntimeConfig
            {
                TradingMode = "live",
                StrategyType = "leader_2h15m",
                AutoLeader = new LeaderRotationConfig { Enabled = false },
                BarInterval = "15m",
                Leverage = 4,
                RiskPct = 0.02,
                ExchangeStopLoss = true,
                Symbols = [new SymbolToggle { Symbol = "POWERUSDT", Enabled = true }],
                StorageDir = tmp
            };
            cfg.ValidateOrThrow();

            // 17:45:03 -> auto open POWERUSDT long @ 0.15858, initial pos_loss placed via PlacePosTpslAsync
            var openUtc = DateTimeOffset.FromUnixTimeMilliseconds(bars[^1].Ts + m15 + 3_000).UtcDateTime;
            var simNow = openUtc;
            var eng = new PortfolioEngine(cfg, cl, () => simNow);
            await eng.RefreshSymbolRulesAsync();
            await eng.PreflightAndActivateLiveAsync();
            Assert.True(await eng.WarmupSymbolAsync("POWERUSDT"));
            await eng.PollCycleAsync();

            var pos = Assert.Single(eng.GetSnapshot().Positions);
            Assert.Equal("POWERUSDT", pos.Symbol);
            Assert.True(pos.ProtectiveStopVerified);
            Assert.True(cl.PlacedTpslCount >= 1);
            var initStop = pos.Stop;
            var oneR = pos.Entry - initStop;

            // 17:45~18:00 bar closes with intra-bar dip Low = 0.15147 (> initStop, < future BE 0.15906)
            var entryBarTs = bars[^1].Ts + m15;
            bars.Add(new Candle(entryBarTs, 0.15861, 0.15990, 0.15147, 0.15262, 3_330_000));
            cl.CandleFeeds["POWERUSDT"] = bars;
            cl.Prices["POWERUSDT"] = 0.15262;
            simNow = DateTimeOffset.FromUnixTimeMilliseconds(entryBarTs + m15 + 3_000).UtcDateTime; // 18:00:03
            await eng.PollCycleAsync();
            Assert.Single(eng.GetSnapshot().Positions);

            // 18:14:22 (inside forming 18:00~18:15 bar) -> mark surges to 0.17417 (> +1.5R), ratchets stop to BE (~0.15898)
            var surgePx = Math.Max(0.17417, pos.Entry + 1.8 * oneR);
            cl.Prices["POWERUSDT"] = surgePx;
            simNow = DateTimeOffset.FromUnixTimeMilliseconds(entryBarTs + m15 + 14 * 60_000 + 22_000).UtcDateTime;
            await eng.PollCycleAsync();

            pos = Assert.Single(eng.GetSnapshot().Positions);
            Assert.True(pos.Stop > pos.Entry, $"Expected BE stop > entry {pos.Entry}, got {pos.Stop}");
            var beStop = pos.Stop;

            // 18:14:35 (13 seconds later, curr closed bar is STILL 17:45 with Low=0.15147 < beStop!)
            // Regression assertion: MUST NOT false-trigger software stop while mark is at surgePx!
            simNow = simNow.AddSeconds(13);
            await eng.PollCycleAsync();
            await eng.FastTickAsync();

            pos = Assert.Single(eng.GetSnapshot().Positions);
            Assert.Equal(beStop, pos.Stop, 6);

            // Also verify single-tick LastPrice scam wick below beStop does NOT close when MarkPrice stays high
            cl.Tickers["POWERUSDT"] = new TickerInfo
            {
                Symbol = "POWERUSDT",
                LastPriceRaw = (beStop * 0.98).ToString(CultureInfo.InvariantCulture),
                MarkPriceRaw = surgePx.ToString(CultureInfo.InvariantCulture)
            };
            simNow = simNow.AddSeconds(10);
            await eng.FastTickAsync();
            await eng.PollCycleAsync();
            Assert.Single(eng.GetSnapshot().Positions);
        }
        finally
        {
            if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
        }
    }

    [Fact]
    public async Task AlignedScanClockAndComboLssbBiDirBreadthRotationAndTimestampCooldownWork()
    {
        // 1. Clock alignment: 16:09:03 -> 16:14:35 (5m32s); 16:14:38 -> 16:29:35 (14m57s)
        var t1 = new DateTime(2026, 12, 22, 16, 9, 3, DateTimeKind.Utc);
        var d1 = PortfolioEngine.ComputeNextAlignedScanDelay(t1, 15);
        Assert.Equal(new DateTime(2026, 12, 22, 16, 14, 35, DateTimeKind.Utc), t1 + d1);

        var t2 = new DateTime(2026, 12, 22, 16, 14, 38, DateTimeKind.Utc);
        var d2 = PortfolioEngine.ComputeNextAlignedScanDelay(t2, 15);
        Assert.Equal(new DateTime(2026, 12, 22, 16, 29, 35, DateTimeKind.Utc), t2 + d2);

        // 2. Combo LSSB + BiDir Breadth rotation in Bear market (breadth < 45%)
        var tmp = Path.Combine(Path.GetTempPath(), $"aitrade_combo_{Guid.NewGuid():N}");
        try
        {
            var cl = new FakeBitgetClient();
            cl.Tickers.Clear();
            cl.Rules.Clear();

            void AddMkt(string sym, double px, double chg, double vol, string pricePlace = "4")
            {
                cl.Prices[sym] = px;
                cl.Tickers[sym] = new TickerInfo
                {
                    Symbol = sym,
                    LastPriceRaw = px.ToString(CultureInfo.InvariantCulture),
                    MarkPriceRaw = px.ToString(CultureInfo.InvariantCulture),
                    Change24hRaw = chg.ToString(CultureInfo.InvariantCulture),
                    UsdtVolumeRaw = vol.ToString(CultureInfo.InvariantCulture)
                };
                cl.Rules[sym] = new SymbolRule
                {
                    Symbol = sym, MinTradeNumRaw = "1", SizeMultiplierRaw = "1",
                    MinTradeUsdtRaw = "5", PricePlaceRaw = pricePlace, VolumePlaceRaw = "0",
                    PriceEndStepRaw = "1", SymbolStatus = "normal", SymbolType = "perpetual"
                };
            }

            // 6 coins total, 5 red / 1 green -> bullFrac = 16.7% (<= 45% bear breadth!)
            AddMkt("BTCUSDT", 45000, -0.05, 900_000_000, "1");
            AddMkt("SOLUSDT", 60, -0.06, 180_000_000, "3");
            AddMkt("DUMP1USDT", 1.0, -0.25, 8_000_000, "4");
            AddMkt("DUMP2USDT", 1.0, -0.18, 6_000_000, "4");
            AddMkt("MILDREDUSDT", 1.0, -0.02, 5_000_000, "4");
            AddMkt("LONEPUMPUSDT", 1.0, +0.30, 5_000_000, "4");

            var cfg = new RuntimeConfig
            {
                TradingMode = "dry_run",
                StrategyType = "leader_2h15m",
                AutoLeader = new LeaderRotationConfig
                {
                    Enabled = true,
                    DirectionMode = "combo_lssb",
                    TopN = 4,
                    LssbTopLiquidN = 2,
                    LssbMinVolUsdt = 50_000_000,
                    LssbMaxTickBps = 3.5,
                    BullBreadthMin = 0.50,
                    BearBreadthMax = 0.45,
                    UseBtc4hGate = false
                },
                StorageDir = tmp
            };
            cfg.ValidateOrThrow();

            var simNow = new DateTime(2026, 12, 22, 18, 0, 0, DateTimeKind.Utc);
            var eng = new PortfolioEngine(cfg, cl, () => simNow);
            var (ok, msg) = await eng.ScanAndRotateLeadersAsync(force: true, triggerBackgroundWarmup: false);
            Assert.True(ok, msg);

            var snapSyms = eng.GetSnapshot().Config.Symbols;
            // Top 2 liquid low-tick majors get role "lssb"
            Assert.Equal("lssb", snapSyms.Single(s => s.Symbol == "BTCUSDT").EngineRole);
            Assert.Equal("lssb", snapSyms.Single(s => s.Symbol == "SOLUSDT").EngineRole);
            // Bear breadth selects losers with "leader_short" and blocks lone pumper
            Assert.Equal("leader_short", snapSyms.Single(s => s.Symbol == "DUMP1USDT").EngineRole);
            Assert.Equal("leader_short", snapSyms.Single(s => s.Symbol == "DUMP2USDT").EngineRole);
            Assert.DoesNotContain(snapSyms, s => s.Symbol == "LONEPUMPUSDT");
        }
        finally
        {
            if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
        }
    }

    [Fact]
    public async Task ComboLssb_LeaderLongOverridesLssbOnOverlapAndRestoresAfterCooldown()
    {
        var tmp = Path.Combine(Path.GetTempPath(), $"aitrade_combo_ovr_long_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tmp);
        try
        {
            var cl = new FakeBitgetClient();
            cl.Tickers.Clear();
            cl.Rules.Clear();

            void SetMkt(string sym, double px, double chg, double vol, string pricePlace = "4")
            {
                cl.Prices[sym] = px;
                cl.Tickers[sym] = new TickerInfo
                {
                    Symbol = sym,
                    LastPriceRaw = px.ToString(CultureInfo.InvariantCulture),
                    MarkPriceRaw = px.ToString(CultureInfo.InvariantCulture),
                    Change24hRaw = chg.ToString(CultureInfo.InvariantCulture),
                    UsdtVolumeRaw = vol.ToString(CultureInfo.InvariantCulture)
                };
                cl.Rules[sym] = new SymbolRule
                {
                    Symbol = sym, MinTradeNumRaw = "1", SizeMultiplierRaw = "1",
                    MinTradeUsdtRaw = "5", PricePlaceRaw = pricePlace, VolumePlaceRaw = "0",
                    PriceEndStepRaw = "1", SymbolStatus = "normal", SymbolType = "perpetual"
                };
            }

            // Bull breadth (5 green / 1 red = 83.3% >= 50%). MAGMAUSDT is top-3 volume AND #1 gainer.
            SetMkt("BTCUSDT", 45000, +0.02, 900_000_000, "1");
            SetMkt("ETHUSDT", 2500, +0.03, 500_000_000, "2");
            SetMkt("MAGMAUSDT", 1.2, +0.98, 320_000_000, "5");
            SetMkt("ALT1USDT", 1.0, +0.40, 8_000_000, "4");
            SetMkt("ALT2USDT", 1.0, +0.20, 6_000_000, "4");
            SetMkt("RED1USDT", 1.0, -0.15, 5_000_000, "4");

            var cfg = new RuntimeConfig
            {
                TradingMode = "dry_run",
                StrategyType = "leader_2h15m",
                AutoLeader = new LeaderRotationConfig
                {
                    Enabled = true,
                    DirectionMode = "combo_lssb",
                    TopN = 4,
                    LssbTopLiquidN = 3,
                    LssbMinVolUsdt = 50_000_000,
                    LssbMaxTickBps = 3.5,
                    BullBreadthMin = 0.50,
                    BearBreadthMax = 0.45,
                    UseBtc4hGate = false
                },
                StorageDir = tmp
            };
            cfg.ValidateOrThrow();

            var simNow = new DateTime(2026, 12, 29, 10, 30, 0, DateTimeKind.Utc);
            var eng = new PortfolioEngine(cfg, cl, () => simNow);
            var (ok, msg) = await eng.ScanAndRotateLeadersAsync(force: true, triggerBackgroundWarmup: false);
            Assert.True(ok, msg);

            var snapSyms = eng.GetSnapshot().Config.Symbols;
            Assert.Equal(snapSyms.Count, snapSyms.Select(s => s.Symbol).Distinct(StringComparer.OrdinalIgnoreCase).Count());
            Assert.Equal("lssb", snapSyms.Single(s => s.Symbol == "BTCUSDT").EngineRole);
            Assert.Equal("lssb", snapSyms.Single(s => s.Symbol == "ETHUSDT").EngineRole);
            Assert.Equal("leader_long", snapSyms.Single(s => s.Symbol == "MAGMAUSDT").EngineRole);
            Assert.Equal("leader_long", snapSyms.Single(s => s.Symbol == "ALT1USDT").EngineRole);
            Assert.DoesNotContain(snapSyms, s => s.Symbol == "ALT2USDT");

            // Once MAGMAUSDT cools off while staying top-3 volume, it cleanly returns to lssb.
            SetMkt("MAGMAUSDT", 1.2, +0.01, 320_000_000, "5");
            var (ok2, msg2) = await eng.ScanAndRotateLeadersAsync(force: true, triggerBackgroundWarmup: false);
            Assert.True(ok2, msg2);

            var afterSyms = eng.GetSnapshot().Config.Symbols;
            Assert.Equal("lssb", afterSyms.Single(s => s.Symbol == "MAGMAUSDT").EngineRole);
            Assert.Equal("leader_long", afterSyms.Single(s => s.Symbol == "ALT1USDT").EngineRole);
            Assert.Equal("leader_long", afterSyms.Single(s => s.Symbol == "ALT2USDT").EngineRole);
        }
        finally
        {
            if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
        }
    }

    [Fact]
    public async Task ComboLssb_LeaderShortOverridesLssbOnOverlap()
    {
        var tmp = Path.Combine(Path.GetTempPath(), $"aitrade_combo_ovr_short_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tmp);
        try
        {
            var cl = new FakeBitgetClient();
            cl.Tickers.Clear();
            cl.Rules.Clear();

            void AddMkt(string sym, double px, double chg, double vol, string pricePlace = "4")
            {
                cl.Prices[sym] = px;
                cl.Tickers[sym] = new TickerInfo
                {
                    Symbol = sym,
                    LastPriceRaw = px.ToString(CultureInfo.InvariantCulture),
                    MarkPriceRaw = px.ToString(CultureInfo.InvariantCulture),
                    Change24hRaw = chg.ToString(CultureInfo.InvariantCulture),
                    UsdtVolumeRaw = vol.ToString(CultureInfo.InvariantCulture)
                };
                cl.Rules[sym] = new SymbolRule
                {
                    Symbol = sym, MinTradeNumRaw = "1", SizeMultiplierRaw = "1",
                    MinTradeUsdtRaw = "5", PricePlaceRaw = pricePlace, VolumePlaceRaw = "0",
                    PriceEndStepRaw = "1", SymbolStatus = "normal", SymbolType = "perpetual"
                };
            }

            // Bear breadth (5 red / 1 green = 16.7% <= 45%). ZECUSDT is top-3 volume AND #1 loser.
            AddMkt("BTCUSDT", 45000, -0.04, 900_000_000, "1");
            AddMkt("ETHUSDT", 2500, -0.05, 500_000_000, "2");
            AddMkt("ZECUSDT", 40.0, -0.35, 300_000_000, "3");
            AddMkt("DUMP1USDT", 1.0, -0.22, 8_000_000, "4");
            AddMkt("DUMP2USDT", 1.0, -0.15, 6_000_000, "4");
            AddMkt("GREEN1USDT", 1.0, +0.20, 5_000_000, "4");

            var cfg = new RuntimeConfig
            {
                TradingMode = "dry_run",
                StrategyType = "leader_2h15m",
                AutoLeader = new LeaderRotationConfig
                {
                    Enabled = true,
                    DirectionMode = "combo_lssb",
                    TopN = 4,
                    LssbTopLiquidN = 3,
                    LssbMinVolUsdt = 50_000_000,
                    LssbMaxTickBps = 3.5,
                    BullBreadthMin = 0.50,
                    BearBreadthMax = 0.45,
                    UseBtc4hGate = false
                },
                StorageDir = tmp
            };
            cfg.ValidateOrThrow();

            var simNow = new DateTime(2026, 12, 22, 18, 0, 0, DateTimeKind.Utc);
            var eng = new PortfolioEngine(cfg, cl, () => simNow);
            var (ok, msg) = await eng.ScanAndRotateLeadersAsync(force: true, triggerBackgroundWarmup: false);
            Assert.True(ok, msg);

            var snapSyms = eng.GetSnapshot().Config.Symbols;
            Assert.Equal(snapSyms.Count, snapSyms.Select(s => s.Symbol).Distinct(StringComparer.OrdinalIgnoreCase).Count());
            Assert.Equal("lssb", snapSyms.Single(s => s.Symbol == "BTCUSDT").EngineRole);
            Assert.Equal("lssb", snapSyms.Single(s => s.Symbol == "ETHUSDT").EngineRole);
            Assert.Equal("leader_short", snapSyms.Single(s => s.Symbol == "ZECUSDT").EngineRole);
            Assert.Equal("leader_short", snapSyms.Single(s => s.Symbol == "DUMP1USDT").EngineRole);
            Assert.DoesNotContain(snapSyms, s => s.Symbol == "DUMP2USDT");
        }
        finally
        {
            if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
        }
    }

    [Fact]
    public async Task LeaderLossStreakThrottlesLeaderRiskWhilePreservingLssbAndPersistingAcrossRestart()
    {
        var tmp = Path.Combine(Path.GetTempPath(), $"aitrade_streak_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tmp);
        try
        {
            const long m15 = 900_000;
            var bars1 = Build15mUptrend(520, 10.0, 0.01, wick: 0.05);
            var n = bars1.Count;
            var prev = bars1[n - 2];
            bars1[n - 1] = new Candle(bars1[n - 1].Ts, prev.Close, prev.Close + 0.22, prev.Close - 0.02, prev.Close + 0.18, 250.0);

            var cl = new FakeBitgetClient();
            var cfg = new RuntimeConfig
            {
                TradingMode = "dry_run",
                DryEquity = 1000.0,
                StrategyType = "leader_2h15m",
                AutoLeader = new LeaderRotationConfig { Enabled = false },
                BarInterval = "15m",
                Leverage = 4,
                MaxTotalNotional = 4.0,
                MaxSymbolNotional = 2.0,
                MaxOpenPositions = 2,
                RiskPct = 0.02,
                Leader = new LeaderParams
                {
                    LossStreakTrigger = 2,
                    LossStreakHours = 24,
                    LossStreakRiskMult = 0.5
                },
                Symbols =
                [
                    new SymbolToggle { Symbol = "LEAD1USDT", Enabled = true, EngineRole = "leader_long" },
                    new SymbolToggle { Symbol = "LEAD2USDT", Enabled = false, EngineRole = "leader_long" },
                    new SymbolToggle { Symbol = "LEAD3USDT", Enabled = false, EngineRole = "leader_long" }
                ],
                StorageDir = tmp
            };
            cfg.ValidateOrThrow();

            // Bar n-1 closes -> LEAD1 opens at full 2.0% risk
            cl.CandleFeeds["LEAD1USDT"] = bars1;
            cl.CandleFeeds["LEAD2USDT"] = bars1;
            cl.CandleFeeds["LEAD3USDT"] = bars1;
            var entryPx = bars1[^1].Close;
            cl.Prices["LEAD1USDT"] = entryPx;
            cl.Prices["LEAD2USDT"] = entryPx;
            cl.Prices["LEAD3USDT"] = entryPx;

            var simNow = DateTimeOffset.FromUnixTimeMilliseconds(bars1[^1].Ts + m15 + 3_000).UtcDateTime;
            var eng = new PortfolioEngine(cfg, cl, () => simNow);
            foreach (var s in new[] { "LEAD1USDT", "LEAD2USDT", "LEAD3USDT" })
                Assert.True(await eng.WarmupSymbolAsync(s));

            await eng.PollCycleAsync();
            var p1 = Assert.Single(eng.GetSnapshot().Positions);
            Assert.Equal("LEAD1USDT", p1.Symbol);
            var fullSize = p1.Size;
            Assert.Equal(0.02, eng.GetSnapshot().Account.EffectiveLeaderRiskPct, 6);

            // Crash LEAD1 below stop -> Loss #1 (streak=1, still 2.0% risk)
            cl.Prices["LEAD1USDT"] = p1.Stop * 0.98;
            simNow = simNow.AddMinutes(2);
            await eng.FastTickAsync();
            Assert.Empty(eng.GetSnapshot().Positions);
            Assert.Equal(1, eng.GetSnapshot().Account.LeaderLossStreak);
            Assert.Equal(0.02, eng.GetSnapshot().Account.EffectiveLeaderRiskPct, 6);

            // Enable LEAD2 and trigger next breakout bar -> opens at full 2.0% risk, then hits stop -> Loss #2!
            await eng.SetSymbolEnabledAsync("LEAD1USDT", false);
            await eng.SetSymbolEnabledAsync("LEAD2USDT", true);
            var bars2 = bars1.ToList();
            var p2Prev = bars2[^1];
            bars2.Add(new Candle(p2Prev.Ts + m15, p2Prev.Close, p2Prev.Close + 0.25, p2Prev.Close - 0.02, p2Prev.Close + 0.20, 260.0));
            cl.CandleFeeds["LEAD2USDT"] = bars2;
            cl.Prices["LEAD2USDT"] = bars2[^1].Close;
            simNow = DateTimeOffset.FromUnixTimeMilliseconds(bars2[^1].Ts + m15 + 3_000).UtcDateTime;
            await eng.PollCycleAsync();

            var p2 = Assert.Single(eng.GetSnapshot().Positions);
            Assert.Equal("LEAD2USDT", p2.Symbol);

            cl.Prices["LEAD2USDT"] = p2.Stop * 0.98;
            simNow = simNow.AddMinutes(2);
            await eng.FastTickAsync();
            Assert.Empty(eng.GetSnapshot().Positions);
            Assert.Equal(2, eng.GetSnapshot().Account.LeaderLossStreak);
            Assert.Equal(0.01, eng.GetSnapshot().Account.EffectiveLeaderRiskPct, 6);

            // Restart engine from persisted storage -> throttle state must survive restart!
            var reloaded = new PortfolioEngine(cfg, cl, () => simNow);
            Assert.Equal(2, reloaded.GetSnapshot().Account.LeaderLossStreak);
            Assert.Equal(0.01, reloaded.GetSnapshot().Account.EffectiveLeaderRiskPct, 6);

            // Enable LEAD3 on next breakout bar during 24h throttle -> position risk-sized at ~50% (1.0% risk)!
            await reloaded.SetSymbolEnabledAsync("LEAD2USDT", false);
            await reloaded.SetSymbolEnabledAsync("LEAD3USDT", true);
            var bars3 = bars2.ToList();
            var p3Prev = bars3[^1];
            bars3.Add(new Candle(p3Prev.Ts + m15, p3Prev.Close, p3Prev.Close + 0.25, p3Prev.Close - 0.02, p3Prev.Close + 0.20, 260.0));
            cl.CandleFeeds["LEAD3USDT"] = bars3;
            cl.Prices["LEAD3USDT"] = bars3[^1].Close;
            Assert.True(await reloaded.WarmupSymbolAsync("LEAD3USDT"));
            simNow = DateTimeOffset.FromUnixTimeMilliseconds(bars3[^1].Ts + m15 + 3_000).UtcDateTime;
            await reloaded.PollCycleAsync();

            var p3 = Assert.Single(reloaded.GetSnapshot().Positions);
            Assert.Equal("LEAD3USDT", p3.Symbol);
            // Equity is ~960U after two 2% losses, so 1% risk size at slightly higher price is ~0.46x..0.52x of fullSize
            Assert.InRange(p3.Size / fullSize, 0.43, 0.55);

            // Advance 25 hours -> throttle expires and effective risk returns to 2.0%
            simNow = simNow.AddHours(25);
            await reloaded.FastTickAsync();
            Assert.Equal(0.02, reloaded.GetSnapshot().Account.EffectiveLeaderRiskPct, 6);
        }
        finally
        {
            if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
        }
    }
}
