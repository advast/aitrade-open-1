using System.Globalization;
using AiTrade.Core.Bitget;
using AiTrade.Core.Engine;
using AiTrade.Core.Strategy;
using Xunit;

namespace AiTrade.Tests;

internal sealed class FakeBitgetClient : IBitgetClient
{
    private readonly Lock _lock = new();
    public BitgetCredentials Creds { get; private set; }
    public string PosMode { get; set; } = "hedge_mode";
    public double Equity { get; set; } = 1000.0;
    public Dictionary<string, double> Prices { get; } = new(StringComparer.OrdinalIgnoreCase)
    {
        ["AVAXUSDT"] = 25.0,
        ["SOLUSDT"] = 140.0,
        ["ZECUSDT"] = 45.0
    };
    public Dictionary<string, TickerInfo> Tickers { get; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, SymbolRule> Rules { get; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, List<Candle>> CandleFeeds { get; } = new(StringComparer.OrdinalIgnoreCase);
    public List<ExchangePosition> Positions { get; } = [];
    public List<PendingOrder> PendingOrders { get; } = [];
    public List<PlanOrder> PlanOrders { get; } = [];
    public List<BitgetOrderRequest> PlacedOrders { get; } = [];
    public int CanceledPlansCount { get; private set; }
    public int PlacedTpslCount { get; private set; }

    public FakeBitgetClient(BitgetCredentials? creds = null)
    {
        Creds = creds ?? new BitgetCredentials("https://mock", "ak_12345678", "sec", "pass", 0);
    }

    public BitgetCredentials CurrentCredentials { get { lock (_lock) return Creds; } }
    public bool IsConfigured => CurrentCredentials.IsConfigured;
    public void UpdateCredentials(BitgetCredentials credentials) { lock (_lock) Creds = credentials; }

    public Task<List<Candle>> GetCandlesAsync(string symbol, string productType, string granularity, int limit, long startTime = 0, long endTime = 0, CancellationToken ct = default)
    {
        lock (_lock)
        {
            if (CandleFeeds.TryGetValue(symbol, out var list))
            {
                return Task.FromResult(list.TakeLast(limit).ToList());
            }
            return Task.FromResult(new List<Candle>());
        }
    }

    public Task<List<Candle>> GetHistoryCandlesAsync(string symbol, string productType, string granularity, int limit, long endTime, CancellationToken ct = default)
    {
        lock (_lock)
        {
            if (!CandleFeeds.TryGetValue(symbol, out var list)) return Task.FromResult(new List<Candle>());
            return Task.FromResult(list.Where(c => c.Ts < endTime).TakeLast(limit).ToList());
        }
    }

    public Task<TickerInfo> GetTickerAsync(string symbol, string productType, CancellationToken ct = default)
    {
        lock (_lock)
        {
            if (Tickers.TryGetValue(symbol, out var tk)) return Task.FromResult(tk);
            var px = Prices.TryGetValue(symbol, out var p) ? p : 10.0;
            return Task.FromResult(new TickerInfo { Symbol = symbol, LastPriceRaw = px.ToString(CultureInfo.InvariantCulture) });
        }
    }

    public Task<List<TickerInfo>> GetAllTickersAsync(string productType, CancellationToken ct = default)
    {
        lock (_lock)
        {
            if (Tickers.Count > 0) return Task.FromResult(Tickers.Values.ToList());
            return Task.FromResult(Prices.Select(kv => new TickerInfo
            {
                Symbol = kv.Key,
                LastPriceRaw = kv.Value.ToString(CultureInfo.InvariantCulture)
            }).ToList());
        }
    }

    public Task<SymbolRule> GetSymbolRuleAsync(string symbol, string productType, CancellationToken ct = default)
    {
        lock (_lock)
        {
            if (Rules.TryGetValue(symbol, out var rl)) return Task.FromResult(rl);
            return Task.FromResult(new SymbolRule
            {
                Symbol = symbol, MinTradeNumRaw = "0.01", SizeMultiplierRaw = "0.01", MinTradeUsdtRaw = "5",
                PricePlaceRaw = "4", VolumePlaceRaw = "2", PriceEndStepRaw = "1"
            });
        }
    }

    public Task<List<SymbolRule>> GetAllSymbolRulesAsync(string productType, CancellationToken ct = default)
    {
        lock (_lock)
        {
            if (Rules.Count > 0) return Task.FromResult(Rules.Values.ToList());
            return Task.FromResult(Prices.Keys.Select(sym => new SymbolRule
            {
                Symbol = sym, MinTradeNumRaw = "0.01", SizeMultiplierRaw = "0.01", MinTradeUsdtRaw = "5",
                PricePlaceRaw = "4", VolumePlaceRaw = "2", PriceEndStepRaw = "1"
            }).ToList());
        }
    }

    public Task<AccountInfo> GetAccountAsync(string symbol, string productType, string marginCoin, CancellationToken ct = default)
    {
        lock (_lock)
        {
            return Task.FromResult(new AccountInfo
            {
                AccountEquityRaw = Equity.ToString(CultureInfo.InvariantCulture),
                AvailableRaw = Equity.ToString(CultureInfo.InvariantCulture),
                PosMode = PosMode
            });
        }
    }

    public Task<List<ExchangePosition>> GetSinglePositionAsync(string symbol, string productType, string marginCoin, CancellationToken ct = default)
    {
        lock (_lock) return Task.FromResult(Positions.Where(p => p.Symbol == symbol).ToList());
    }

    public Task<List<ExchangePosition>> GetAllPositionsAsync(string productType, string marginCoin, CancellationToken ct = default)
    {
        lock (_lock) return Task.FromResult(Positions.ToList());
    }

    public Task SetMarginModeAsync(string symbol, string productType, string marginCoin, string marginMode, CancellationToken ct = default)
        => Task.CompletedTask;

    public Task<LeverageResult> SetLeverageAsync(string symbol, string productType, string marginCoin, int leverage, string holdSide, CancellationToken ct = default)
    {
        var s = leverage.ToString(CultureInfo.InvariantCulture);
        return Task.FromResult(new LeverageResult { Symbol = symbol, LongLeverage = s, ShortLeverage = s, CrossMarginLeverage = s });
    }

    public Task<OrderResult> PlaceOrderAsync(BitgetOrderRequest request, CancellationToken ct = default)
    {
        lock (_lock)
        {
            PlacedOrders.Add(request);
            var oid = $"ord-{PlacedOrders.Count}";
            var px = Prices.TryGetValue(request.Symbol, out var p) ? p : 10.0;
            var qty = double.Parse(request.Size, CultureInfo.InvariantCulture);

            if (request.OrderType == "limit")
            {
                PendingOrders.Add(new PendingOrder
                {
                    OrderId = oid, ClientOid = request.ClientOid, Symbol = request.Symbol,
                    Side = request.Side, TradeSide = request.TradeSide, OrderType = "limit",
                    Price = request.Price, Size = request.Size, Status = "live"
                });
                return Task.FromResult(new OrderResult { OrderId = oid, ClientOid = request.ClientOid });
            }

            var isClose = request.TradeSide == "close" || request.ReduceOnly;
            var posSide = PosMode == "one_way_mode"
                ? (request.Side == "buy" ? "long" : "short")
                : (request.Side == "buy" ? "long" : "short");

            if (!isClose)
            {
                var existing = Positions.FirstOrDefault(x => x.Symbol == request.Symbol && x.NormalizedSide == posSide);
                if (existing is null)
                {
                    Positions.Add(new ExchangePosition
                    {
                        Symbol = request.Symbol, HoldSide = posSide, TotalRaw = qty.ToString(CultureInfo.InvariantCulture),
                        OpenPriceAvgRaw = px.ToString(CultureInfo.InvariantCulture), MarkPriceRaw = px.ToString(CultureInfo.InvariantCulture)
                    });
                }
                else
                {
                    var nq = existing.Size + qty;
                    existing.TotalRaw = nq.ToString(CultureInfo.InvariantCulture);
                }
                if (!string.IsNullOrEmpty(request.PresetStopLossPrice))
                {
                    PlanOrders.Add(new PlanOrder
                    {
                        OrderId = $"pl-{PlanOrders.Count + 1}", Symbol = request.Symbol,
                        PlanType = "pos_loss", PosSide = posSide, TriggerPriceRaw = request.PresetStopLossPrice
                    });
                }
            }
            else
            {
                var target = Positions.FirstOrDefault(x => x.Symbol == request.Symbol);
                if (target is not null)
                {
                    var rem = target.Size - qty;
                    if (rem <= 1e-6) Positions.Remove(target);
                    else target.TotalRaw = rem.ToString(CultureInfo.InvariantCulture);
                }
            }
            return Task.FromResult(new OrderResult { OrderId = oid, ClientOid = request.ClientOid });
        }
    }

    public Task<OrderDetail?> GetOrderDetailAsync(string symbol, string productType, string? orderId, string? clientOid, CancellationToken ct = default)
        => Task.FromResult<OrderDetail?>(null);

    public Task<List<PendingOrder>> GetPendingOrdersAsync(string productType, string? symbol = null, CancellationToken ct = default)
    {
        lock (_lock) return Task.FromResult(PendingOrders.ToList());
    }

    public Task CancelOrderAsync(string symbol, string productType, string orderId, CancellationToken ct = default)
    {
        lock (_lock) { PendingOrders.RemoveAll(o => o.OrderId == orderId); return Task.CompletedTask; }
    }

    public Task<OrderResult> PlacePosTpslAsync(string symbol, string productType, string marginCoin, string marginMode, string planType, string holdSide, string triggerPrice, string clientOid, CancellationToken ct = default)
    {
        lock (_lock)
        {
            PlacedTpslCount++;
            var id = $"tp-{PlanOrders.Count + 1}";
            var ps = holdSide == "buy" ? "net" : holdSide == "sell" ? "net" : holdSide;
            PlanOrders.Add(new PlanOrder
            {
                OrderId = id, ClientOid = clientOid, Symbol = symbol, PlanType = planType, PosSide = ps, TriggerPriceRaw = triggerPrice
            });
            return Task.FromResult(new OrderResult { OrderId = id, ClientOid = clientOid });
        }
    }

    public Task<List<PlanOrder>> GetPendingPlanOrdersAsync(string? symbol, string productType, string planType = "profit_loss", CancellationToken ct = default)
    {
        lock (_lock) return Task.FromResult(PlanOrders.Where(o => symbol is null || o.Symbol == symbol).ToList());
    }

    public Task CancelPlanOrderAsync(string symbol, string productType, string planType, string orderId, CancellationToken ct = default)
    {
        lock (_lock) { CanceledPlansCount += PlanOrders.RemoveAll(o => o.OrderId == orderId); return Task.CompletedTask; }
    }
}

public sealed class PortfolioEngineTests
{
    private static RuntimeConfig NewTempConfig(string dir)
    {
        var cfg = new RuntimeConfig
        {
            TradingMode = "live",
            StrategyType = "lssb",
            AutoLeader = new LeaderRotationConfig { Enabled = false },
            BarInterval = "15m",
            Leverage = 4,
            MaxTotalNotional = 4.0,
            MaxSymbolNotional = 2.0,
            RiskPct = 0.025,
            StorageDir = dir
        };
        cfg.ValidateOrThrow();
        return cfg;
    }

    [Fact]
    public async Task LiveWaitKeysGateAndShared4xCapAndManualLifecycleWork()
    {
        var tmp = Path.Combine(Path.GetTempPath(), $"aitrade_t_{Guid.NewGuid():N}");
        try
        {
            var emptyClient = new FakeBitgetClient(new BitgetCredentials("https://mock", "", "", ""));
            var eng = new PortfolioEngine(NewTempConfig(tmp), emptyClient);
            Assert.Equal("live_wait_keys", eng.GetSnapshot().EngineStatus);
            Assert.Equal(3, eng.GetSnapshot().Symbols.Count);

            // Provide keys and preflight into live
            var (okLive, _) = await eng.SaveCredentialsAsync(new BitgetCredentials("https://mock", "ak_real_999", "sec", "pass"), activateLive: true);
            Assert.True(okLive);
            Assert.Equal("live", eng.GetSnapshot().EngineStatus);
            Assert.Equal("hedge_mode", eng.GetSnapshot().PosMode);

            await eng.PollCycleAsync();

            // Manual open AVAXUSDT with RiskPct 2.5% & auto 2.5% stop -> notional = 1.0x (1000 U) <= MaxSymbol 2.0x
            var open1 = await eng.ManualOpenAsync(new ManualOrderRequest
            {
                Symbol = "AVAXUSDT", Side = "long", OrderType = "market",
                SizingMode = "risk_pct", SizingValue = 0.025, AutoStructStop = true, AutoManage = true
            });
            Assert.True(open1.Ok, open1.Error);
            Assert.InRange(open1.NotionalUsdt, 990, 1010);

            // Manual open SOLUSDT requesting 5000U notional -> automatically capped to MaxSymbolNotional 2.0x (2000U)
            var open2 = await eng.ManualOpenAsync(new ManualOrderRequest
            {
                Symbol = "SOLUSDT", Side = "long", OrderType = "market",
                SizingMode = "notional", SizingValue = 5000.0, AutoStructStop = true
            });
            Assert.True(open2.Ok, open2.Error);
            Assert.InRange(open2.NotionalUsdt, 1980, 2005);
            Assert.Contains("保护", open2.Warning);

            // Manual open ZECUSDT requesting 2000U -> remaining total headroom is 4000 - 3000 = 1000U!
            var prev3 = await eng.PreviewManualOrderAsync(new ManualOrderRequest
            {
                Symbol = "ZECUSDT", Side = "short", OrderType = "market",
                SizingMode = "notional", SizingValue = 2000.0, AutoStructStop = true
            });
            Assert.True(prev3.Ok);
            Assert.InRange(prev3.NotionalUsdt, 980, 1015);
            Assert.InRange(prev3.AfterTotalMult, 3.95, 4.02);

            // Price rises on AVAX -> move stop to Breakeven (BE), placing new pos_loss and canceling superseded stop
            emptyClient.Prices["AVAXUSDT"] = 27.0;
            await eng.FastTickAsync();
            var (okBe, msgBe) = await eng.UpdatePositionTpslAsync("AVAXUSDT", null, null, moveToBreakeven: true);
            Assert.True(okBe, msgBe);
            Assert.True(emptyClient.CanceledPlansCount >= 1);

            // 50% partial close on AVAX
            var (okHalf, _) = await eng.ManualCloseAsync("AVAXUSDT", 0.50);
            Assert.True(okHalf);
            Assert.Single(eng.GetSnapshot().Positions, p => p.Symbol == "AVAXUSDT");
            var halfSize = eng.GetSnapshot().Positions.Single(p => p.Symbol == "AVAXUSDT").Size;
            Assert.InRange(halfSize, 19.5, 20.5);

            // Reverse SOLUSDT long -> short
            var (okRev, revMsg, revOpen) = await eng.ManualReverseAsync("SOLUSDT");
            Assert.True(okRev, revMsg);
            Assert.Equal("short", revOpen!.Side);

            // Kill switch closes all open positions & halts
            var (okKill, _) = await eng.TriggerKillSwitchAsync(closeAll: true);
            Assert.True(okKill);
            Assert.Equal("halted", eng.GetSnapshot().EngineStatus);
            Assert.Empty(eng.GetSnapshot().Positions);

            // Reset & rebaseline peak after withdrawal
            emptyClient.Equity = 1450.0;
            await eng.ResetBreakersAsync(rebaselinePeak: true);
            Assert.Equal("live", eng.GetSnapshot().EngineStatus);
            Assert.Equal(1450.0, eng.GetSnapshot().Account.EquityPeak, 2);
        }
        finally
        {
            if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
        }
    }

    [Fact]
    public async Task OneWayModeAdaptsOrderSidesAndKillSwitchCancelsLimits()
    {
        var tmp = Path.Combine(Path.GetTempPath(), $"aitrade_ow_{Guid.NewGuid():N}");
        try
        {
            var cl = new FakeBitgetClient { PosMode = "one_way_mode" };
            var eng = new PortfolioEngine(NewTempConfig(tmp), cl);
            await eng.PreflightAndActivateLiveAsync();

            var ord = await eng.ManualOpenAsync(new ManualOrderRequest
            {
                Symbol = "ZECUSDT", Side = "short", OrderType = "limit", LimitPrice = 48.0,
                SizingMode = "notional", SizingValue = 400.0, AutoStructStop = true
            });
            Assert.True(ord.Ok, ord.Error);
            Assert.Single(cl.PendingOrders);
            Assert.Equal(string.Empty, cl.PlacedOrders[0].TradeSide);

            // Cancel limit order via KillSwitch
            await eng.TriggerKillSwitchAsync(closeAll: true);
            Assert.Empty(cl.PendingOrders);
        }
        finally
        {
            if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
        }
    }

    [Fact]
    public async Task AutoSignalBreakoutOpensLivePositionOnFresh15mClose()
    {
        var tmp = Path.Combine(Path.GetTempPath(), $"aitrade_auto_{Guid.NewGuid():N}");
        try
        {
            const long m15 = 900_000;
            const int count = 5500;
            var baseEnd = 1_700_000_000_000L - (1_700_000_000_000L % 3_600_000L);
            var startTs = baseEnd - (long)(count - 1) * m15;

            var bars = new List<Candle>(count);
            var px = 10.0;
            for (var i = 0; i < count - 1; i++)
            {
                var o = px;
                var c = px + 0.004;
                var w = i >= count - 72 ? 0.04 : 0.45;
                bars.Add(new Candle(startTs + i * m15, o, Math.Max(o, c) + w, Math.Min(o, c) - w, c, 100.0));
                px = c;
            }
            var prev = bars[^1];
            bars.Add(new Candle(baseEnd, prev.Close, prev.Close + 0.85, prev.Close - 0.05, prev.Close + 0.80, 300.0));

            var cl = new FakeBitgetClient();
            cl.CandleFeeds["AVAXUSDT"] = bars.Take(bars.Count - 1).ToList();
            cl.Prices["AVAXUSDT"] = prev.Close;

            var simNow = DateTimeOffset.FromUnixTimeMilliseconds(prev.Ts + m15 + 5_000).UtcDateTime;
            var eng = new PortfolioEngine(NewTempConfig(tmp), cl, () => simNow);
            await eng.RefreshSymbolRulesAsync();
            await eng.PreflightAndActivateLiveAsync();

            var warmed = await eng.WarmupSymbolAsync("AVAXUSDT");
            Assert.True(warmed);
            await eng.PollCycleAsync();
            Assert.Empty(eng.GetSnapshot().Positions);

            // Next 15m bar closes -> fresh breakout_long signal opens live position
            cl.CandleFeeds["AVAXUSDT"] = bars;
            cl.Prices["AVAXUSDT"] = bars[^1].Close;
            simNow = DateTimeOffset.FromUnixTimeMilliseconds(bars[^1].Ts + m15 + 5_000).UtcDateTime;
            await eng.PollCycleAsync();

            var pos = Assert.Single(eng.GetSnapshot().Positions);
            Assert.Equal("AVAXUSDT", pos.Symbol);
            Assert.Equal("long", pos.Side);
            Assert.Equal("breakout_long", pos.Mode);
            Assert.True(pos.ProtectiveStopVerified);
        }
        finally
        {
            if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
        }
    }

    [Fact]
    public async Task ExternalAndManualUnmanagedPositionsNeverGetStopLossTakenOver()
    {
        var tmp = Path.Combine(Path.GetTempPath(), $"aitrade_manual_{Guid.NewGuid():N}");
        try
        {
            var cl = new FakeBitgetClient();
            cl.Prices["INITUSDT"] = 0.14;
            cl.Positions.Add(new ExchangePosition
            {
                Symbol = "INITUSDT", HoldSide = "short", TotalRaw = "500",
                OpenPriceAvgRaw = "0.14", MarkPriceRaw = "0.14"
            });
            cl.Positions.Add(new ExchangePosition
            {
                Symbol = "AVAXUSDT", HoldSide = "long", TotalRaw = "10",
                OpenPriceAvgRaw = "25.0", MarkPriceRaw = "25.0"
            });
            // User has an existing stop loss on AVAXUSDT, none on INITUSDT
            cl.PlanOrders.Add(new PlanOrder
            {
                OrderId = "user-sl-1", Symbol = "AVAXUSDT", PlanType = "pos_loss",
                PosSide = "long", TriggerPriceRaw = "22.0"
            });

            var simNow = new DateTime(2026, 12, 22, 5, 30, 0, DateTimeKind.Utc);
            var eng = new PortfolioEngine(NewTempConfig(tmp), cl, () => simNow);
            await eng.PreflightAndActivateLiveAsync();

            var initPos = Assert.Single(eng.GetSnapshot().Positions, p => p.Symbol == "INITUSDT");
            Assert.False(initPos.AutoManage);
            Assert.True(initPos.ManualOrigin);
            Assert.Equal(0, initPos.Stop);
            Assert.False(initPos.ProtectiveStopVerified);

            var avaxPos = Assert.Single(eng.GetSnapshot().Positions, p => p.Symbol == "AVAXUSDT");
            Assert.False(avaxPos.AutoManage);
            Assert.Equal(22.0, avaxPos.Stop);
            Assert.True(avaxPos.ProtectiveStopVerified);

            // User removes their stop loss on AVAXUSDT & price crashes far past both 22.0 and 2.5%
            cl.PlanOrders.Clear();
            cl.Prices["INITUSDT"] = 0.25;
            cl.Prices["AVAXUSDT"] = 15.0;
            simNow = simNow.AddSeconds(30);

            await eng.PollCycleAsync();
            await eng.FastTickAsync();

            Assert.Equal(0, cl.PlacedTpslCount);
            Assert.Empty(cl.PlacedOrders);
            Assert.Empty(cl.PlanOrders);

            avaxPos = Assert.Single(eng.GetSnapshot().Positions, p => p.Symbol == "AVAXUSDT");
            Assert.Equal(0, avaxPos.Stop);
            Assert.False(avaxPos.ProtectiveStopVerified);
            Assert.Single(eng.GetSnapshot().Positions, p => p.Symbol == "INITUSDT");

            // Manual UI open with AutoManage = false and no explicit stop loss -> does not attach preset SL or patrol SL
            cl.Prices["SOLUSDT"] = 140.0;
            var manOpen = await eng.ManualOpenAsync(new ManualOrderRequest
            {
                Symbol = "SOLUSDT", Side = "long", OrderType = "market",
                SizingMode = "notional", SizingValue = 200.0, AutoStructStop = true, AutoManage = false
            });
            Assert.True(manOpen.Ok, manOpen.Error);
            Assert.Equal(string.Empty, cl.PlacedOrders[^1].PresetStopLossPrice);

            var solPos = Assert.Single(eng.GetSnapshot().Positions, p => p.Symbol == "SOLUSDT");
            Assert.Equal(0, solPos.Stop);
            Assert.False(solPos.ProtectiveStopVerified);

            simNow = simNow.AddSeconds(30);
            await eng.PollCycleAsync();
            Assert.Equal(0, cl.PlacedTpslCount);

            // Manual UI open with AutoManage = false and explicit stop loss -> honors preset SL, skips patrol/software stop after user removes it
            cl.Prices["ZECUSDT"] = 45.0;
            var manWithSl = await eng.ManualOpenAsync(new ManualOrderRequest
            {
                Symbol = "ZECUSDT", Side = "long", OrderType = "market",
                SizingMode = "notional", SizingValue = 200.0, StopLoss = 40.0, AutoStructStop = false, AutoManage = false
            });
            Assert.True(manWithSl.Ok, manWithSl.Error);
            Assert.Equal("40.0000", cl.PlacedOrders[^1].PresetStopLossPrice);

            cl.PlanOrders.RemoveAll(o => o.Symbol == "ZECUSDT");
            cl.Prices["ZECUSDT"] = 35.0;
            simNow = simNow.AddSeconds(30);
            await eng.PollCycleAsync();
            await eng.FastTickAsync();
            Assert.Equal(0, cl.PlacedTpslCount);
            Assert.Single(eng.GetSnapshot().Positions, p => p.Symbol == "ZECUSDT");
        }
        finally
        {
            if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
        }
    }

    [Fact]
    public async Task AutoManagedPositionStillRehangsMissingStopAndTogglingToManualStopsTakeover()
    {
        var tmp = Path.Combine(Path.GetTempPath(), $"aitrade_guard_{Guid.NewGuid():N}");
        try
        {
            var cl = new FakeBitgetClient();
            var simNow = new DateTime(2026, 12, 22, 6, 0, 0, DateTimeKind.Utc);
            var eng = new PortfolioEngine(NewTempConfig(tmp), cl, () => simNow);
            await eng.PreflightAndActivateLiveAsync();

            var open = await eng.ManualOpenAsync(new ManualOrderRequest
            {
                Symbol = "AVAXUSDT", Side = "long", OrderType = "market",
                SizingMode = "notional", SizingValue = 300.0, StopLoss = 23.0, AutoStructStop = false, AutoManage = true
            });
            Assert.True(open.Ok, open.Error);

            // Auto-managed position loses its exchange stop -> patrol must re-hang it
            cl.PlanOrders.Clear();
            simNow = simNow.AddSeconds(30);
            await eng.PollCycleAsync();
            Assert.Equal(1, cl.PlacedTpslCount);
            Assert.Single(cl.PlanOrders, o => o.Symbol == "AVAXUSDT" && o.IsLossStop);

            // Toggle to pure manual -> removing exchange stop must NOT be re-hung and must NOT software-close
            await eng.SetPositionAutoManageAsync("AVAXUSDT", false);
            cl.PlanOrders.Clear();
            cl.Prices["AVAXUSDT"] = 18.0;
            simNow = simNow.AddSeconds(30);
            await eng.PollCycleAsync();
            await eng.FastTickAsync();
            Assert.Equal(1, cl.PlacedTpslCount);
            Assert.Empty(cl.PlanOrders);
            Assert.Single(eng.GetSnapshot().Positions, p => p.Symbol == "AVAXUSDT");
        }
        finally
        {
            if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
        }
    }
}
