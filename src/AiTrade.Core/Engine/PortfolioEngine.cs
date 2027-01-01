using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AiTrade.Core.Bitget;
using AiTrade.Core.Strategy;

namespace AiTrade.Core.Engine;

public sealed class PortfolioEngine
{
    private const long HourMs = 3_600_000;
    private static readonly JsonSerializerOptions JournalJsonOpts = new() { PropertyNameCaseInsensitive = true };

    private readonly IBitgetClient _client;
    private readonly Func<DateTime> _utcNow;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly string _statePath;
    private readonly string _journalPath;

    private RuntimeConfig _cfg;
    private PortfolioState _state;

    private readonly Dictionary<string, List<Candle>> _bars = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, SymbolRule> _rules = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, TickerInfo> _tickers = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, IPreparedStrategy> _prepared = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, SymbolTelemetry> _telemetry = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, DateTime> _warmupExhaustedUntilUtc = new(StringComparer.OrdinalIgnoreCase);

    private readonly List<TradeJournalEntry> _journal = [];
    private readonly List<EngineLogEntry> _logs = [];
    private readonly List<PendingOrder> _pendingOrders = [];
    private readonly List<PlanOrder> _planOrders = [];

    private AccountInfo? _lastAccount;
    private string _posMode = "unknown";
    private string _lastError = string.Empty;
    private string _lastLeaderScanUtc = string.Empty;
    private double _lastMarketBullFrac = 0.5;
    private int _lastBtc4hTrend;
    private DateTime _rateLimitedUntilUtc = DateTime.MinValue;
    private DateTime _lastProtectCheckUtc = DateTime.MinValue;

    private volatile DashboardSnapshot _snapshot = new();
    public event Action<DashboardSnapshot>? SnapshotUpdated;

    public PortfolioEngine(RuntimeConfig config, IBitgetClient client, Func<DateTime>? utcNow = null)
    {
        _cfg = config.Clone();
        _cfg.ValidateOrThrow();
        _client = client;
        _utcNow = utcNow ?? (() => DateTime.UtcNow);

        Directory.CreateDirectory(_cfg.StorageDir);
        _statePath = Path.Combine(_cfg.StorageDir, "portfolio_state.json");
        _journalPath = Path.Combine(_cfg.StorageDir, "trade_journal.jsonl");
        _state = PortfolioState.LoadOrNew(_statePath, _cfg.DryEquity);

        foreach (var sym in _cfg.Symbols)
        {
            _state.GetOrCreateSymbol(sym.Symbol);
        }

        LoadJournalTail();
        AddLogUnsafe("INFO", $"[{_cfg.PlanTag}] 系统初始化: strat={_cfg.StrategyType}, dir={_cfg.AutoLeader.DirectionMode}, mode={_cfg.TradingMode}, tf={_cfg.BarInterval}, 杠杆={_cfg.Leverage}x, 单笔风险={_cfg.RiskPct:P1}, 总名义上限={_cfg.MaxTotalNotional:F1}x, 持仓上限={(_cfg.MaxOpenPositions > 0 ? $"{_cfg.MaxOpenPositions}笔" : "不限")}, 自动轮换={_cfg.AutoLeader.Enabled}");
        RebuildSnapshotUnsafe();
    }

    public DashboardSnapshot GetSnapshot() => _snapshot;

    public IReadOnlyList<TradeJournalEntry> GetJournal(int limit = 100)
    {
        _gate.Wait();
        try
        {
            return _journal.TakeLast(Math.Clamp(limit, 1, 500)).Reverse().ToList();
        }
        finally
        {
            _gate.Release();
        }
    }

    public IReadOnlyList<EngineLogEntry> GetLogs(int limit = 200)
    {
        _gate.Wait();
        try
        {
            return _logs.TakeLast(Math.Clamp(limit, 1, 500)).Reverse().ToList();
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task StartAsync(CancellationToken ct)
    {
        await RefreshSymbolRulesAsync(ct).ConfigureAwait(false);
        if (string.Equals(_cfg.TradingMode, "live", StringComparison.OrdinalIgnoreCase) && _client.IsConfigured)
        {
            try
            {
                await PreflightInternalAsync(activateLive: false, ct).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                await RecordErrorAsync($"实盘启动预检警告: {ex.Message}").ConfigureAwait(false);
            }
        }

        if (_cfg.AutoLeader.Enabled)
        {
            try
            {
                await ScanAndRotateLeadersAsync(force: true, ct, triggerBackgroundWarmup: false).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                await RecordErrorAsync($"启动龙头扫描异常: {ex.Message}").ConfigureAwait(false);
            }
        }

        var warmupTask = Task.Run(() => RunWarmupAsync(ct), ct);
        var tickerTask = Task.Run(() => RunFastLoopAsync(ct), ct);
        var pollTask = Task.Run(() => RunPollLoopAsync(ct), ct);
        var scanTask = Task.Run(() => RunLeaderScanLoopAsync(ct), ct);
        await Task.WhenAll(warmupTask, tickerTask, pollTask, scanTask).ConfigureAwait(false);
    }

    private async Task RunLeaderScanLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            int intervalMin;
            bool enabled;
            await _gate.WaitAsync(ct).ConfigureAwait(false);
            try
            {
                enabled = _cfg.AutoLeader.Enabled;
                intervalMin = Math.Max(1, _cfg.AutoLeader.ScanIntervalMin);
            }
            finally
            {
                _gate.Release();
            }

            try
            {
                var delay = enabled
                    ? ComputeNextAlignedScanDelay(_utcNow(), intervalMin)
                    : TimeSpan.FromMinutes(5);
                await Task.Delay(delay, ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                break;
            }

            if (!enabled) continue;
            try
            {
                await ScanAndRotateLeadersAsync(force: false, ct).ConfigureAwait(false);
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                await RecordErrorAsync($"定时龙头轮换异常: {ex.Message}").ConfigureAwait(false);
            }
        }
    }

    private async Task RunWarmupAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            List<string> syms;
            await _gate.WaitAsync(ct).ConfigureAwait(false);
            try
            {
                syms = _cfg.Symbols.Select(s => s.Symbol).ToList();
            }
            finally
            {
                _gate.Release();
            }

            var allReady = true;
            foreach (var sym in syms)
            {
                if (ct.IsCancellationRequested) break;
                try
                {
                    var ready = await WarmupSymbolAsync(sym, ct).ConfigureAwait(false);
                    if (!ready) allReady = false;
                }
                catch (Exception ex) when (!ct.IsCancellationRequested)
                {
                    allReady = false;
                    await RecordErrorAsync($"{sym} 历史回补异常: {ex.Message}").ConfigureAwait(false);
                }
            }

            try
            {
                await Task.Delay(allReady ? TimeSpan.FromMinutes(10) : TimeSpan.FromSeconds(15), ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    private async Task RunFastLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await FastTickAsync(ct).ConfigureAwait(false);
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                await RecordErrorAsync($"行情快照刷新异常: {ex.Message}").ConfigureAwait(false);
            }

            int delaySec;
            await _gate.WaitAsync(ct).ConfigureAwait(false);
            try { delaySec = _cfg.TickerSeconds; }
            finally { _gate.Release(); }

            try { await Task.Delay(TimeSpan.FromSeconds(Math.Max(2, delaySec)), ct).ConfigureAwait(false); }
            catch (OperationCanceledException) { break; }
        }
    }

    private async Task RunPollLoopAsync(CancellationToken ct)
    {
        try { await PollCycleAsync(ct).ConfigureAwait(false); }
        catch (Exception ex) when (!ct.IsCancellationRequested) { await RecordErrorAsync($"初始轮询异常: {ex.Message}").ConfigureAwait(false); }

        while (!ct.IsCancellationRequested)
        {
            int delaySec;
            await _gate.WaitAsync(ct).ConfigureAwait(false);
            try { delaySec = _cfg.PollSeconds; }
            finally { _gate.Release(); }

            try { await Task.Delay(TimeSpan.FromSeconds(Math.Max(5, delaySec)), ct).ConfigureAwait(false); }
            catch (OperationCanceledException) { break; }

            try
            {
                await PollCycleAsync(ct).ConfigureAwait(false);
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                await RecordErrorAsync($"策略周期异常: {ex.Message}").ConfigureAwait(false);
            }
        }
    }

    public async Task RefreshSymbolRulesAsync(CancellationToken ct = default)
    {
        List<string> syms;
        string productType;
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            syms = _cfg.Symbols.Select(s => s.Symbol).ToList();
            productType = _cfg.ProductType;
        }
        finally
        {
            _gate.Release();
        }

        foreach (var sym in syms)
        {
            try
            {
                var rule = await _client.GetSymbolRuleAsync(sym, productType, ct).ConfigureAwait(false);
                await _gate.WaitAsync(ct).ConfigureAwait(false);
                try
                {
                    _rules[sym] = rule;
                }
                finally
                {
                    _gate.Release();
                }
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                await RecordErrorAsync($"拉取 {sym} 合约规格失败: {ex.Message}").ConfigureAwait(false);
            }
        }
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try { RebuildSnapshotUnsafe(); }
        finally { _gate.Release(); }
    }

    public async Task<bool> WarmupSymbolAsync(string symbol, CancellationToken ct = default)
    {
        symbol = symbol.Trim().ToUpperInvariant();
        string productType, gran;
        int needBars;
        List<Candle> current;

        var nowUtc = _utcNow();
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            productType = _cfg.ProductType;
            gran = _cfg.BarInterval;
            needBars = RequiredWarmupBarsForSymbolUnsafe(symbol);
            current = _bars.TryGetValue(symbol, out var existing) ? [.. existing] : [];
            if (_warmupExhaustedUntilUtc.TryGetValue(symbol, out var untilUtc) && nowUtc < untilUtc && current.Count < needBars)
            {
                return false;
            }
        }
        finally
        {
            _gate.Release();
        }

        var maxCache = needBars + 400;
        if (current.Count >= needBars) return true;

        var nowMs = new DateTimeOffset(nowUtc).ToUnixTimeMilliseconds();
        if (current.Count == 0)
        {
            var latest = await _client.GetCandlesAsync(symbol, productType, gran, 200, 0, nowMs, ct).ConfigureAwait(false);
            current = MergeDedupeCandles(current, latest, gran, nowUtc, maxCache);
        }

        var endTime = current.Count > 0 ? current[0].Ts : nowMs;
        var exhausted = false;
        for (var page = 0; page < 45 && current.Count < needBars && endTime > 0 && !ct.IsCancellationRequested; page++)
        {
            var batch = await _client.GetHistoryCandlesAsync(symbol, productType, gran, 200, endTime, ct).ConfigureAwait(false);
            if (batch.Count == 0)
            {
                exhausted = true;
                break;
            }

            var prevCount = current.Count;
            current = MergeDedupeCandles(current, batch, gran, nowUtc, maxCache);
            var earliest = batch.Min(b => b.Ts);
            if (earliest >= endTime || current.Count == prevCount)
            {
                exhausted = true;
                break;
            }
            endTime = earliest;

            // Update telemetry incrementally so UI displays live warmup progress bar
            await _gate.WaitAsync(ct).ConfigureAwait(false);
            try
            {
                _bars[symbol] = current;
                PrepareSymbolUnsafe(symbol);
                RebuildSnapshotUnsafe();
            }
            finally
            {
                _gate.Release();
            }

            if (_client.CurrentCredentials.NormalizedBaseUrl.Contains("bitget.com", StringComparison.OrdinalIgnoreCase))
            {
                await Task.Delay(50, ct).ConfigureAwait(false);
            }
        }

        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            _bars[symbol] = current;
            var st = _state.GetOrCreateSymbol(symbol);
            if (st.LastBarTs == 0 && current.Count > 0)
            {
                var lastClosedAt = NextBarOpenTs(current[^1].Ts, gran);
                if (nowMs - lastClosedAt > (_cfg.PollSeconds + 30L) * 1000L)
                {
                    st.LastBarTs = current[^1].Ts;
                }
            }
            PrepareSymbolUnsafe(symbol);
            if (exhausted && current.Count < needBars)
            {
                _warmupExhaustedUntilUtc[symbol] = nowUtc.AddMinutes(10);
                AddLogUnsafe("WARN", $"{symbol} 历史 K 线已到底（{current.Count}/{needBars}），10 分钟后再试");
            }
            else
            {
                _warmupExhaustedUntilUtc.Remove(symbol);
                AddLogUnsafe("INFO", $"{symbol} 回补就绪: {current.Count}/{needBars} 根 ({gran})");
            }
            RebuildSnapshotUnsafe();
        }
        finally
        {
            _gate.Release();
        }

        return current.Count >= needBars;
    }

    public async Task FastTickAsync(CancellationToken ct = default)
    {
        List<string> syms;
        string productType;
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (DateTime.UtcNow < _rateLimitedUntilUtc) return;
            var symSet = new HashSet<string>(_cfg.Symbols.Select(s => s.Symbol), StringComparer.OrdinalIgnoreCase);
            foreach (var st in _state.Symbols.Values.Where(s => s.Position is not null))
            {
                symSet.Add(st.Symbol);
            }
            syms = symSet.ToList();
            productType = _cfg.ProductType;
        }
        finally
        {
            _gate.Release();
        }

        var fetched = new Dictionary<string, TickerInfo>(StringComparer.OrdinalIgnoreCase);
        foreach (var sym in syms)
        {
            try
            {
                fetched[sym] = await _client.GetTickerAsync(sym, productType, ct).ConfigureAwait(false);
            }
            catch (BitgetException ex) when (ex.IsRateLimit)
            {
                await NoteRateLimitAsync().ConfigureAwait(false);
                return;
            }
            catch
            {
                // transient ticker miss; retain previous price
            }
        }

        var pendingCloses = new List<(string Symbol, string Reason, double Price)>();
        var pendingLimitFills = new List<DryLimitOrder>();

        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            foreach (var (sym, t) in fetched)
            {
                _tickers[sym] = t;
                PrepareSymbolUnsafe(sym);
            }

            // Simulate dry-run limit order triggers & real-time software stops
            var isDry = IsDryModeUnsafe();
            foreach (var sym in syms)
            {
                var st = _state.GetOrCreateSymbol(sym);
                var mark = MarkPriceUnsafe(sym);
                if (mark <= 0) continue;

                if (isDry && st.Position is null)
                {
                    var hit = _state.DryLimitOrders.FirstOrDefault(o =>
                        string.Equals(o.Symbol, sym, StringComparison.OrdinalIgnoreCase) &&
                        ((string.Equals(o.Side, "long", StringComparison.OrdinalIgnoreCase) && mark <= o.Price) ||
                         (string.Equals(o.Side, "short", StringComparison.OrdinalIgnoreCase) && mark >= o.Price)));
                    if (hit is not null) pendingLimitFills.Add(hit);
                }

                if (st.Position is not null)
                {
                    UpdatePositionPeakUnsafe(st.Position, null, mark);
                    if (IsEngineStopManagedUnsafe(st.Position))
                    {
                        if (StopTriggeredUnsafe(st.Position, null, mark, isNewBar: false))
                        {
                            var exitPx = isDry
                                ? (st.Position.SideEnum == PositionSide.Long ? Math.Min(mark, st.Position.Stop) : Math.Max(mark, st.Position.Stop))
                                : mark;
                            pendingCloses.Add((sym, "stop", exitPx));
                        }
                        else if (TpTriggeredUnsafe(st.Position, mark))
                        {
                            pendingCloses.Add((sym, "tp", mark));
                        }
                    }
                }
            }

            foreach (var fill in pendingLimitFills)
            {
                FillDryLimitUnsafe(fill);
            }

            foreach (var (sym, reason, px) in pendingCloses)
            {
                if (IsDryModeUnsafe())
                {
                    CloseDryPositionUnsafe(sym, 1.0, reason, px);
                }
                else
                {
                    await CloseLivePositionLockedAsync(sym, 1.0, reason, px, ct).ConfigureAwait(false);
                }
            }

            if (pendingLimitFills.Count > 0 || pendingCloses.Count > 0)
            {
                _state.SaveAtomic(_statePath);
            }

            RebuildSnapshotUnsafe();
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task PollCycleAsync(CancellationToken ct = default)
    {
        List<SymbolToggle> syms;
        List<string> extraPosSyms;
        string productType, marginCoin, gran;
        bool isLiveActive;
        int needBars;

        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (_utcNow() < _rateLimitedUntilUtc) return;
            syms = _cfg.Symbols.ToList();
            var cfgSet = new HashSet<string>(syms.Select(s => s.Symbol), StringComparer.OrdinalIgnoreCase);
            extraPosSyms = _state.Symbols.Values
                .Where(s => s.Position is not null && !cfgSet.Contains(s.Symbol))
                .Select(s => s.Symbol)
                .ToList();
            productType = _cfg.ProductType;
            marginCoin = _cfg.MarginCoin;
            gran = _cfg.BarInterval;
            needBars = MaxRequiredWarmupBarsUnsafe();
            isLiveActive = string.Equals(_cfg.TradingMode, "live", StringComparison.OrdinalIgnoreCase) && _client.IsConfigured;
        }
        finally
        {
            _gate.Release();
        }

        // Fetch public closed bars & missing rules outside lock
        var nowUtc = _utcNow();
        var nowMs = new DateTimeOffset(nowUtc).ToUnixTimeMilliseconds();
        var maxCache = needBars + 400;

        var fetchedCandles = new Dictionary<string, List<Candle>>(StringComparer.OrdinalIgnoreCase);
        var fetchedTickers = new Dictionary<string, TickerInfo>(StringComparer.OrdinalIgnoreCase);
        var fetchedRules = new Dictionary<string, SymbolRule>(StringComparer.OrdinalIgnoreCase);

        foreach (var s in syms)
        {
            if (!_rules.ContainsKey(s.Symbol))
            {
                try { fetchedRules[s.Symbol] = await _client.GetSymbolRuleAsync(s.Symbol, productType, ct).ConfigureAwait(false); }
                catch { }
            }
            try
            {
                fetchedCandles[s.Symbol] = await _client.GetCandlesAsync(s.Symbol, productType, gran, 120, 0, nowMs, ct).ConfigureAwait(false);
            }
            catch (BitgetException ex) when (ex.IsRateLimit)
            {
                await NoteRateLimitAsync().ConfigureAwait(false);
                return;
            }
            catch (Exception ex)
            {
                await RecordErrorAsync($"拉取 {s.Symbol} K 线失败: {ex.Message}").ConfigureAwait(false);
            }
            try
            {
                fetchedTickers[s.Symbol] = await _client.GetTickerAsync(s.Symbol, productType, ct).ConfigureAwait(false);
            }
            catch { }
        }
        foreach (var extraSym in extraPosSyms)
        {
            try
            {
                fetchedTickers[extraSym] = await _client.GetTickerAsync(extraSym, productType, ct).ConfigureAwait(false);
            }
            catch { }
        }

        AccountInfo? liveAccount = null;
        List<ExchangePosition>? livePositions = null;
        List<PendingOrder>? livePendingOrders = null;
        List<PlanOrder>? livePlanOrders = null;

        if (isLiveActive && syms.Count > 0)
        {
            try
            {
                var acctSym = PickAccountQuerySymbol(syms.Select(s => s.Symbol));
                liveAccount = await _client.GetAccountAsync(acctSym, productType, marginCoin, ct).ConfigureAwait(false);
                livePositions = await _client.GetAllPositionsAsync(productType, marginCoin, ct).ConfigureAwait(false);
                livePendingOrders = await _client.GetPendingOrdersAsync(productType, null, ct).ConfigureAwait(false);
                livePlanOrders = await _client.GetPendingPlanOrdersAsync(null, productType, "profit_loss", ct).ConfigureAwait(false);
            }
            catch (BitgetException ex) when (ex.IsRateLimit)
            {
                await NoteRateLimitAsync().ConfigureAwait(false);
                return;
            }
            catch (Exception ex)
            {
                await RecordErrorAsync($"Bitget 账户同步异常: {ex.Message}").ConfigureAwait(false);
            }
        }

        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            _lastError = string.Empty;
            foreach (var (sym, rule) in fetchedRules) _rules[sym] = rule;
            foreach (var (sym, t) in fetchedTickers) _tickers[sym] = t;
            foreach (var (sym, batch) in fetchedCandles)
            {
                var existing = _bars.TryGetValue(sym, out var cur) ? cur : [];
                _bars[sym] = MergeDedupeCandles(existing, batch, gran, nowUtc, maxCache);
                PrepareSymbolUnsafe(sym);
            }

            if (liveAccount is not null)
            {
                _lastAccount = liveAccount;
                if (!string.IsNullOrWhiteSpace(liveAccount.PosMode))
                {
                    _posMode = liveAccount.PosMode.Trim().ToLowerInvariant();
                }
            }
            if (livePendingOrders is not null)
            {
                _pendingOrders.Clear();
                _pendingOrders.AddRange(livePendingOrders);
            }
            if (livePlanOrders is not null)
            {
                _planOrders.Clear();
                _planOrders.AddRange(livePlanOrders);
            }
            if (isLiveActive && livePositions is not null)
            {
                await SyncLivePositionsLockedAsync(livePositions, livePlanOrders ?? [], ct).ConfigureAwait(false);
            }

            var equity = CurrentEquityUnsafe();
            var halted = UpdateRiskBreakersUnsafe(equity, nowUtc);
            var barMs = PreparedLssb.ParseBarIntervalMs(gran);
            RefreshTimestampCooldownsUnsafe(nowMs, barMs);

            foreach (var toggle in syms)
            {
                var sym = toggle.Symbol;
                if (!_bars.TryGetValue(sym, out var bars) || bars.Count < 30) continue;
                var curr = bars[^1];
                var st = _state.GetOrCreateSymbol(sym);
                var isNewBar = st.LastBarTs == 0 || curr.Ts > st.LastBarTs;
                var mark = MarkPriceUnsafe(sym);
                if (mark <= 0) mark = curr.Close;

                if (isNewBar && st.CooldownBars > 0 && st.CooldownUntilMs <= 0) st.CooldownBars--;

                if (isNewBar)
                {
                    st.Pending = null;
                }
                else if (st.Pending is not null && st.Position is null && st.CooldownBars == 0 && toggle.Enabled && !halted)
                {
                    var pendSig = st.Pending.ToSignal();
                    var okOpen = await ExecuteSignalOpenLockedAsync(sym, pendSig, mark, equity, st.Pending.BarTs, st.Pending.ClientOid, ct).ConfigureAwait(false);
                    if (!okOpen.RetryNeeded) st.Pending = null;
                }

                // Manage open position
                if (st.Position is not null)
                {
                    var posMaxHold = MaxHoldBarsForPositionUnsafe(st.Position, toggle.EngineRole);
                    var posCooldown = CooldownBarsForPositionUnsafe(st.Position, toggle.EngineRole);
                    var closed = await ManageOpenPositionLockedAsync(st, curr, mark, isNewBar, posMaxHold, ct).ConfigureAwait(false);
                    if (closed) ApplyCooldownUnsafe(st, posCooldown, nowMs, barMs);
                }

                // Evaluate auto signal on fresh closed bar when flat & enabled
                if (st.Position is null && isNewBar && st.CooldownBars == 0 && toggle.Enabled && !halted &&
                    (!string.Equals(_cfg.TradingMode, "live", StringComparison.OrdinalIgnoreCase) || _client.IsConfigured))
                {
                    if (_prepared.TryGetValue(sym, out var prep))
                    {
                        var closedAt = NextBarOpenTs(curr.Ts, gran);
                        var isFresh = (nowMs - closedAt) <= (_cfg.PollSeconds + 30L) * 1000L;
                        var sig = prep.EvalAtOpen(bars.Count - 1, mark);
                        if (!RoleAllowsSignalSide(toggle.EngineRole, sig.Side))
                        {
                            sig = sig with { Side = PositionSide.Flat, Reason = "role_direction_filtered" };
                        }
                        if (sig.Side != PositionSide.Flat)
                        {
                            if (!isFresh)
                            {
                                AddLogUnsafe("WARN", $"{sym} 信号 {sig.Mode} 跳过：K 线收盘距今超时");
                            }
                            else
                            {
                                var nextBarTs = NextBarOpenTs(curr.Ts, gran);
                                var oid = BuildOpenClientOid(sym, sig.Side, nextBarTs);
                                var res = await ExecuteSignalOpenLockedAsync(sym, sig, mark, equity, nextBarTs, oid, ct).ConfigureAwait(false);
                                if (res.RetryNeeded)
                                {
                                    st.Pending = new PendingSignalState
                                    {
                                        Side = sig.Side.ToApiString(),
                                        Mode = sig.Mode,
                                        Atr1H = sig.Atr1H,
                                        StopAtrMult = sig.StopAtrMult,
                                        MinStopPct = sig.MinStopPct,
                                        MaxStopPct = sig.MaxStopPct,
                                        ClientOid = oid,
                                        BarTs = nextBarTs
                                    };
                                }
                            }
                        }
                    }
                }

                if (isNewBar)
                {
                    if (st.Position is not null && NextBarOpenTs(curr.Ts, gran) > st.Position.EntryBarTs)
                    {
                        st.Position.BarsSinceEntry++;
                    }
                    st.LastBarTs = curr.Ts;
                }
            }

            if (isLiveActive && (_utcNow() - _lastProtectCheckUtc) >= TimeSpan.FromSeconds(25))
            {
                await VerifyAllProtectiveStopsLockedAsync(ct).ConfigureAwait(false);
                _lastProtectCheckUtc = _utcNow();
            }

            _state.SaveAtomic(_statePath);
            RebuildSnapshotUnsafe();
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task EnsureSymbolTickerAsync(string? rawSymbol, CancellationToken ct)
    {
        var sym = rawSymbol?.Trim().ToUpperInvariant() ?? string.Empty;
        if (string.IsNullOrEmpty(sym)) return;
        string productType;
        bool needTicker, needRule;
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            needTicker = !_tickers.ContainsKey(sym);
            needRule = !_rules.ContainsKey(sym);
            productType = _cfg.ProductType;
        }
        finally
        {
            _gate.Release();
        }
        if (!needTicker && !needRule) return;

        TickerInfo? t = null;
        SymbolRule? r = null;
        if (needTicker) { try { t = await _client.GetTickerAsync(sym, productType, ct).ConfigureAwait(false); } catch { } }
        if (needRule) { try { r = await _client.GetSymbolRuleAsync(sym, productType, ct).ConfigureAwait(false); } catch { } }

        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (t is not null && t.LastPrice > 0) _tickers[sym] = t;
            if (r is not null) _rules[sym] = r;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<OrderPreviewResult> PreviewManualOrderAsync(ManualOrderRequest req, CancellationToken ct = default)
    {
        await EnsureSymbolTickerAsync(req.Symbol, ct).ConfigureAwait(false);
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            return ComputeOrderPlanUnsafe(req);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<OrderPreviewResult> ManualOpenAsync(ManualOrderRequest req, CancellationToken ct = default)
    {
        await EnsureSymbolTickerAsync(req.Symbol, ct).ConfigureAwait(false);
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var plan = ComputeOrderPlanUnsafe(req);
            if (!plan.Ok) return plan;

            var sym = plan.Symbol;
            var side = PositionSideExtensions.ParseSide(plan.Side);
            var st = _state.GetOrCreateSymbol(sym);

            if (st.Position is not null && st.Position.SideEnum != side)
            {
                return RejectPreview(plan, $"{sym} 当前持仓为 {st.Position.Side}，请先平仓或点击「反手」后再开反向仓");
            }

            var oid = $"PAM-{OidSymbol(sym)}-{SideTag(side)}-{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}";
            var rule = GetRuleOrDefaultUnsafe(sym);
            var isDry = IsDryModeUnsafe();
            var attachStop = req.AutoManage || req.StopLoss is > 0;

            if (plan.OrderType == "limit")
            {
                if (isDry)
                {
                    _state.DryLimitOrders.Add(new DryLimitOrder
                    {
                        OrderId = oid,
                        Symbol = sym,
                        Side = plan.Side,
                        Price = plan.EntryPrice,
                        Qty = plan.Qty,
                        Stop = attachStop ? plan.StopLoss : 0,
                        Tp = plan.TakeProfit,
                        AutoManage = req.AutoManage,
                        CreatedAtUtc = DateTime.UtcNow.ToString("O")
                    });
                    AddLogUnsafe("INFO", $"[模拟盘] 挂限价单 {sym} {plan.Side} price={plan.EntryPrice:G6} qty={plan.FormattedQty}");
                }
                else
                {
                    await EnsureLeverageLiveLockedAsync(sym, ct).ConfigureAwait(false);
                    var (apiSide, tradeSide, _) = ResolveOrderSides(side, closing: false);
                    var slStr = _cfg.ExchangeStopLoss && attachStop && plan.StopLoss > 0 ? rule.FormatPrice(plan.StopLoss) : string.Empty;
                    var res = await _client.PlaceOrderAsync(new BitgetOrderRequest
                    {
                        Symbol = sym,
                        ProductType = _cfg.ProductType,
                        MarginCoin = _cfg.MarginCoin,
                        MarginMode = _cfg.MarginMode,
                        Side = apiSide,
                        TradeSide = tradeSide,
                        OrderType = "limit",
                        Size = plan.FormattedQty,
                        Price = rule.FormatPrice(plan.EntryPrice),
                        ClientOid = oid,
                        PresetStopLossPrice = slStr,
                        PresetTakeProfitPrice = plan.TakeProfit > 0 ? rule.FormatPrice(plan.TakeProfit) : string.Empty
                    }, ct).ConfigureAwait(false);
                    AddLogUnsafe("INFO", $"[实盘] 提交限价单 {sym} {plan.Side} price={plan.EntryPrice:G6} qty={plan.FormattedQty} oid={res.OrderId}");
                }
                _state.SaveAtomic(_statePath);
                RebuildSnapshotUnsafe();
                return plan;
            }

            // Market open
            if (isDry)
            {
                var fee = plan.Qty * plan.EntryPrice * _cfg.FeeRate;
                _state.DryCash -= fee;
                MergeOrCreatePositionUnsafe(st, side, plan.Qty, plan.EntryPrice, attachStop ? plan.StopLoss : 0, plan.TakeProfit, "manual_market", fee, req.AutoManage, manualOrigin: true, barTs: st.LastBarTs);
                AppendJournalUnsafe(new TradeJournalEntry(DateTime.UtcNow.ToString("O"), sym, "open", plan.Side, "manual_market", plan.Qty, plan.EntryPrice, 0, -fee, "manual_open", true));
                AddLogUnsafe("INFO", $"[模拟盘] 手动市价开仓 {sym} {plan.Side} px={plan.EntryPrice:G6} qty={plan.FormattedQty} notional={plan.NotionalUsdt:F2}U");
            }
            else
            {
                if (!_client.IsConfigured) return RejectPreview(plan, "实盘模式未配置 Bitget API 密钥，无法真实下单");
                await EnsureLeverageLiveLockedAsync(sym, ct).ConfigureAwait(false);
                var (apiSide, tradeSide, _) = ResolveOrderSides(side, closing: false);
                var slStr = _cfg.ExchangeStopLoss && attachStop && plan.StopLoss > 0 ? rule.FormatPrice(plan.StopLoss) : string.Empty;
                var tpStr = plan.TakeProfit > 0 ? rule.FormatPrice(plan.TakeProfit) : string.Empty;

                var res = await _client.PlaceOrderAsync(new BitgetOrderRequest
                {
                    Symbol = sym,
                    ProductType = _cfg.ProductType,
                    MarginCoin = _cfg.MarginCoin,
                    MarginMode = _cfg.MarginMode,
                    Side = apiSide,
                    TradeSide = tradeSide,
                    OrderType = "market",
                    Size = plan.FormattedQty,
                    ClientOid = oid,
                    PresetStopLossPrice = slStr,
                    PresetTakeProfitPrice = tpStr
                }, ct).ConfigureAwait(false);

                var fee = plan.Qty * plan.EntryPrice * _cfg.FeeRate;
                var storedStop = !string.IsNullOrEmpty(slStr) || req.AutoManage ? plan.StopLoss : 0;
                MergeOrCreatePositionUnsafe(st, side, plan.Qty, plan.EntryPrice, storedStop, plan.TakeProfit, "manual_market", fee, req.AutoManage, manualOrigin: true, barTs: st.LastBarTs);
                if (st.Position is not null && !string.IsNullOrEmpty(slStr)) st.Position.ProtectiveStopVerified = true;
                AppendJournalUnsafe(new TradeJournalEntry(DateTime.UtcNow.ToString("O"), sym, "open", plan.Side, "manual_market", plan.Qty, plan.EntryPrice, 0, 0, "manual_open", false));
                AddLogUnsafe("INFO", $"[实盘] 手动市价开仓 {sym} {plan.Side} px={plan.EntryPrice:G6} qty={plan.FormattedQty} order={res.OrderId}");
            }

            _state.SaveAtomic(_statePath);
            RebuildSnapshotUnsafe();
            return plan;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<(bool Ok, string Message)> ManualCloseAsync(string symbol, double ratio = 1.0, string reason = "manual_close", CancellationToken ct = default)
    {
        symbol = symbol.Trim().ToUpperInvariant();
        if (ratio <= 0 || ratio > 1.0) ratio = 1.0;

        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var st = _state.GetOrCreateSymbol(symbol);
            if (st.Position is null) return (false, $"{symbol} 当前无持仓");
            var px = MarkPriceUnsafe(symbol);
            if (px <= 0) px = st.Position.Entry;

            if (IsDryModeUnsafe())
            {
                CloseDryPositionUnsafe(symbol, ratio, reason, px);
            }
            else
            {
                await CloseLivePositionLockedAsync(symbol, ratio, reason, px, ct).ConfigureAwait(false);
            }

            _state.SaveAtomic(_statePath);
            RebuildSnapshotUnsafe();
            return (true, $"{symbol} 平仓 {(ratio * 100):F0}% 已提交");
        }
        catch (Exception ex)
        {
            return (false, $"平仓失败: {ex.Message}");
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<(bool Ok, string Message, OrderPreviewResult? Opened)> ManualReverseAsync(string symbol, double? riskPct = null, CancellationToken ct = default)
    {
        symbol = symbol.Trim().ToUpperInvariant();
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var st = _state.GetOrCreateSymbol(symbol);
            if (st.Position is null) return (false, $"{symbol} 当前无持仓可反手", null);
            var targetSide = st.Position.SideEnum == PositionSide.Long ? "short" : "long";
            var autoManage = st.Position.AutoManage;
            var px = MarkPriceUnsafe(symbol);
            if (px <= 0) px = st.Position.Entry;

            if (IsDryModeUnsafe())
            {
                CloseDryPositionUnsafe(symbol, 1.0, "manual_reverse", px);
            }
            else
            {
                await CloseLivePositionLockedAsync(symbol, 1.0, "manual_reverse", px, ct).ConfigureAwait(false);
            }

            var openReq = new ManualOrderRequest
            {
                Symbol = symbol,
                Side = targetSide,
                OrderType = "market",
                SizingMode = "risk_pct",
                SizingValue = riskPct ?? _cfg.RiskPct,
                AutoStructStop = true,
                AutoManage = autoManage
            };
            var plan = ComputeOrderPlanUnsafe(openReq);
            if (!plan.Ok)
            {
                _state.SaveAtomic(_statePath);
                RebuildSnapshotUnsafe();
                return (false, $"已平旧仓，但反向开仓校验未通过: {plan.Error}", plan);
            }

            var rule = GetRuleOrDefaultUnsafe(symbol);
            var revSide = PositionSideExtensions.ParseSide(targetSide);
            var loggedStop = autoManage ? plan.StopLoss : 0;
            if (IsDryModeUnsafe())
            {
                var fee = plan.Qty * plan.EntryPrice * _cfg.FeeRate;
                _state.DryCash -= fee;
                MergeOrCreatePositionUnsafe(st, revSide, plan.Qty, plan.EntryPrice, loggedStop, plan.TakeProfit, "manual_reverse", fee, autoManage, manualOrigin: true, barTs: st.LastBarTs);
                AppendJournalUnsafe(new TradeJournalEntry(DateTime.UtcNow.ToString("O"), symbol, "reverse", targetSide, "manual_reverse", plan.Qty, plan.EntryPrice, 0, -fee, "manual_reverse", true));
            }
            else
            {
                await EnsureLeverageLiveLockedAsync(symbol, ct).ConfigureAwait(false);
                var (apiSide, tradeSide, _) = ResolveOrderSides(revSide, closing: false);
                var oid = $"PAR-{OidSymbol(symbol)}-{SideTag(revSide)}-{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}";
                var slStr = _cfg.ExchangeStopLoss && autoManage && plan.StopLoss > 0 ? rule.FormatPrice(plan.StopLoss) : string.Empty;
                await _client.PlaceOrderAsync(new BitgetOrderRequest
                {
                    Symbol = symbol,
                    ProductType = _cfg.ProductType,
                    MarginCoin = _cfg.MarginCoin,
                    MarginMode = _cfg.MarginMode,
                    Side = apiSide,
                    TradeSide = tradeSide,
                    OrderType = "market",
                    Size = plan.FormattedQty,
                    ClientOid = oid,
                    PresetStopLossPrice = slStr
                }, ct).ConfigureAwait(false);
                loggedStop = !string.IsNullOrEmpty(slStr) || autoManage ? plan.StopLoss : 0;
                MergeOrCreatePositionUnsafe(st, revSide, plan.Qty, plan.EntryPrice, loggedStop, plan.TakeProfit, "manual_reverse", plan.Qty * plan.EntryPrice * _cfg.FeeRate, autoManage, manualOrigin: true, barTs: st.LastBarTs);
                if (st.Position is not null && !string.IsNullOrEmpty(slStr)) st.Position.ProtectiveStopVerified = true;
                AppendJournalUnsafe(new TradeJournalEntry(DateTime.UtcNow.ToString("O"), symbol, "reverse", targetSide, "manual_reverse", plan.Qty, plan.EntryPrice, 0, 0, "manual_reverse", false));
            }

            AddLogUnsafe("INFO", $"反手完成 {symbol} -> {targetSide} qty={plan.FormattedQty} stop={loggedStop:G6}");
            _state.SaveAtomic(_statePath);
            RebuildSnapshotUnsafe();
            return (true, $"{symbol} 反手开 {targetSide} 成功", plan);
        }
        catch (Exception ex)
        {
            return (false, $"反手异常: {ex.Message}", null);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<(bool Ok, string Message)> UpdatePositionTpslAsync(string symbol, double? stopLoss, double? takeProfit, bool moveToBreakeven, CancellationToken ct = default)
    {
        symbol = symbol.Trim().ToUpperInvariant();
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var st = _state.GetOrCreateSymbol(symbol);
            var p = st.Position;
            if (p is null) return (false, $"{symbol} 当前无持仓");

            var mark = MarkPriceUnsafe(symbol);
            if (mark <= 0) mark = p.Entry;

            var targetStop = stopLoss ?? p.Stop;
            if (moveToBreakeven)
            {
                const double feeBuffer = 0.0015; // covers round-trip taker fee + slippage
                targetStop = p.SideEnum == PositionSide.Long ? p.Entry * (1.0 + feeBuffer) : p.Entry * (1.0 - feeBuffer);
                var inProfit = p.SideEnum == PositionSide.Long ? mark > targetStop : mark < targetStop;
                if (!inProfit)
                {
                    return (false, $"当前标记价 {mark:G6} 尚未超越保本覆盖价 {targetStop:G6}，暂不可移至保本止损");
                }
            }

            if (targetStop > 0)
            {
                if (p.SideEnum == PositionSide.Long && targetStop >= mark)
                    return (false, $"多单止损价 {targetStop:G6} 必须低于当前标记价 {mark:G6}");
                if (p.SideEnum == PositionSide.Short && targetStop <= mark)
                    return (false, $"空单止损价 {targetStop:G6} 必须高于当前标记价 {mark:G6}");
            }

            var targetTp = takeProfit ?? p.Tp;
            if (targetTp > 0)
            {
                if (p.SideEnum == PositionSide.Long && targetTp <= mark)
                    return (false, $"多单止盈价 {targetTp:G6} 必须高于当前标记价 {mark:G6}");
                if (p.SideEnum == PositionSide.Short && targetTp >= mark)
                    return (false, $"空单止盈价 {targetTp:G6} 必须低于当前标记价 {mark:G6}");
            }

            if (!IsDryModeUnsafe())
            {
                var rule = GetRuleOrDefaultUnsafe(symbol);
                var holdSide = HoldSideForPos(p.SideEnum);
                var allPlans = await _client.GetPendingPlanOrdersAsync(null, _cfg.ProductType, "profit_loss", ct).ConfigureAwait(false);
                var existingPlans = allPlans.Where(o => string.Equals(o.Symbol, symbol, StringComparison.OrdinalIgnoreCase)).ToList();

                if (targetStop > 0)
                {
                    var oid = $"PASL-{OidSymbol(symbol)}-{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}";
                    var res = await _client.PlacePosTpslAsync(symbol, _cfg.ProductType, _cfg.MarginCoin, _cfg.MarginMode, "pos_loss", holdSide, rule.FormatPrice(targetStop), oid, ct).ConfigureAwait(false);
                    foreach (var o in existingPlans.Where(o => o.IsLossStop && o.OrderId != res.OrderId && PlanMatchesPosSide(o, p.SideEnum)))
                    {
                        try { await _client.CancelPlanOrderAsync(symbol, _cfg.ProductType, o.PlanType, o.OrderId, ct).ConfigureAwait(false); }
                        catch { }
                    }
                    p.ProtectiveStopVerified = true;
                }

                if (takeProfit.HasValue)
                {
                    string? newTpId = null;
                    if (targetTp > 0)
                    {
                        var oid = $"PATP-{OidSymbol(symbol)}-{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}";
                        var res = await _client.PlacePosTpslAsync(symbol, _cfg.ProductType, _cfg.MarginCoin, _cfg.MarginMode, "pos_profit", holdSide, rule.FormatPrice(targetTp), oid, ct).ConfigureAwait(false);
                        newTpId = res.OrderId;
                    }
                    foreach (var o in existingPlans.Where(o => o.IsProfitTp && o.OrderId != newTpId && PlanMatchesPosSide(o, p.SideEnum)))
                    {
                        try { await _client.CancelPlanOrderAsync(symbol, _cfg.ProductType, o.PlanType, o.OrderId, ct).ConfigureAwait(false); }
                        catch { }
                    }
                }
            }

            p.Stop = targetStop;
            p.Tp = targetTp;
            AppendJournalUnsafe(new TradeJournalEntry(DateTime.UtcNow.ToString("O"), symbol, "tpsl", p.Side, p.Mode, p.Size, p.Entry, targetStop, 0, moveToBreakeven ? "move_breakeven" : "manual_tpsl", IsDryModeUnsafe()));
            AddLogUnsafe("INFO", $"调整止盈止损 {symbol} SL={targetStop:G6} TP={(targetTp > 0 ? targetTp.ToString("G6", CultureInfo.InvariantCulture) : "未设")}");
            _state.SaveAtomic(_statePath);
            RebuildSnapshotUnsafe();
            return (true, $"{symbol} 止盈止损已更新");
        }
        catch (Exception ex)
        {
            return (false, $"更新 SL/TP 失败: {ex.Message}");
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<(bool Ok, string Message)> SetPositionAutoManageAsync(string symbol, bool autoManage, CancellationToken ct = default)
    {
        symbol = symbol.Trim().ToUpperInvariant();
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var st = _state.GetOrCreateSymbol(symbol);
            if (st.Position is null) return (false, $"{symbol} 当前无持仓");
            st.Position.AutoManage = autoManage;
            AddLogUnsafe("INFO", $"{symbol} 持仓自动托管已切换为: {(autoManage ? "LSSB 通道自动出场" : "纯手动持仓（不接管止损/不自动平仓）")}");
            _state.SaveAtomic(_statePath);
            RebuildSnapshotUnsafe();
            return (true, "已更新托管模式");
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<(bool Ok, string Message)> CancelPendingOrderAsync(string symbol, string orderId, string? planType = null, CancellationToken ct = default)
    {
        symbol = symbol.Trim().ToUpperInvariant();
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (IsDryModeUnsafe())
            {
                var removed = _state.DryLimitOrders.RemoveAll(x => x.OrderId == orderId);
                if (removed == 0) return (false, "模拟挂单不存在");
            }
            else if (!string.IsNullOrWhiteSpace(planType))
            {
                await _client.CancelPlanOrderAsync(symbol, _cfg.ProductType, planType, orderId, ct).ConfigureAwait(false);
                _planOrders.RemoveAll(o => o.OrderId == orderId);
            }
            else
            {
                await _client.CancelOrderAsync(symbol, _cfg.ProductType, orderId, ct).ConfigureAwait(false);
                _pendingOrders.RemoveAll(o => o.OrderId == orderId);
            }

            AddLogUnsafe("INFO", $"已撤销挂单 {symbol} order={orderId} {(string.IsNullOrEmpty(planType) ? "" : $"planType={planType}")}");
            _state.SaveAtomic(_statePath);
            RebuildSnapshotUnsafe();
            return (true, "撤单成功");
        }
        catch (Exception ex)
        {
            return (false, $"撤单失败: {ex.Message}");
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<(bool Ok, string Message)> TriggerKillSwitchAsync(bool closeAll, CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            _state.SetHalt("manual_kill_switch", 0);
            if (IsDryModeUnsafe())
            {
                _state.DryLimitOrders.Clear();
                if (closeAll)
                {
                    foreach (var st in _state.Symbols.Values.Where(s => s.Position is not null).ToList())
                    {
                        var px = MarkPriceUnsafe(st.Symbol);
                        CloseDryPositionUnsafe(st.Symbol, 1.0, "kill_switch", px > 0 ? px : st.Position!.Entry);
                    }
                }
            }
            else if (_client.IsConfigured)
            {
                var pend = await _client.GetPendingOrdersAsync(_cfg.ProductType, null, ct).ConfigureAwait(false);
                foreach (var o in pend)
                {
                    try { await _client.CancelOrderAsync(o.Symbol, _cfg.ProductType, o.OrderId, ct).ConfigureAwait(false); }
                    catch { }
                }
                _pendingOrders.Clear();
                if (closeAll)
                {
                    foreach (var st in _state.Symbols.Values.Where(s => s.Position is not null).ToList())
                    {
                        var px = MarkPriceUnsafe(st.Symbol);
                        await CloseLivePositionLockedAsync(st.Symbol, 1.0, "kill_switch", px > 0 ? px : st.Position!.Entry, ct).ConfigureAwait(false);
                    }
                }
            }

            AddLogUnsafe("WARN", $"紧急熔断已激活 (closeAll={closeAll})：所有自动/手动新开仓已锁定");
            _state.SaveAtomic(_statePath);
            RebuildSnapshotUnsafe();
            return (true, closeAll ? "已执行全平、撤单并进入熔断停机状态" : "已立即暂停所有新开仓（保留现有持仓）");
        }
        catch (Exception ex)
        {
            return (false, $"紧急全平部分异常: {ex.Message}");
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<(bool Ok, string Message)> ResetBreakersAsync(bool rebaselinePeak, CancellationToken ct = default)
    {
        if (rebaselinePeak && _client.IsConfigured)
        {
            List<string> syms;
            string productType, marginCoin;
            bool isLive;
            await _gate.WaitAsync(ct).ConfigureAwait(false);
            try
            {
                syms = _cfg.Symbols.Select(s => s.Symbol).ToList();
                productType = _cfg.ProductType;
                marginCoin = _cfg.MarginCoin;
                isLive = !IsDryModeUnsafe();
            }
            finally
            {
                _gate.Release();
            }

            if (isLive && syms.Count > 0)
            {
                try
                {
                    var acc = await _client.GetAccountAsync(PickAccountQuerySymbol(syms), productType, marginCoin, ct).ConfigureAwait(false);
                    await _gate.WaitAsync(ct).ConfigureAwait(false);
                    try { _lastAccount = acc; }
                    finally { _gate.Release(); }
                }
                catch { }
            }
        }

        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var eq = CurrentEquityUnsafe();
            _state.ClearHalt();
            if (rebaselinePeak && eq > 0)
            {
                _state.EquityPeak = eq;
                _state.DayStartEquity = eq;
                _state.DayYmd = DateTime.UtcNow.ToString("yyyy-MM-dd");
                _state.ClearLeaderThrottle();
            }
            AddLogUnsafe("WARN", $"风控熔断已解除 (rebaselinePeak={rebaselinePeak}, equity={eq:F2})");
            _state.SaveAtomic(_statePath);
            RebuildSnapshotUnsafe();
            return (true, rebaselinePeak ? $"已解除熔断并将高水位/日基准重置为 {eq:F2} USDT" : "已解除风控熔断");
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task SetSymbolEnabledAsync(string symbol, bool enabled, CancellationToken ct = default)
    {
        symbol = symbol.Trim().ToUpperInvariant();
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var item = _cfg.Symbols.FirstOrDefault(s => string.Equals(s.Symbol, symbol, StringComparison.OrdinalIgnoreCase));
            if (item is null) throw new InvalidOperationException($"未配置标的 {symbol}");
            item.Enabled = enabled;
            ConfigStore.SaveRuntimeConfigAtomic(_cfg);
            AddLogUnsafe("INFO", $"{symbol} 自动开仓开关 -> {(enabled ? "开启" : "暂停")}");
            RebuildSnapshotUnsafe();
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task ClearCooldownAsync(string symbol, CancellationToken ct = default)
    {
        symbol = symbol.Trim().ToUpperInvariant();
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var st = _state.GetOrCreateSymbol(symbol);
            st.CooldownBars = 0;
            st.CooldownUntilMs = 0;
            _state.SaveAtomic(_statePath);
            AddLogUnsafe("INFO", $"{symbol} 冷静期已手动清零");
            RebuildSnapshotUnsafe();
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task SetSymbolPinnedAsync(string symbol, bool pinned, CancellationToken ct = default)
    {
        symbol = symbol.Trim().ToUpperInvariant();
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var item = _cfg.Symbols.FirstOrDefault(s => string.Equals(s.Symbol, symbol, StringComparison.OrdinalIgnoreCase));
            if (item is null) throw new InvalidOperationException($"未配置标的 {symbol}");
            item.Pinned = pinned;
            ConfigStore.SaveRuntimeConfigAtomic(_cfg);
            AddLogUnsafe("INFO", $"{symbol} 轮换锁定 -> {(pinned ? "已钉住（不随涨幅榜移出）" : "跟随自动轮换")}");
            RebuildSnapshotUnsafe();
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<(bool Ok, string Message)> AddSymbolAsync(string symbol, CancellationToken ct = default)
    {
        symbol = symbol.Trim().ToUpperInvariant();
        if (string.IsNullOrWhiteSpace(symbol) || !symbol.EndsWith("USDT", StringComparison.Ordinal))
        {
            return (false, "合约名必须以 USDT 结尾，例如 LINKUSDT");
        }

        SymbolRule rule;
        try
        {
            rule = await _client.GetSymbolRuleAsync(symbol, _cfg.ProductType, ct).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            return (false, $"Bitget 未查到合约 {symbol}: {ex.Message}");
        }

        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (_cfg.Symbols.Any(s => string.Equals(s.Symbol, symbol, StringComparison.OrdinalIgnoreCase)))
            {
                return (false, $"{symbol} 已在监控列表中");
            }
            _cfg.Symbols.Add(new SymbolToggle { Symbol = symbol, Enabled = true, Pinned = true });
            _cfg.ValidateOrThrow();
            ConfigStore.SaveRuntimeConfigAtomic(_cfg);
            _rules[symbol] = rule;
            _state.GetOrCreateSymbol(symbol);
            _state.SaveAtomic(_statePath);
            AddLogUnsafe("INFO", $"新增交易合约 {symbol}（已自动钉住），后台开始回补历史 K 线");
            RebuildSnapshotUnsafe();
        }
        finally
        {
            _gate.Release();
        }

        _ = Task.Run(() => WarmupSymbolAsync(symbol, ct), ct);
        return (true, $"已添加 {symbol}");
    }

    public async Task<(bool Ok, string Message)> ScanAndRotateLeadersAsync(bool force = false, CancellationToken ct = default, bool triggerBackgroundWarmup = true)
    {
        LeaderRotationConfig rot;
        string productType, marginCoin, posMode;
        bool isLiveConfigured;
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            rot = _cfg.AutoLeader.CloneWithDefaults();
            if (!rot.Enabled && !force)
            {
                return (false, "自动龙头轮换未启用");
            }
            productType = _cfg.ProductType;
            marginCoin = _cfg.MarginCoin;
            posMode = _posMode;
            isLiveConfigured = string.Equals(_cfg.TradingMode, "live", StringComparison.OrdinalIgnoreCase) && _client.IsConfigured;
        }
        finally
        {
            _gate.Release();
        }

        List<SymbolRule> allRules;
        List<TickerInfo> allTickers;
        try
        {
            allRules = await _client.GetAllSymbolRulesAsync(productType, ct).ConfigureAwait(false);
            allTickers = await _client.GetAllTickersAsync(productType, ct).ConfigureAwait(false);
        }
        catch (BitgetException ex) when (ex.IsRateLimit)
        {
            await NoteRateLimitAsync().ConfigureAwait(false);
            return (false, "触发 Bitget 频控，稍后重试龙头扫描");
        }
        catch (Exception ex)
        {
            await RecordErrorAsync($"扫描 24h 涨幅榜失败: {ex.Message}").ConfigureAwait(false);
            return (false, $"扫描失败: {ex.Message}");
        }

        if (allRules.Count == 0 || allTickers.Count == 0)
        {
            return (false, "未获取到全市场合约或行情列表");
        }

        var ruleMap = new Dictionary<string, SymbolRule>(StringComparer.OrdinalIgnoreCase);
        foreach (var r in allRules)
        {
            if (!string.IsNullOrWhiteSpace(r.Symbol)) ruleMap[r.Symbol] = r;
        }

        var blacklist = new HashSet<string>(rot.Blacklist, StringComparer.OrdinalIgnoreCase);
        var eligible = new List<(TickerInfo Ticker, SymbolRule Rule)>();
        var breadthTotal = 0;
        var breadthUp = 0;
        foreach (var t in allTickers)
        {
            var sym = t.Symbol?.Trim().ToUpperInvariant() ?? string.Empty;
            if (string.IsNullOrEmpty(sym) || !sym.EndsWith("USDT", StringComparison.Ordinal) || sym.Contains('_')) continue;
            if (blacklist.Contains(sym)) continue;
            if (!ruleMap.TryGetValue(sym, out var rule)) continue;
            if (rot.ExcludeRwa && rule.IsRwa) continue;
            if (!string.IsNullOrWhiteSpace(rule.SymbolType) && !string.Equals(rule.SymbolType, "perpetual", StringComparison.OrdinalIgnoreCase)) continue;
            if (!string.IsNullOrWhiteSpace(rule.SymbolStatus) && !string.Equals(rule.SymbolStatus, "normal", StringComparison.OrdinalIgnoreCase)) continue;
            if (t.LastPrice <= 0) continue;
            if (t.UsdtVolume24h >= 3_000_000.0)
            {
                breadthTotal++;
                if (t.Change24h > 0) breadthUp++;
            }
            if (t.UsdtVolume24h < rot.MinVolume24hUsdt) continue;
            if (rule.TickBps(t.LastPrice) > rot.MaxTickBps) continue;
            if (t.SpreadBps > 0 && t.SpreadBps > rot.MaxSpreadBps) continue;
            eligible.Add((t, rule));
        }

        var bullFrac = breadthTotal > 0 ? (double)breadthUp / breadthTotal : 0.5;
        var btc4hTrend = 0;
        var dirMode = rot.DirectionMode;
        if (dirMode is "bidir_breadth" or "combo_lssb" && rot.UseBtc4hGate)
        {
            try
            {
                var nowMs = new DateTimeOffset(_utcNow()).ToUnixTimeMilliseconds();
                var btc4h = await _client.GetCandlesAsync("BTCUSDT", productType, "4H", 120, 0, nowMs, ct).ConfigureAwait(false);
                btc4hTrend = EvaluateCompleted4hTrend(btc4h, nowMs);
            }
            catch
            {
                btc4hTrend = 0;
            }
        }

        var selectedWithRoles = new List<(TickerInfo Ticker, SymbolRule Rule, string Role)>();
        var fallbackUsed = false;

        if (dirMode is "bidir_breadth" or "combo_lssb")
        {
            var pickedSyms = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var roleIndex = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            if (dirMode == "combo_lssb")
            {
                var liqMajors = eligible
                    .Where(x => x.Ticker.UsdtVolume24h >= rot.LssbMinVolUsdt &&
                                x.Rule.TickBps(x.Ticker.LastPrice) <= rot.LssbMaxTickBps)
                    .OrderByDescending(x => x.Ticker.UsdtVolume24h)
                    .Take(rot.LssbTopLiquidN)
                    .ToList();
                foreach (var m in liqMajors)
                {
                    if (pickedSyms.Add(m.Ticker.Symbol))
                    {
                        roleIndex[m.Ticker.Symbol] = selectedWithRoles.Count;
                        selectedWithRoles.Add((m.Ticker, m.Rule, "lssb"));
                    }
                }
            }

            var half = Math.Max(1, rot.TopN / 2);
            var allowLongs = bullFrac >= rot.BullBreadthMin && (!rot.UseBtc4hGate || btc4hTrend >= 0);
            var allowShorts = bullFrac <= rot.BearBreadthMax && (!rot.UseBtc4hGate || btc4hTrend <= 0);
            var leaderPickedSyms = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            void SelectLeader(TickerInfo ticker, SymbolRule rule, string role)
            {
                if (!leaderPickedSyms.Add(ticker.Symbol)) return;
                if (roleIndex.TryGetValue(ticker.Symbol, out var idx))
                {
                    // Leader track overrides lssb on overlap without duplicating the symbol.
                    selectedWithRoles[idx] = (ticker, rule, role);
                    return;
                }
                if (pickedSyms.Add(ticker.Symbol))
                {
                    roleIndex[ticker.Symbol] = selectedWithRoles.Count;
                    selectedWithRoles.Add((ticker, rule, role));
                }
            }

            if (allowLongs)
            {
                var topGainers = eligible
                    .Where(x => x.Ticker.Change24h >= rot.MinChange24h)
                    .OrderByDescending(x => x.Ticker.Change24h)
                    .ThenByDescending(x => x.Ticker.UsdtVolume24h)
                    .Take(half);
                foreach (var g in topGainers)
                {
                    SelectLeader(g.Ticker, g.Rule, "leader_long");
                }
            }

            if (allowShorts)
            {
                var topLosers = eligible
                    .Where(x => x.Ticker.Change24h <= -rot.MinChange24h && !leaderPickedSyms.Contains(x.Ticker.Symbol))
                    .OrderBy(x => x.Ticker.Change24h)
                    .ThenByDescending(x => x.Ticker.UsdtVolume24h)
                    .Take(half);
                foreach (var l in topLosers)
                {
                    SelectLeader(l.Ticker, l.Rule, "leader_short");
                }
            }

            if (selectedWithRoles.Count == 0 && eligible.Count > 0)
            {
                fallbackUsed = true;
                // Neutral breadth pause: keep top 2 liquid low-tick contracts idle/monitored so pool is never empty
                foreach (var fb in eligible.OrderByDescending(x => x.Ticker.UsdtVolume24h).Take(2))
                {
                    selectedWithRoles.Add((fb.Ticker, fb.Rule, dirMode == "combo_lssb" ? "lssb" : "leader_long"));
                }
            }
        }
        else
        {
            var selected = eligible
                .Where(x => x.Ticker.Change24h >= rot.MinChange24h)
                .OrderByDescending(x => x.Ticker.Change24h)
                .ThenByDescending(x => x.Ticker.UsdtVolume24h)
                .Take(rot.TopN)
                .ToList();

            if (selected.Count == 0 && eligible.Count > 0)
            {
                fallbackUsed = true;
                selected = eligible
                    .OrderByDescending(x => Math.Abs(x.Ticker.Change24h))
                    .ThenByDescending(x => x.Ticker.UsdtVolume24h)
                    .Take(Math.Min(3, rot.TopN))
                    .ToList();
            }

            foreach (var x in selected)
            {
                selectedWithRoles.Add((x.Ticker, x.Rule, string.Empty));
            }
        }

        if (selectedWithRoles.Count == 0)
        {
            await _gate.WaitAsync(ct).ConfigureAwait(false);
            try
            {
                _lastLeaderScanUtc = DateTime.UtcNow.ToString("O");
                AddLogUnsafe("WARN", $"24h 龙头扫描：未筛选出符合流动性/点差门槛的合约（候选={allTickers.Count}），保持现有监控池");
                RebuildSnapshotUnsafe();
            }
            finally
            {
                _gate.Release();
            }
            return (false, "未筛选出合规龙头合约，保持现有监控池");
        }

        var added = new List<string>();
        var removed = new List<string>();
        var selectedNames = new List<string>();
        var selectedRoleMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            _lastMarketBullFrac = bullFrac;
            _lastBtc4hTrend = btc4hTrend;
            foreach (var (tk, rl) in eligible)
            {
                _rules[tk.Symbol] = rl;
            }
            foreach (var (tk, _, role) in selectedWithRoles)
            {
                _tickers[tk.Symbol] = tk;
                selectedNames.Add(tk.Symbol);
                selectedRoleMap[tk.Symbol] = role;
            }

            var oldSyms = _cfg.Symbols.ToDictionary(s => s.Symbol, s => s, StringComparer.OrdinalIgnoreCase);
            var protectedSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var s in _cfg.Symbols.Where(s => s.Pinned)) protectedSet.Add(s.Symbol);
            foreach (var st in _state.Symbols.Values.Where(st => st.Position is not null || st.Pending is not null)) protectedSet.Add(st.Symbol);
            foreach (var po in _pendingOrders.Where(po => !string.IsNullOrWhiteSpace(po.Symbol))) protectedSet.Add(po.Symbol);

            var nextList = new List<SymbolToggle>();
            var addedSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var sym in selectedNames)
            {
                if (!addedSet.Add(sym)) continue;
                var prev = oldSyms.TryGetValue(sym, out var p) ? p : null;
                var role = fallbackUsed && dirMode == "bidir_breadth" ? "paused" : selectedRoleMap.GetValueOrDefault(sym, string.Empty);
                nextList.Add(new SymbolToggle
                {
                    Symbol = sym,
                    Enabled = role == "paused" ? false : (prev?.Enabled ?? true),
                    Pinned = prev?.Pinned ?? false,
                    EngineRole = role == "paused" ? string.Empty : role
                });
                if (prev is null) added.Add(sym);
            }

            foreach (var sym in protectedSet)
            {
                if (!addedSet.Add(sym)) continue;
                var prev = oldSyms.TryGetValue(sym, out var p) ? p : null;
                nextList.Add(new SymbolToggle
                {
                    Symbol = sym,
                    Enabled = prev?.Enabled ?? true,
                    Pinned = prev?.Pinned ?? false,
                    EngineRole = prev?.EngineRole ?? string.Empty
                });
                if (prev is null) added.Add(sym);
            }

            var nextSet = new HashSet<string>(nextList.Select(s => s.Symbol), StringComparer.OrdinalIgnoreCase);
            foreach (var old in _cfg.Symbols)
            {
                if (nextSet.Contains(old.Symbol)) continue;
                removed.Add(old.Symbol);
                _bars.Remove(old.Symbol);
                _prepared.Remove(old.Symbol);
                _telemetry.Remove(old.Symbol);
                _warmupExhaustedUntilUtc.Remove(old.Symbol);
                if (_state.Symbols.TryGetValue(old.Symbol, out var st) &&
                    st.Position is null && st.Pending is null && st.CooldownBars <= 0 && st.CooldownUntilMs <= 0)
                {
                    _state.Symbols.Remove(old.Symbol);
                }
            }

            var changed = added.Count > 0 || removed.Count > 0 ||
                          !_cfg.Symbols.Select(s => $"{s.Symbol}:{s.EngineRole}:{s.Enabled}").SequenceEqual(nextList.Select(s => $"{s.Symbol}:{s.EngineRole}:{s.Enabled}"), StringComparer.OrdinalIgnoreCase);

            foreach (var sym in added)
            {
                _state.GetOrCreateSymbol(sym);
            }

            _cfg.Symbols = nextList;
            foreach (var item in _cfg.Symbols)
            {
                if (_bars.ContainsKey(item.Symbol)) PrepareSymbolUnsafe(item.Symbol);
            }
            _lastLeaderScanUtc = DateTime.UtcNow.ToString("O");
            if (changed)
            {
                _cfg.ValidateOrThrow();
                ConfigStore.SaveRuntimeConfigAtomic(_cfg);
                _state.SaveAtomic(_statePath);
            }

            var regimeNote = dirMode is "bidir_breadth" or "combo_lssb"
                ? $" [广度={bullFrac:P0}, BTC4H={(btc4hTrend > 0 ? "多" : btc4hTrend < 0 ? "空" : "震荡")}]"
                : string.Empty;
            var summary = $"24h 龙头扫描{(fallbackUsed ? "[观望/保底]" : "")}{regimeNote}: 入选=[{string.Join(", ", selectedNames)}]" +
                          (added.Count > 0 ? $" 新增=[{string.Join(", ", added)}]" : "") +
                          (removed.Count > 0 ? $" 移出=[{string.Join(", ", removed)}]" : "");
            AddLogUnsafe("INFO", summary);
            RebuildSnapshotUnsafe();
        }
        finally
        {
            _gate.Release();
        }

        if (isLiveConfigured && added.Count > 0)
        {
            RuntimeConfig cfgSnap;
            await _gate.WaitAsync(ct).ConfigureAwait(false);
            try { cfgSnap = _cfg.Clone(); }
            finally { _gate.Release(); }

            foreach (var sym in added)
            {
                try { await _client.SetMarginModeAsync(sym, productType, marginCoin, cfgSnap.MarginMode, ct).ConfigureAwait(false); }
                catch { }
                try { await EnsureLeverageForModeAsync(sym, cfgSnap, posMode, ct, gateHeld: false).ConfigureAwait(false); }
                catch (Exception ex) { await RecordErrorAsync($"新龙头 {sym} 设置杠杆失败: {ex.Message}").ConfigureAwait(false); }
            }
        }

        if (triggerBackgroundWarmup && added.Count > 0)
        {
            foreach (var sym in added)
            {
                var captured = sym;
                _ = Task.Run(() => WarmupSymbolAsync(captured, ct), ct);
            }
        }

        return (true, $"已更新龙头池（入选 {selectedNames.Count} 个，新增 {added.Count}，移出 {removed.Count}）");
    }

    public async Task<(bool Ok, string Message)> RemoveSymbolAsync(string symbol, CancellationToken ct = default)
    {
        symbol = symbol.Trim().ToUpperInvariant();
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (_cfg.Symbols.Count <= 1) return (false, "至少保留 1 个合约");
            var st = _state.GetOrCreateSymbol(symbol);
            if (st.Position is not null) return (false, $"{symbol} 当前仍有持仓，请先平仓再移除");

            _cfg.Symbols.RemoveAll(s => string.Equals(s.Symbol, symbol, StringComparison.OrdinalIgnoreCase));
            ConfigStore.SaveRuntimeConfigAtomic(_cfg);
            AddLogUnsafe("INFO", $"已移除监控合约 {symbol}");
            RebuildSnapshotUnsafe();
            return (true, $"已移除 {symbol}");
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<(bool Ok, string Message)> SetTradingModeAsync(string mode, CancellationToken ct = default)
    {
        mode = string.Equals(mode?.Trim(), "dry_run", StringComparison.OrdinalIgnoreCase) ? "dry_run" : "live";
        if (mode == "live" && _client.IsConfigured)
        {
            return await PreflightInternalAsync(activateLive: true, ct).ConfigureAwait(false);
        }

        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            _cfg.TradingMode = mode;
            ConfigStore.SaveRuntimeConfigAtomic(_cfg);
            AddLogUnsafe("WARN", mode == "live"
                ? "已切换至实盘模式（等待录入 Bitget API 密钥后正式接入下单）"
                : "已切换至本地模拟盘 Dry-Run 模式");
            RebuildSnapshotUnsafe();
            return (true, mode == "live" ? "已切回实盘等待密钥模式" : "已切换为模拟盘模式");
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<(bool Ok, string Message)> UpdateConfigAsync(RuntimeConfig patch, CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var next = _cfg.Clone();
            next.DryEquity = patch.DryEquity > 0 ? patch.DryEquity : next.DryEquity;
            next.Leverage = patch.Leverage > 0 ? patch.Leverage : next.Leverage;
            next.MarginMode = string.IsNullOrWhiteSpace(patch.MarginMode) ? next.MarginMode : patch.MarginMode;
            next.BarInterval = string.IsNullOrWhiteSpace(patch.BarInterval) ? next.BarInterval : patch.BarInterval;
            next.MaxTotalNotional = patch.MaxTotalNotional > 0 ? patch.MaxTotalNotional : next.MaxTotalNotional;
            next.MaxSymbolNotional = patch.MaxSymbolNotional > 0 ? patch.MaxSymbolNotional : next.MaxSymbolNotional;
            next.MaxOpenPositions = patch.MaxOpenPositions >= 0 ? patch.MaxOpenPositions : next.MaxOpenPositions;
            next.RiskPct = patch.RiskPct >= 0 ? patch.RiskPct : next.RiskPct;
            next.DailyLossPct = patch.DailyLossPct >= 0 ? patch.DailyLossPct : next.DailyLossPct;
            next.LossCooloffMin = patch.LossCooloffMin >= 0 ? patch.LossCooloffMin : next.LossCooloffMin;
            next.MaxDdPct = patch.MaxDdPct >= 0 ? patch.MaxDdPct : next.MaxDdPct;
            next.ExchangeStopLoss = patch.ExchangeStopLoss;
            if (!string.IsNullOrWhiteSpace(patch.PlanTag))
            {
                next.PlanTag = patch.PlanTag;
            }
            if (!string.IsNullOrWhiteSpace(patch.StrategyType))
            {
                next.StrategyType = patch.StrategyType;
            }
            if (patch.Leader is not null)
            {
                next.Leader = patch.Leader.CloneWithDefaults();
            }
            if (patch.AutoLeader is not null)
            {
                next.AutoLeader = patch.AutoLeader.CloneWithDefaults();
            }
            if (patch.Strategy is not null)
            {
                next.Strategy = patch.Strategy.CloneWithDefaults();
            }

            var barChanged = !string.Equals(_cfg.BarInterval, next.BarInterval, StringComparison.OrdinalIgnoreCase);
            var stratChanged = !string.Equals(_cfg.StrategyType, next.StrategyType, StringComparison.OrdinalIgnoreCase);
            var levChanged = _cfg.Leverage != next.Leverage;
            next.ValidateOrThrow();
            ConfigStore.SaveRuntimeConfigAtomic(next);
            _cfg = next;

            if (barChanged)
            {
                _bars.Clear();
                _warmupExhaustedUntilUtc.Clear();
            }
            if (stratChanged) _warmupExhaustedUntilUtc.Clear();
            foreach (var sym in _cfg.Symbols) PrepareSymbolUnsafe(sym.Symbol);

            if (!IsDryModeUnsafe() && levChanged && _client.IsConfigured)
            {
                foreach (var sym in _cfg.Symbols)
                {
                    try { await EnsureLeverageLiveLockedAsync(sym.Symbol, ct).ConfigureAwait(false); }
                    catch (Exception ex) { AddLogUnsafe("WARN", $"{sym.Symbol} 同步新杠杆 {next.Leverage}x 失败: {ex.Message}"); }
                }
            }

            AddLogUnsafe("INFO", $"配置已热更新: strat={_cfg.StrategyType}, tf={_cfg.BarInterval}, 杠杆={_cfg.Leverage}x, 风险={_cfg.RiskPct:P1}, 总上限={_cfg.MaxTotalNotional:F1}x, 持仓上限={(_cfg.MaxOpenPositions > 0 ? $"{_cfg.MaxOpenPositions}笔" : "不限")}");
            RebuildSnapshotUnsafe();
            return (true, barChanged ? "参数已保存，因 K 线周期变更后台正重新回补 K 线" : "参数已热更新并持久化");
        }
        catch (Exception ex)
        {
            return (false, $"参数校验失败: {ex.Message}");
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<(bool Ok, string Message)> SaveCredentialsAsync(BitgetCredentials creds, bool activateLive, CancellationToken ct = default)
    {
        if (!creds.IsConfigured) return (false, "API Key、Secret Key 和 Passphrase 均不能为空");

        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            ConfigStore.SaveCredentialsSecure(_cfg.StorageDir, creds);
            _client.UpdateCredentials(creds with { BaseUrl = creds.NormalizedBaseUrl });
            AddLogUnsafe("INFO", $"Bitget API 凭证已更新 ({BitgetCredentials.MaskSecret(creds.ApiKey)}, pap={creds.PapTrading})");
            RebuildSnapshotUnsafe();
        }
        finally
        {
            _gate.Release();
        }

        if (activateLive)
        {
            return await PreflightInternalAsync(activateLive: true, ct).ConfigureAwait(false);
        }
        return (true, "API 凭证已安全写入本地 secrets 目录 (chmod 600)");
    }

    public Task<(bool Ok, string Message)> PreflightAndActivateLiveAsync(CancellationToken ct = default) =>
        PreflightInternalAsync(activateLive: true, ct);

    private async Task<(bool Ok, string Message)> PreflightInternalAsync(bool activateLive, CancellationToken ct)
    {
        if (!_client.IsConfigured) return (false, "尚未配置 Bitget API 凭证");

        List<string> syms;
        RuntimeConfig cfgSnapshot;
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            syms = _cfg.Symbols.Select(s => s.Symbol).ToList();
            cfgSnapshot = _cfg.Clone();
        }
        finally
        {
            _gate.Release();
        }

        var acc = await _client.GetAccountAsync(PickAccountQuerySymbol(syms), cfgSnapshot.ProductType, cfgSnapshot.MarginCoin, ct).ConfigureAwait(false);
        var posMode = acc.PosMode?.Trim().ToLowerInvariant() ?? "unknown";
        var allPositions = await _client.GetAllPositionsAsync(cfgSnapshot.ProductType, cfgSnapshot.MarginCoin, ct).ConfigureAwait(false);
        var planOrders = await _client.GetPendingPlanOrdersAsync(null, cfgSnapshot.ProductType, "profit_loss", ct).ConfigureAwait(false);
        var pendingOrders = await _client.GetPendingOrdersAsync(cfgSnapshot.ProductType, null, ct).ConfigureAwait(false);

        foreach (var sym in syms)
        {
            try
            {
                await _client.SetMarginModeAsync(sym, cfgSnapshot.ProductType, cfgSnapshot.MarginCoin, cfgSnapshot.MarginMode, ct).ConfigureAwait(false);
            }
            catch
            {
                // Ignore if already in target margin mode or exchange holds active position
            }
            await EnsureLeverageForModeAsync(sym, cfgSnapshot, posMode, ct, gateHeld: false).ConfigureAwait(false);
        }

        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            _lastAccount = acc;
            _posMode = posMode;
            _lastError = string.Empty;
            if (activateLive)
            {
                _cfg.TradingMode = "live";
                ConfigStore.SaveRuntimeConfigAtomic(_cfg);
            }
            _pendingOrders.Clear();
            _pendingOrders.AddRange(pendingOrders);
            _planOrders.Clear();
            _planOrders.AddRange(planOrders);
            await SyncLivePositionsLockedAsync(allPositions, planOrders, ct).ConfigureAwait(false);
            AddLogUnsafe("INFO", $"实盘预检通过: Equity={acc.Equity:F2} USDT, PosMode={_posMode}, 杠杆={_cfg.Leverage}x");
            _state.SaveAtomic(_statePath);
            RebuildSnapshotUnsafe();
            return (true, $"连接成功！账户净值 {acc.Equity:F2} USDT，持仓模式 {_posMode}，已确认 {_cfg.Leverage}x 杠杆");
        }
        finally
        {
            _gate.Release();
        }
    }

    private OrderPreviewResult ComputeOrderPlanUnsafe(ManualOrderRequest req)
    {
        var sym = (req.Symbol ?? string.Empty).Trim().ToUpperInvariant();
        var side = PositionSideExtensions.ParseSide(req.Side);
        var orderType = string.Equals(req.OrderType?.Trim(), "limit", StringComparison.OrdinalIgnoreCase) ? "limit" : "market";
        var empty = new OrderPreviewResult
        {
            Ok = false,
            Symbol = sym,
            Side = side.ToApiString(),
            OrderType = orderType,
            MaxTotalMult = _cfg.MaxTotalNotional
        };
        if (side == PositionSide.Flat) return RejectPreview(empty, "请选择方向：做多 (long) 或做空 (short)");
        if (_state.Halted) return RejectPreview(empty, $"风控熔断中 ({_state.HaltReason})，请先在顶部解除熔断");

        var equity = CurrentEquityUnsafe();
        if (equity <= 0) return RejectPreview(empty, "当前账户净值为 0，请检查余额或等待账户同步");

        var mark = MarkPriceUnsafe(sym);
        var entryPx = orderType == "limit" && req.LimitPrice is > 0 ? req.LimitPrice.Value : mark;
        if (entryPx <= 0) return RejectPreview(empty, $"{sym} 暂无有效报价，请稍候或输入限价价格");

        var stopPx = req.StopLoss ?? 0;
        if (stopPx <= 0 && req.AutoStructStop)
        {
            double dist;
            if (_cfg.IsLeaderStrategy)
            {
                var atrPrim = _telemetry.TryGetValue(sym, out var tel) ? tel.AtrPrim : 0;
                dist = Math.Max(_cfg.Leader.StopAtrMult * atrPrim, _cfg.Leader.MinStopPct * entryPx);
                if (_cfg.Leader.MaxStopPct > 0 && dist > _cfg.Leader.MaxStopPct * entryPx)
                {
                    dist = _cfg.Leader.MaxStopPct * entryPx;
                }
            }
            else
            {
                var atr1h = _telemetry.TryGetValue(sym, out var tel) ? tel.Atr1H : 0;
                dist = Math.Max(_cfg.Strategy.StopAtrMult * atr1h, _cfg.Strategy.MinStopPct * entryPx);
                if (_cfg.Strategy.MaxStopPct > 0 && dist > _cfg.Strategy.MaxStopPct * entryPx)
                {
                    dist = _cfg.Strategy.MaxStopPct * entryPx;
                }
            }
            stopPx = side == PositionSide.Long ? entryPx - dist : entryPx + dist;
        }
        if (stopPx > 0)
        {
            if (side == PositionSide.Long && stopPx >= entryPx) return RejectPreview(empty, "多单止损价必须低于入场价");
            if (side == PositionSide.Short && stopPx <= entryPx) return RejectPreview(empty, "空单止损价必须高于入场价");
        }

        var tpPx = req.TakeProfit ?? 0;
        if (tpPx > 0)
        {
            if (side == PositionSide.Long && tpPx <= entryPx) return RejectPreview(empty, "多单止盈价必须高于入场价");
            if (side == PositionSide.Short && tpPx >= entryPx) return RejectPreview(empty, "空单止盈价必须低于入场价");
        }

        var totalOpen = TotalOpenNotionalUnsafe();
        var symOpen = SymOpenNotionalUnsafe(sym);
        var openCount = OpenPositionsCountUnsafe();
        if (_cfg.MaxOpenPositions > 0 && symOpen <= 0 && openCount >= _cfg.MaxOpenPositions)
        {
            return RejectPreview(empty, $"当前持仓 {openCount} 笔已达上限 {_cfg.MaxOpenPositions} 笔，请先平仓再开新币种");
        }
        var remTotal = Math.Max(0.0, _cfg.MaxTotalNotional * equity - totalOpen);
        var remSym = Math.Max(0.0, _cfg.MaxSymbolNotional * equity - symOpen);
        var capNotional = Math.Min(remTotal, remSym);
        if (capNotional <= 0)
        {
            return RejectPreview(empty, $"已达名义杠杆上限（总占用 {totalOpen / equity:F2}x / 上限 {_cfg.MaxTotalNotional:F1}x）");
        }

        var sizingMode = (req.SizingMode ?? "risk_pct").Trim().ToLowerInvariant();
        double desiredNotional;
        var warning = string.Empty;
        switch (sizingMode)
        {
            case "notional":
                desiredNotional = req.SizingValue is > 0 ? req.SizingValue.Value : equity * _cfg.RiskPct * 10;
                break;
            case "qty":
                desiredNotional = (req.SizingValue is > 0 ? req.SizingValue.Value : 0) * entryPx;
                break;
            default: // risk_pct
                if (stopPx <= 0) return RejectPreview(empty, "按风险比例计算仓位时必须设置止损价");
                var rp = req.SizingValue is > 0 ? req.SizingValue.Value : _cfg.RiskPct;
                desiredNotional = PreparedLssb.SizeByRisk(equity, entryPx, stopPx, rp) * entryPx;
                break;
        }

        if (desiredNotional <= 0) return RejectPreview(empty, "下单金额/数量必须大于 0");
        var targetNotional = Math.Min(desiredNotional, capNotional);
        if (targetNotional + 1e-6 < desiredNotional)
        {
            warning = $"触发 4.0x/单币 2.0x 仓位保护，名义额度已自动限缩至 {targetNotional:F2} USDT";
        }

        var rule = GetRuleOrDefaultUnsafe(sym);
        var qty = rule.RoundSize(targetNotional / entryPx);
        var finalNotional = qty * entryPx;
        if (qty <= 0 || finalNotional < rule.MinUsdt)
        {
            return RejectPreview(empty, $"计算数量过小 (qty={qty:G6}, notional={finalNotional:F2}U < minUSDT={rule.MinUsdt:F1}U)");
        }

        var riskUsdt = stopPx > 0 ? qty * Math.Abs(entryPx - stopPx) : 0;
        var curMult = totalOpen / equity;
        var afterMult = (totalOpen + finalNotional) / equity;

        return new OrderPreviewResult
        {
            Ok = true,
            Symbol = sym,
            Side = side.ToApiString(),
            OrderType = orderType,
            EntryPrice = entryPx,
            StopLoss = stopPx,
            TakeProfit = tpPx,
            Qty = qty,
            FormattedQty = rule.FormatSize(qty),
            NotionalUsdt = Math.Round(finalNotional, 2),
            RiskUsdt = Math.Round(riskUsdt, 2),
            RiskPctOfEquity = Math.Round(riskUsdt / equity * 100.0, 2),
            CurrentTotalMult = Math.Round(curMult, 2),
            AfterTotalMult = Math.Round(afterMult, 2),
            MaxTotalMult = _cfg.MaxTotalNotional,
            Warning = warning
        };
    }

    private static OrderPreviewResult RejectPreview(OrderPreviewResult b, string err) => new()
    {
        Ok = false,
        Error = err,
        Symbol = b.Symbol,
        Side = b.Side,
        OrderType = b.OrderType,
        MaxTotalMult = b.MaxTotalMult
    };

    private async Task<(bool Opened, bool RetryNeeded)> ExecuteSignalOpenLockedAsync(string sym, LssbSignal sig, double price, double equity, long barTs, string clientOid, CancellationToken ct)
    {
        var st = _state.GetOrCreateSymbol(sym);
        if (sig.Side == PositionSide.Flat || price <= 0 || st.Position is not null || _state.Halted)
        {
            return (false, false);
        }

        var isLive = !IsDryModeUnsafe();
        if (isLive && st.Pending is not null && st.Pending.ClientOid == clientOid)
        {
            try
            {
                var od = await _client.GetOrderDetailAsync(sym, _cfg.ProductType, null, clientOid, ct).ConfigureAwait(false);
                if (od is not null && od.IsLive)
                {
                    AddLogUnsafe("WARN", $"{sym} 待重试订单已存在于交易所 oid={clientOid} state={od.State}，等待同步");
                    return (false, true);
                }
            }
            catch (Exception ex)
            {
                AddLogUnsafe("WARN", $"{sym} 查询幂等订单失败: {ex.Message}");
                return (false, true);
            }
        }

        var stop = sig.EffectiveStop(price);
        if ((sig.Side == PositionSide.Long && stop >= price) || (sig.Side == PositionSide.Short && stop <= price))
        {
            return (false, false);
        }
        if (sig.MaxStopPct > 0 && Math.Abs(price - stop) > sig.MaxStopPct * price * 1.05)
        {
            AddLogUnsafe("INFO", $"{sym} 信号 {sig.Mode} 跳过：实时波动止损宽度 {Math.Abs(price - stop) / price:P2} 超过上限 {sig.MaxStopPct:P1}");
            return (false, false);
        }

        var openCount = OpenPositionsCountUnsafe();
        if (_cfg.MaxOpenPositions > 0 && openCount >= _cfg.MaxOpenPositions)
        {
            AddLogUnsafe("INFO", $"{sym} 信号 {sig.Mode} 跳过：当前持仓 {openCount} 笔已达上限 {_cfg.MaxOpenPositions} 笔");
            return (false, false);
        }

        var totalOpen = TotalOpenNotionalUnsafe();
        var symOpen = SymOpenNotionalUnsafe(sym);
        var remTotal = Math.Max(0.0, _cfg.MaxTotalNotional * equity - totalOpen);
        var remSym = Math.Max(0.0, _cfg.MaxSymbolNotional * equity - symOpen);
        var capNotional = Math.Min(remTotal, remSym);
        if (capNotional <= 0)
        {
            AddLogUnsafe("INFO", $"{sym} 信号 {sig.Mode} 跳过：总名义仓位已达上限 {_cfg.MaxTotalNotional:F1}x");
            return (false, false);
        }

        var nowMs = new DateTimeOffset(_utcNow()).ToUnixTimeMilliseconds();
        var effRiskPct = EffectiveSignalRiskPctUnsafe(sig, nowMs);
        var rawQty = capNotional / price;
        if (effRiskPct > 0)
        {
            var riskQty = PreparedLssb.SizeByRisk(equity, price, stop, effRiskPct);
            if (riskQty > 0 && riskQty < rawQty) rawQty = riskQty;
        }

        var rule = GetRuleOrDefaultUnsafe(sym);
        var qty = rule.RoundSize(rawQty);
        var notional = qty * price;
        if (qty <= 0 || notional < rule.MinUsdt)
        {
            AddLogUnsafe("INFO", $"{sym} 信号 {sig.Mode} 跳过：计算手数不足 (notional={notional:F2}U)");
            return (false, false);
        }

        var riskNote = Math.Abs(effRiskPct - _cfg.RiskPct) > 1e-6 ? $" [连亏降险 {effRiskPct:P2}]" : string.Empty;
        if (!isLive)
        {
            var fee = notional * _cfg.FeeRate;
            _state.DryCash -= fee;
            MergeOrCreatePositionUnsafe(st, sig.Side, qty, price, stop, 0, sig.Mode, fee, autoManage: true, manualOrigin: false, barTs: barTs);
            AppendJournalUnsafe(new TradeJournalEntry(DateTime.UtcNow.ToString("O"), sym, "open", sig.Side.ToApiString(), sig.Mode, qty, price, 0, -fee, sig.Mode, true));
            AddLogUnsafe("INFO", $"[模拟自动] OPEN {sym} {sig.Side.ToApiString()} ({sig.Mode}) px={price:G6} qty={rule.FormatSize(qty)} stop={stop:G6}{riskNote}");
            return (true, false);
        }

        try
        {
            await EnsureLeverageLiveLockedAsync(sym, ct).ConfigureAwait(false);
            var (apiSide, tradeSide, _) = ResolveOrderSides(sig.Side, closing: false);
            var slStr = _cfg.ExchangeStopLoss ? rule.FormatPrice(stop) : string.Empty;
            var res = await _client.PlaceOrderAsync(new BitgetOrderRequest
            {
                Symbol = sym,
                ProductType = _cfg.ProductType,
                MarginCoin = _cfg.MarginCoin,
                MarginMode = _cfg.MarginMode,
                Side = apiSide,
                TradeSide = tradeSide,
                OrderType = "market",
                Size = rule.FormatSize(qty),
                ClientOid = clientOid
            }, ct).ConfigureAwait(false);

            var fillPx = await TryResolveFillPriceAsync(sym, res.OrderId, clientOid, price, ct).ConfigureAwait(false);
            var actualNotional = qty * fillPx;
            var fee = actualNotional * _cfg.FeeRate;
            var actualStop = sig.EffectiveStop(fillPx);
            if ((sig.Side == PositionSide.Long && actualStop >= fillPx) || (sig.Side == PositionSide.Short && actualStop <= fillPx))
            {
                actualStop = stop;
            }

            var stopVerified = false;
            if (!string.IsNullOrEmpty(slStr))
            {
                var posSlStr = rule.FormatPrice(actualStop);
                var holdSide = HoldSideForPos(sig.Side);
                var slOid = $"PASL-{OidSymbol(sym)}-{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}";
                try
                {
                    var slRes = await _client.PlacePosTpslAsync(sym, _cfg.ProductType, _cfg.MarginCoin, _cfg.MarginMode, "pos_loss", holdSide, posSlStr, slOid, ct).ConfigureAwait(false);
                    _planOrders.Add(new PlanOrder
                    {
                        OrderId = slRes.OrderId,
                        ClientOid = slOid,
                        Symbol = sym,
                        PlanType = "pos_loss",
                        PosSide = holdSide is "buy" or "sell" ? "net" : sig.Side.ToApiString(),
                        TriggerPriceRaw = posSlStr
                    });
                    stopVerified = true;
                }
                catch (Exception slEx)
                {
                    AddLogUnsafe("WARN", $"{sym} 开仓后首挂整仓 pos_loss 暂缓（将由守护巡检补挂）: {slEx.Message}");
                }
            }

            MergeOrCreatePositionUnsafe(st, sig.Side, qty, fillPx, actualStop, 0, sig.Mode, fee, autoManage: true, manualOrigin: false, barTs: barTs);
            if (st.Position is not null) st.Position.ProtectiveStopVerified = stopVerified;
            AppendJournalUnsafe(new TradeJournalEntry(DateTime.UtcNow.ToString("O"), sym, "open", sig.Side.ToApiString(), sig.Mode, qty, fillPx, 0, 0, sig.Mode, false));
            AddLogUnsafe("INFO", $"[实盘自动] OPEN {sym} {sig.Side.ToApiString()} ({sig.Mode}) px={fillPx:G6} qty={rule.FormatSize(qty)} stop={actualStop:G6} order={res.OrderId}{riskNote}");
            return (true, false);
        }
        catch (Exception ex)
        {
            AddLogUnsafe("ERROR", $"{sym} 实盘自动开仓失败: {ex.Message}");
            return (false, true);
        }
    }

    private async Task<bool> ManageOpenPositionLockedAsync(SymbolRuntimeState st, Candle curr, double mark, bool isNewBar, int maxHoldBars, CancellationToken ct)
    {
        var p = st.Position;
        if (p is null) return false;

        UpdatePositionPeakUnsafe(p, curr, mark);
        if (IsEngineStopManagedUnsafe(p))
        {
            if (StopTriggeredUnsafe(p, curr, mark, isNewBar))
            {
                var exitPx = IsDryModeUnsafe()
                    ? (p.SideEnum == PositionSide.Long ? Math.Min(mark, p.Stop) : Math.Max(mark, p.Stop))
                    : mark;
                return await DispatchCloseLockedAsync(st.Symbol, "stop", exitPx, ct).ConfigureAwait(false);
            }
            if (TpTriggeredUnsafe(p, mark))
            {
                return await DispatchCloseLockedAsync(st.Symbol, "tp", mark, ct).ConfigureAwait(false);
            }
        }
        if (p.AutoManage && (_cfg.IsLeaderStrategy || string.Equals(_cfg.AutoLeader.DirectionMode, "combo_lssb", StringComparison.OrdinalIgnoreCase)))
        {
            await TryRatchetPositionStopLockedAsync(st, mark, ct).ConfigureAwait(false);
        }
        if (p.AutoManage && isNewBar && _bars.TryGetValue(st.Symbol, out var bars) && bars.Count > 0)
        {
            if (curr.Ts >= p.EntryBarTs && bars[^1].Ts == curr.Ts)
            {
                var prep = ResolveExitStrategyForPositionUnsafe(st.Symbol, p, bars);
                var exitReason = prep?.ExitAt(bars.Count - 1, p.SideEnum) ?? string.Empty;
                if (!string.IsNullOrEmpty(exitReason))
                {
                    return await DispatchCloseLockedAsync(st.Symbol, exitReason, mark, ct).ConfigureAwait(false);
                }
            }
            if (maxHoldBars > 0 && p.BarsSinceEntry >= maxHoldBars)
            {
                return await DispatchCloseLockedAsync(st.Symbol, "time", mark, ct).ConfigureAwait(false);
            }
        }
        return false;
    }

    private async Task<bool> DispatchCloseLockedAsync(string sym, string reason, double px, CancellationToken ct)
    {
        if (IsDryModeUnsafe())
        {
            CloseDryPositionUnsafe(sym, 1.0, reason, px);
            return true;
        }
        await CloseLivePositionLockedAsync(sym, 1.0, reason, px, ct).ConfigureAwait(false);
        return true;
    }

    private void CloseDryPositionUnsafe(string sym, double ratio, string reason, double exitPx)
    {
        var st = _state.GetOrCreateSymbol(sym);
        var p = st.Position;
        if (p is null) return;

        var rule = GetRuleOrDefaultUnsafe(sym);
        var closeQty = ratio >= 0.999 ? p.Size : rule.RoundSize(p.Size * ratio);
        if (closeQty <= 0 || p.Size - closeQty < rule.MinSize) closeQty = p.Size;

        var frac = p.Size > 0 ? closeQty / p.Size : 1.0;
        var entryFeeShare = p.FeeCost * frac;
        var exitFee = closeQty * exitPx * _cfg.FeeRate;
        var gross = p.SideEnum == PositionSide.Long ? (exitPx - p.Entry) * closeQty : (p.Entry - exitPx) * closeQty;
        var pnl = gross - entryFeeShare - exitFee;
        _state.DryCash += gross - exitFee;

        var isFull = closeQty >= p.Size - 1e-12;
        AppendJournalUnsafe(new TradeJournalEntry(DateTime.UtcNow.ToString("O"), sym, isFull ? "close" : "partial_close", p.Side, p.Mode, closeQty, p.Entry, exitPx, Math.Round(pnl, 4), reason, true));
        AddLogUnsafe("INFO", $"[模拟盘] {(isFull ? "全平" : $"平{ratio * 100:F0}%")} {sym} {p.Side} ({reason}) px={exitPx:G6} pnl={pnl:+0.00;-0.00;0.00}U");

        if (isFull)
        {
            var barMs = PreparedLssb.ParseBarIntervalMs(_cfg.BarInterval);
            var nowMs = new DateTimeOffset(_utcNow()).ToUnixTimeMilliseconds();
            var cdTarget = CooldownBarsForPositionUnsafe(p, GetSymbolRoleUnsafe(sym));
            RecordClosedPositionStreakUnsafe(p, pnl, nowMs);
            st.Position = null;
            ApplyCooldownUnsafe(st, cdTarget, nowMs, barMs);
        }
        else
        {
            p.Size -= closeQty;
            p.FeeCost -= entryFeeShare;
        }
    }

    private async Task CloseLivePositionLockedAsync(string sym, double ratio, string reason, double estPx, CancellationToken ct)
    {
        var st = _state.GetOrCreateSymbol(sym);
        var p = st.Position;
        if (p is null) return;

        var rule = GetRuleOrDefaultUnsafe(sym);
        var closeQty = ratio >= 0.999 ? p.Size : rule.RoundSize(p.Size * ratio);
        if (closeQty <= 0 || p.Size - closeQty < rule.MinSize) closeQty = p.Size;

        var (apiSide, tradeSide, reduceOnly) = ResolveOrderSides(p.SideEnum, closing: true);
        var oid = $"PAC-{OidSymbol(sym)}-{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}";

        try
        {
            var res = await _client.PlaceOrderAsync(new BitgetOrderRequest
            {
                Symbol = sym,
                ProductType = _cfg.ProductType,
                MarginCoin = _cfg.MarginCoin,
                MarginMode = _cfg.MarginMode,
                Side = apiSide,
                TradeSide = tradeSide,
                OrderType = "market",
                Size = rule.FormatSize(closeQty),
                ClientOid = oid,
                ReduceOnly = reduceOnly
            }, ct).ConfigureAwait(false);

            var fillPx = await TryResolveFillPriceAsync(sym, res.OrderId, oid, estPx, ct).ConfigureAwait(false);
            var frac = p.Size > 0 ? closeQty / p.Size : 1.0;
            var entryFeeShare = p.FeeCost * frac;
            var exitFee = closeQty * fillPx * _cfg.FeeRate;
            var gross = p.SideEnum == PositionSide.Long ? (fillPx - p.Entry) * closeQty : (p.Entry - fillPx) * closeQty;
            var estPnl = gross - entryFeeShare - exitFee;
            var isFull = closeQty >= p.Size - 1e-12;

            AppendJournalUnsafe(new TradeJournalEntry(DateTime.UtcNow.ToString("O"), sym, isFull ? "close" : "partial_close", p.Side, p.Mode, closeQty, p.Entry, fillPx, Math.Round(estPnl, 4), reason, false));
            AddLogUnsafe("INFO", $"[实盘] {(isFull ? "全平" : $"平{ratio * 100:F0}%")} {sym} {p.Side} ({reason}) px={fillPx:G6} order={res.OrderId} 盈亏={estPnl:+0.00;-0.00;0.00}U");

            if (isFull)
            {
                // Cancel remaining plan orders for this symbol & side
                var plans = _planOrders.Where(o => string.Equals(o.Symbol, sym, StringComparison.OrdinalIgnoreCase) && PlanMatchesPosSide(o, p.SideEnum)).ToList();
                foreach (var o in plans)
                {
                    try { await _client.CancelPlanOrderAsync(sym, _cfg.ProductType, o.PlanType, o.OrderId, ct).ConfigureAwait(false); }
                    catch { }
                }
                var barMs = PreparedLssb.ParseBarIntervalMs(_cfg.BarInterval);
                var nowMs = new DateTimeOffset(_utcNow()).ToUnixTimeMilliseconds();
                var cdTarget = CooldownBarsForPositionUnsafe(p, GetSymbolRoleUnsafe(sym));
                RecordClosedPositionStreakUnsafe(p, estPnl, nowMs);
                st.Position = null;
                ApplyCooldownUnsafe(st, cdTarget, nowMs, barMs);
            }
            else
            {
                p.Size -= closeQty;
                p.FeeCost -= entryFeeShare;
            }
        }
        catch (BitgetException ex) when (ex.IsNoPositionClose)
        {
            AddLogUnsafe("WARN", $"{sym} 交易所已无持仓，同步重置本地状态");
            var barMs = PreparedLssb.ParseBarIntervalMs(_cfg.BarInterval);
            var nowMs = new DateTimeOffset(_utcNow()).ToUnixTimeMilliseconds();
            var cdTarget = CooldownBarsForPositionUnsafe(p, GetSymbolRoleUnsafe(sym));
            st.Position = null;
            ApplyCooldownUnsafe(st, cdTarget, nowMs, barMs);
        }
    }

    private async Task SyncLivePositionsLockedAsync(List<ExchangePosition> exchangePositions, List<PlanOrder> planOrders, CancellationToken ct)
    {
        var activeMap = new Dictionary<string, List<ExchangePosition>>(StringComparer.OrdinalIgnoreCase);
        foreach (var ep in exchangePositions.Where(x => x.Size > 0))
        {
            if (!activeMap.TryGetValue(ep.Symbol, out var list))
            {
                list = [];
                activeMap[ep.Symbol] = list;
            }
            list.Add(ep);
        }

        // Adopt symbols that hold an exchange position even if added externally
        foreach (var (sym, list) in activeMap)
        {
            var st = _state.GetOrCreateSymbol(sym);
            var matched = list.FirstOrDefault(x => st.Position is null || string.Equals(x.NormalizedSide, st.Position.Side, StringComparison.OrdinalIgnoreCase)) ?? list[0];
            var side = PositionSideExtensions.ParseSide(matched.NormalizedSide);
            var lossPlans = planOrders
                .Where(o => string.Equals(o.Symbol, sym, StringComparison.OrdinalIgnoreCase) &&
                            o.IsLossStop && PlanMatchesPosSide(o, side) && o.TriggerPrice > 0)
                .ToList();
            var lossPlan = side == PositionSide.Long
                ? lossPlans.OrderByDescending(o => o.TriggerPrice).FirstOrDefault()
                : lossPlans.OrderBy(o => o.TriggerPrice).FirstOrDefault();
            var tpPlan = planOrders.FirstOrDefault(o =>
                string.Equals(o.Symbol, sym, StringComparison.OrdinalIgnoreCase) &&
                o.IsProfitTp && PlanMatchesPosSide(o, side));

            if (st.Position is null)
            {
                var stopPx = lossPlan?.TriggerPrice ?? 0;
                st.Position = new ManagedPositionState
                {
                    Symbol = sym,
                    Side = side.ToApiString(),
                    Size = matched.Size,
                    Entry = matched.Entry,
                    Stop = stopPx,
                    Tp = tpPlan?.TriggerPrice ?? 0,
                    Peak = matched.Entry,
                    Mode = "exchange_adopted",
                    EntryBarTs = st.LastBarTs,
                    FeeCost = matched.Size * matched.Entry * _cfg.FeeRate,
                    AutoManage = false,
                    ManualOrigin = true,
                    ProtectiveStopVerified = lossPlan is not null,
                    EntryAtUtc = DateTime.UtcNow.ToString("O")
                };
                AddLogUnsafe("WARN", $"发现 Bitget 外部手动持仓，仅同步展示（不自动挂止损/不接管平仓）: {sym} {side.ToApiString()} size={matched.Size:G6} entry={matched.Entry:G6}");
            }
            else
            {
                if (matched.Entry > 0) st.Position.Entry = matched.Entry;
                st.Position.Size = matched.Size;
                if (!st.Position.AutoManage)
                {
                    st.Position.Stop = lossPlan?.TriggerPrice ?? 0;
                    st.Position.Tp = tpPlan?.TriggerPrice ?? 0;
                }
                else
                {
                    if (lossPlan?.TriggerPrice > 0) st.Position.Stop = lossPlan.TriggerPrice;
                    if (tpPlan?.TriggerPrice > 0) st.Position.Tp = tpPlan.TriggerPrice;
                }
                st.Position.ProtectiveStopVerified = lossPlan is not null;
            }
        }

        // Handle local positions that vanished from exchange (exchange SL/TP or manual app close)
        foreach (var st in _state.Symbols.Values)
        {
            if (st.Position is not null && !activeMap.ContainsKey(st.Symbol))
            {
                var px = MarkPriceUnsafe(st.Symbol);
                if (px <= 0) px = st.Position.Entry;
                var estPnl = st.Position.UnrealizedPnl(px) - st.Position.FeeCost - st.Position.Size * px * _cfg.FeeRate;
                AppendJournalUnsafe(new TradeJournalEntry(DateTime.UtcNow.ToString("O"), st.Symbol, "close", st.Position.Side, st.Position.Mode, st.Position.Size, st.Position.Entry, px, Math.Round(estPnl, 4), "exchange_flat", false));
                AddLogUnsafe("WARN", $"{st.Symbol} 交易所端已平仓（触发端止损/止盈或手动平仓），已同步为空仓并进入冷静期");
                var barMs = PreparedLssb.ParseBarIntervalMs(_cfg.BarInterval);
                var nowMs = new DateTimeOffset(_utcNow()).ToUnixTimeMilliseconds();
                var cdTarget = CooldownBarsForPositionUnsafe(st.Position, GetSymbolRoleUnsafe(st.Symbol));
                RecordClosedPositionStreakUnsafe(st.Position, estPnl, nowMs);
                st.Position = null;
                ApplyCooldownUnsafe(st, cdTarget, nowMs, barMs);
            }
        }

        _ = ct;
    }

    private async Task VerifyAllProtectiveStopsLockedAsync(CancellationToken ct)
    {
        if (!_cfg.ExchangeStopLoss || IsDryModeUnsafe() || !_client.IsConfigured) return;

        foreach (var st in _state.Symbols.Values)
        {
            var p = st.Position;
            if (p is null) continue;
            if (!p.AutoManage)
            {
                // 纯手动/外部持仓绝不自动补挂或接管交易所止损
                p.ProtectiveStopVerified = _planOrders.Any(o =>
                    string.Equals(o.Symbol, st.Symbol, StringComparison.OrdinalIgnoreCase) &&
                    o.IsLossStop && PlanMatchesPosSide(o, p.SideEnum));
                continue;
            }
            if (p.Stop <= 0) continue;
            var covered = _planOrders.Any(o =>
                string.Equals(o.Symbol, st.Symbol, StringComparison.OrdinalIgnoreCase) &&
                o.IsLossStop && PlanMatchesPosSide(o, p.SideEnum) &&
                ((p.SideEnum == PositionSide.Long && o.TriggerPrice >= p.Stop * 0.99) ||
                 (p.SideEnum == PositionSide.Short && o.TriggerPrice <= p.Stop * 1.01)));
            p.ProtectiveStopVerified = covered;
            if (!covered)
            {
                try
                {
                    var rule = GetRuleOrDefaultUnsafe(st.Symbol);
                    var oid = $"PAGD-{OidSymbol(st.Symbol)}-{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}";
                    await _client.PlacePosTpslAsync(st.Symbol, _cfg.ProductType, _cfg.MarginCoin, _cfg.MarginMode, "pos_loss", HoldSideForPos(p.SideEnum), rule.FormatPrice(p.Stop), oid, ct).ConfigureAwait(false);
                    p.ProtectiveStopVerified = true;
                    AddLogUnsafe("INFO", $"守护巡检：已为 {st.Symbol} 补挂交易所整仓止损 pos_loss={rule.FormatPrice(p.Stop)}");
                }
                catch (Exception ex)
                {
                    AddLogUnsafe("WARN", $"守护巡检：为 {st.Symbol} 补挂止损失败: {ex.Message}");
                }
            }
        }
    }

    private void FillDryLimitUnsafe(DryLimitOrder ord)
    {
        _state.DryLimitOrders.Remove(ord);
        var st = _state.GetOrCreateSymbol(ord.Symbol);
        if (st.Position is not null) return;
        var side = PositionSideExtensions.ParseSide(ord.Side);
        var fee = ord.Qty * ord.Price * _cfg.FeeRate;
        _state.DryCash -= fee;
        MergeOrCreatePositionUnsafe(st, side, ord.Qty, ord.Price, ord.Stop, ord.Tp, "manual_limit", fee, ord.AutoManage, manualOrigin: true, barTs: st.LastBarTs);
        AppendJournalUnsafe(new TradeJournalEntry(DateTime.UtcNow.ToString("O"), ord.Symbol, "open", ord.Side, "manual_limit", ord.Qty, ord.Price, 0, -fee, "limit_fill", true));
        AddLogUnsafe("INFO", $"[模拟盘] 限价单成交 {ord.Symbol} {ord.Side} px={ord.Price:G6} qty={ord.Qty:G6}");
    }

    private async Task TryRatchetPositionStopLockedAsync(SymbolRuntimeState st, double mark, CancellationToken ct)
    {
        var p = st.Position;
        if (p is null || !p.AutoManage || p.Entry <= 0 || mark <= 0) return;

        var lp = _cfg.Leader;
        var rDist = p.InitialStopDist;
        if (rDist <= 0 && p.Stop > 0)
        {
            var isLossSide = p.SideEnum == PositionSide.Long ? p.Stop < p.Entry : p.Stop > p.Entry;
            if (isLossSide)
            {
                rDist = Math.Abs(p.Entry - p.Stop);
                p.InitialStopDist = rDist;
            }
        }
        if (rDist <= 0) return;

        var peak = p.Peak > 0 ? p.Peak : mark;
        var maxGain = p.SideEnum == PositionSide.Long ? peak - p.Entry : p.Entry - peak;
        if (maxGain <= 0) return;

        double candidate = 0;
        var reason = string.Empty;

        if (lp.BreakevenR > 0 && maxGain >= lp.BreakevenR * rDist)
        {
            candidate = p.SideEnum == PositionSide.Long
                ? p.Entry * (1.0 + lp.BreakevenOffsetPct)
                : p.Entry * (1.0 - lp.BreakevenOffsetPct);
            reason = "auto_breakeven";
        }

        var atr15m = _telemetry.TryGetValue(st.Symbol, out var tel) ? tel.AtrPrim : 0;
        if (lp.TrailStartR > 0 && maxGain >= lp.TrailStartR * rDist && atr15m > 0)
        {
            var trailStop = p.SideEnum == PositionSide.Long
                ? peak - lp.TrailAtrMult * atr15m
                : peak + lp.TrailAtrMult * atr15m;
            var better = candidate <= 0 ||
                         (p.SideEnum == PositionSide.Long ? trailStop > candidate : trailStop < candidate);
            if (better)
            {
                candidate = trailStop;
                reason = "auto_trail";
            }
        }

        if (candidate <= 0) return;

        var rule = GetRuleOrDefaultUnsafe(st.Symbol);
        var formatted = rule.FormatPrice(candidate);
        if (!double.TryParse(formatted, NumberStyles.Float, CultureInfo.InvariantCulture, out var aligned) || aligned <= 0)
        {
            return;
        }

        // Keep at least 0.3% buffer from live mark price to avoid immediate exchange rejection
        if (p.SideEnum == PositionSide.Long && aligned > mark * 0.997) return;
        if (p.SideEnum == PositionSide.Short && aligned < mark * 1.003) return;

        // Only tighten monotonically
        if (p.Stop > 0)
        {
            if (p.SideEnum == PositionSide.Long && aligned <= p.Stop) return;
            if (p.SideEnum == PositionSide.Short && aligned >= p.Stop) return;
        }

        // Throttle small adjustments unless crossing entry price into breakeven for the first time
        var nowUtc = _utcNow();
        if (!string.IsNullOrEmpty(p.LastRatchetUtc) &&
            DateTime.TryParse(p.LastRatchetUtc, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var lastDt) &&
            (nowUtc - lastDt) < TimeSpan.FromSeconds(15))
        {
            return;
        }

        var crossingToBe = p.Stop <= 0 ||
                           (p.SideEnum == PositionSide.Long ? p.Stop < p.Entry && aligned >= p.Entry : p.Stop > p.Entry && aligned <= p.Entry);
        var improvement = p.Stop > 0 ? Math.Abs(aligned - p.Stop) : double.MaxValue;
        var minStep = Math.Max(0.004 * p.Entry, 0.15 * rDist);
        if (!crossingToBe && improvement < minStep) return;

        if (!IsDryModeUnsafe())
        {
            var holdSide = HoldSideForPos(p.SideEnum);
            var existingLosses = _planOrders
                .Where(o => string.Equals(o.Symbol, st.Symbol, StringComparison.OrdinalIgnoreCase) &&
                            o.IsLossStop && PlanMatchesPosSide(o, p.SideEnum))
                .ToList();
            var oid = $"PART-{OidSymbol(st.Symbol)}-{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}";
            OrderResult res;
            try
            {
                // Place new pos_loss first, then cancel superseded orders (zero naked window)
                res = await _client.PlacePosTpslAsync(st.Symbol, _cfg.ProductType, _cfg.MarginCoin, _cfg.MarginMode, "pos_loss", holdSide, formatted, oid, ct).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                AddLogUnsafe("WARN", $"{st.Symbol} 自动移损 ({reason} -> {formatted}) 下单失败: {ex.Message}");
                return;
            }

            foreach (var old in existingLosses.Where(o => o.OrderId != res.OrderId))
            {
                try { await _client.CancelPlanOrderAsync(st.Symbol, _cfg.ProductType, old.PlanType, old.OrderId, ct).ConfigureAwait(false); }
                catch { }
                _planOrders.RemoveAll(o => o.OrderId == old.OrderId);
            }
            _planOrders.RemoveAll(o => o.OrderId == res.OrderId);
            _planOrders.Add(new PlanOrder
            {
                OrderId = res.OrderId,
                ClientOid = oid,
                Symbol = st.Symbol,
                PlanType = "pos_loss",
                PosSide = holdSide is "buy" or "sell" ? "net" : p.Side,
                TriggerPriceRaw = formatted
            });
            p.ProtectiveStopVerified = true;
        }

        var prevStop = p.Stop;
        p.Stop = aligned;
        p.LastRatchetUtc = nowUtc.ToString("O");
        p.StopEffectiveBarTs = CurrentPeriodStartMsUnsafe(nowUtc);
        AppendJournalUnsafe(new TradeJournalEntry(nowUtc.ToString("O"), st.Symbol, "tpsl", p.Side, p.Mode, p.Size, p.Entry, aligned, 0, reason, IsDryModeUnsafe()));
        AddLogUnsafe("INFO", $"{st.Symbol} 动态移损 ({reason}): {prevStop:G6} -> {formatted} (peak={peak:G6}, mark={mark:G6}, 1R={rDist:G5})");
    }

    private void MergeOrCreatePositionUnsafe(SymbolRuntimeState st, PositionSide side, double qty, double entry, double stop, double tp, string mode, double fee, bool autoManage, bool manualOrigin, long barTs)
    {
        if (st.Position is null)
        {
            st.Position = new ManagedPositionState
            {
                Symbol = st.Symbol,
                Side = side.ToApiString(),
                Size = qty,
                Entry = entry,
                Stop = stop,
                Tp = tp,
                Peak = entry,
                InitialStopDist = entry > 0 && stop > 0 ? Math.Abs(entry - stop) : 0,
                Mode = mode,
                EntryBarTs = barTs,
                FeeCost = fee,
                AutoManage = autoManage,
                ManualOrigin = manualOrigin,
                EntryAtUtc = DateTime.UtcNow.ToString("O")
            };
        }
        else
        {
            var newSize = st.Position.Size + qty;
            st.Position.Entry = (st.Position.Entry * st.Position.Size + entry * qty) / newSize;
            st.Position.Size = newSize;
            st.Position.FeeCost += fee;
            if (stop > 0)
            {
                st.Position.Stop = stop;
                if (st.Position.InitialStopDist <= 0 && st.Position.Entry > 0)
                {
                    st.Position.InitialStopDist = Math.Abs(st.Position.Entry - stop);
                }
            }
            if (tp > 0) st.Position.Tp = tp;
            st.Position.AutoManage = autoManage;
        }
    }

    private void PrepareSymbolUnsafe(string sym)
    {
        if (!_bars.TryGetValue(sym, out var bars) || bars.Count == 0) return;
        var useLssb = IsLssbForSymbolUnsafe(sym);
        IPreparedStrategy prep = useLssb
            ? PreparedLssb.Prepare(bars, _cfg.BarInterval, _cfg.Strategy)
            : PreparedLeader.Prepare(bars, _cfg.BarInterval, _cfg.Leader);
        _prepared[sym] = prep;
        _telemetry[sym] = prep.BuildTelemetry(_cfg.BarInterval, MarkPriceUnsafe(sym));
    }

    private bool UpdateRiskBreakersUnsafe(double equity, DateTime nowUtc)
    {
        if (equity <= 0) return _state.Halted;
        var ymd = nowUtc.ToString("yyyy-MM-dd");
        if (_state.DayYmd != ymd)
        {
            _state.DayYmd = ymd;
            _state.DayStartEquity = equity;
            if (_state.Halted && _state.HaltReason == "daily_loss" && _state.HaltUntilMs == 0)
            {
                _state.ClearHalt();
                AddLogUnsafe("INFO", "新 UTC 日开始，自动清除单日亏损冷却停机");
            }
        }
        var nowMs = new DateTimeOffset(nowUtc).ToUnixTimeMilliseconds();
        if (_state.Halted && _state.HaltUntilMs > 0 && nowMs >= _state.HaltUntilMs)
        {
            _state.ClearHalt();
            _state.DayStartEquity = equity;
            AddLogUnsafe("INFO", $"冷静期结束，恢复开仓并将日内基准重置为 {equity:F2} USDT");
        }
        if (equity > _state.EquityPeak) _state.EquityPeak = equity;
        if (_state.DayStartEquity <= 0) _state.DayStartEquity = equity;
        if (_state.Halted) return true;

        if (_cfg.DailyLossPct > 0 && _state.DayStartEquity > 0 &&
            (_state.DayStartEquity - equity) / _state.DayStartEquity >= _cfg.DailyLossPct)
        {
            var untilMs = _cfg.LossCooloffMin > 0 ? nowMs + _cfg.LossCooloffMin * 60_000L : 0L;
            _state.SetHalt("daily_loss", untilMs);
            AddLogUnsafe("WARN", $"触发单日亏损保护 ({_cfg.DailyLossPct:P1})：当前 {equity:F2} < 基准 {_state.DayStartEquity:F2}，停止新开仓");
            return true;
        }

        if (_cfg.MaxDdPct > 0 && _state.EquityPeak > 0 &&
            (_state.EquityPeak - equity) / _state.EquityPeak >= _cfg.MaxDdPct)
        {
            _state.SetHalt("drawdown", 0);
            AddLogUnsafe("WARN", $"触发最大回撤熔断 ({_cfg.MaxDdPct:P1})：净值 {equity:F2} 距峰值 {_state.EquityPeak:F2}，请人工复核后解除");
            return true;
        }
        return false;
    }

    private double CurrentEquityUnsafe()
    {
        if (!IsDryModeUnsafe() && _lastAccount is not null && _lastAccount.Equity > 0)
        {
            return _lastAccount.Equity;
        }
        var upnl = _state.Symbols.Values
            .Where(s => s.Position is not null)
            .Sum(s => s.Position!.UnrealizedPnl(MarkPriceUnsafe(s.Symbol)));
        return Math.Max(0, _state.DryCash + upnl);
    }

    private int OpenPositionsCountUnsafe() =>
        _state.Symbols.Values.Count(s => s.Position is not null);

    private double TotalOpenNotionalUnsafe() =>
        _state.Symbols.Values.Where(s => s.Position is not null)
            .Sum(s => s.Position!.Notional(MarkPriceUnsafe(s.Symbol)));

    private double SymOpenNotionalUnsafe(string sym) =>
        _state.Symbols.TryGetValue(sym, out var st) && st.Position is not null
            ? st.Position.Notional(MarkPriceUnsafe(sym))
            : 0;

    private double MarkPriceUnsafe(string sym)
    {
        if (_tickers.TryGetValue(sym, out var t) && t.MarkPrice > 0) return t.MarkPrice;
        if (_bars.TryGetValue(sym, out var b) && b.Count > 0) return b[^1].Close;
        return 0;
    }

    private SymbolRule GetRuleOrDefaultUnsafe(string sym) =>
        _rules.TryGetValue(sym, out var r) ? r : new SymbolRule { Symbol = sym };

    private bool IsDryModeUnsafe() =>
        !string.Equals(_cfg.TradingMode, "live", StringComparison.OrdinalIgnoreCase) || !_client.IsConfigured;

    private bool IsEngineStopManagedUnsafe(ManagedPositionState p) =>
        IsDryModeUnsafe() || p.AutoManage;

    private string GetSymbolRoleUnsafe(string sym) =>
        _cfg.Symbols.FirstOrDefault(s => string.Equals(s.Symbol, sym, StringComparison.OrdinalIgnoreCase))?.EngineRole ?? string.Empty;

    private bool IsLssbForSymbolUnsafe(string sym)
    {
        var role = GetSymbolRoleUnsafe(sym);
        if (string.Equals(role, "lssb", StringComparison.OrdinalIgnoreCase)) return true;
        if (role is "leader_long" or "leader_short") return false;
        return !_cfg.IsLeaderStrategy;
    }

    private static bool RoleAllowsSignalSide(string? role, PositionSide side)
    {
        if (side == PositionSide.Flat) return false;
        return (role ?? string.Empty).Trim().ToLowerInvariant() switch
        {
            "leader_long" => side == PositionSide.Long,
            "leader_short" => side == PositionSide.Short,
            _ => true
        };
    }

    private int RequiredWarmupBarsForSymbolUnsafe(string sym) =>
        IsLssbForSymbolUnsafe(sym)
            ? PreparedLssb.RequiredWarmupBars(_cfg.BarInterval, _cfg.Strategy)
            : PreparedLeader.RequiredWarmupBars(_cfg.BarInterval, _cfg.Leader);

    private int MaxRequiredWarmupBarsUnsafe()
    {
        var maxNeed = RequiredWarmupBarsUnsafe();
        foreach (var s in _cfg.Symbols)
        {
            var n = RequiredWarmupBarsForSymbolUnsafe(s.Symbol);
            if (n > maxNeed) maxNeed = n;
        }
        return maxNeed;
    }

    private int RequiredWarmupBarsUnsafe() =>
        _cfg.IsLeaderStrategy
            ? PreparedLeader.RequiredWarmupBars(_cfg.BarInterval, _cfg.Leader)
            : PreparedLssb.RequiredWarmupBars(_cfg.BarInterval, _cfg.Strategy);

    private double EffectiveLeaderRiskPctUnsafe(long nowMs) =>
        _cfg.Leader.LossStreakTrigger > 0 && _state.LeaderRiskThrottleUntilMs > nowMs
            ? _cfg.RiskPct * _cfg.Leader.LossStreakRiskMult
            : _cfg.RiskPct;

    private double EffectiveSignalRiskPctUnsafe(LssbSignal sig, long nowMs) =>
        sig.Mode.StartsWith("leader_", StringComparison.OrdinalIgnoreCase)
            ? EffectiveLeaderRiskPctUnsafe(nowMs)
            : _cfg.RiskPct;

    private void RecordClosedPositionStreakUnsafe(ManagedPositionState closedPos, double netPnl, long nowMs)
    {
        if (closedPos.ManualOrigin || !closedPos.Mode.StartsWith("leader_", StringComparison.OrdinalIgnoreCase))
            return;

        if (netPnl < 0)
        {
            _state.LeaderLossStreak++;
            var trig = _cfg.Leader.LossStreakTrigger;
            if (trig > 0 && _state.LeaderLossStreak >= trig)
            {
                var hours = Math.Max(1, _cfg.Leader.LossStreakHours);
                _state.LeaderRiskThrottleUntilMs = nowMs + hours * HourMs;
                var effPct = _cfg.RiskPct * _cfg.Leader.LossStreakRiskMult;
                AddLogUnsafe("WARN", $"龙头轨道连续亏损 {_state.LeaderLossStreak} 笔（{closedPos.Symbol} {netPnl:+0.00;-0.00;0.00}U），未来 {hours}h 新开龙头单风险自动降档至 {effPct:P2}（主流 LSSB 轨道保持 {_cfg.RiskPct:P2}）");
            }
        }
        else
        {
            _state.LeaderLossStreak = 0;
        }
    }

    private static bool IsLssbModeTag(string? mode) =>
        mode is "breakout_long" or "breakout_short" or "trap_long" or "trap_short";

    private IPreparedStrategy? ResolveExitStrategyForPositionUnsafe(string sym, ManagedPositionState p, List<Candle> bars)
    {
        _prepared.TryGetValue(sym, out var prep);
        if (IsLssbModeTag(p.Mode))
        {
            return prep is PreparedLssb ? prep : PreparedLssb.Prepare(bars, _cfg.BarInterval, _cfg.Strategy);
        }
        if (p.Mode.StartsWith("leader_", StringComparison.OrdinalIgnoreCase))
        {
            return prep is PreparedLeader ? prep : PreparedLeader.Prepare(bars, _cfg.BarInterval, _cfg.Leader);
        }
        return prep;
    }

    private int CooldownBarsForPositionUnsafe(ManagedPositionState p, string role)
    {
        var useLssb = IsLssbModeTag(p.Mode) || (!p.Mode.StartsWith("leader_", StringComparison.OrdinalIgnoreCase) &&
                      (string.Equals(role, "lssb", StringComparison.OrdinalIgnoreCase) || !_cfg.IsLeaderStrategy));
        if (!useLssb) return _cfg.Leader.CooldownBars;
        var barMs = PreparedLssb.ParseBarIntervalMs(_cfg.BarInterval);
        var scale = Math.Max(1, (int)(HourMs / barMs));
        return _cfg.Strategy.CooldownHours * scale;
    }

    private int MaxHoldBarsForPositionUnsafe(ManagedPositionState p, string role)
    {
        var useLssb = IsLssbModeTag(p.Mode) || (!p.Mode.StartsWith("leader_", StringComparison.OrdinalIgnoreCase) &&
                      (string.Equals(role, "lssb", StringComparison.OrdinalIgnoreCase) || !_cfg.IsLeaderStrategy));
        if (!useLssb) return _cfg.Leader.MaxHoldBars;
        var barMs = PreparedLssb.ParseBarIntervalMs(_cfg.BarInterval);
        var scale = Math.Max(1, (int)(HourMs / barMs));
        return _cfg.Strategy.MaxHoldHours * scale;
    }

    private static void ApplyCooldownUnsafe(SymbolRuntimeState st, int barsTarget, long nowMs, long barMs)
    {
        st.CooldownBars = Math.Max(0, barsTarget);
        st.CooldownUntilMs = barsTarget > 0 && barMs > 0 ? nowMs + barsTarget * barMs : 0;
    }

    private void RefreshTimestampCooldownsUnsafe(long nowMs, long barMs)
    {
        if (barMs <= 0) return;
        foreach (var st in _state.Symbols.Values)
        {
            if (st.CooldownUntilMs <= 0) continue;
            if (nowMs >= st.CooldownUntilMs)
            {
                st.CooldownUntilMs = 0;
                st.CooldownBars = 0;
            }
            else
            {
                st.CooldownBars = Math.Max(1, (int)Math.Ceiling((st.CooldownUntilMs - nowMs) / (double)barMs));
            }
        }
    }

    private long CurrentPeriodStartMsUnsafe(DateTime nowUtc)
    {
        var barMs = PreparedLssb.ParseBarIntervalMs(_cfg.BarInterval);
        var nowMs = new DateTimeOffset(nowUtc).ToUnixTimeMilliseconds();
        return nowMs - (((nowMs % barMs) + barMs) % barMs);
    }

    private async Task<double> TryResolveFillPriceAsync(string sym, string? orderId, string? clientOid, double fallbackPx, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(orderId) && string.IsNullOrEmpty(clientOid)) return fallbackPx;
        try
        {
            var detail = await _client.GetOrderDetailAsync(sym, _cfg.ProductType, orderId, clientOid, ct).ConfigureAwait(false);
            if (detail is { AvgPrice: > 0 }) return detail.AvgPrice;
        }
        catch
        {
            // Fall back to real-time mark price if detail indexing lags
        }
        return fallbackPx;
    }

    public static TimeSpan ComputeNextAlignedScanDelay(DateTime nowUtc, int intervalMin)
    {
        var stepMs = Math.Max(1, intervalMin) * 60_000L;
        var leadMs = stepMs >= 120_000L ? 25_000L : 0L;
        var nowMs = new DateTimeOffset(nowUtc).ToUnixTimeMilliseconds();
        var nextBoundaryMs = ((nowMs / stepMs) + 1) * stepMs;
        var targetMs = nextBoundaryMs - leadMs;
        if (targetMs <= nowMs + 2_000L)
        {
            targetMs += stepMs;
        }
        return TimeSpan.FromMilliseconds(targetMs - nowMs);
    }

    internal static int EvaluateCompleted4hTrend(IReadOnlyList<Candle> rawCandles, long nowMs)
    {
        const long h4 = 14_400_000L;
        var periodStart = nowMs - (((nowMs % h4) + h4) % h4);
        var closed = rawCandles
            .Where(c => c.Ts < periodStart && c.Close > 0)
            .GroupBy(c => c.Ts)
            .Select(g => g.Last())
            .OrderBy(c => c.Ts)
            .ToList();
        if (closed.Count < 55) return 0;
        var closes = closed.Select(c => c.Close).ToArray();
        var (ef, efOk) = PreparedLssb.EmaSeries(closes, 18);
        var (es, esOk) = PreparedLssb.EmaSeries(closes, 54);
        var i = closes.Length - 1;
        if (!efOk[i] || !efOk[i - 1] || !esOk[i]) return 0;
        if (closes[i] > ef[i] && ef[i] > es[i] && ef[i] >= ef[i - 1]) return 1;
        if (closes[i] < ef[i] && ef[i] < es[i] && ef[i] <= ef[i - 1]) return -1;
        return 0;
    }

    private int CooldownBarsTarget()
    {
        if (_cfg.IsLeaderStrategy) return _cfg.Leader.CooldownBars;
        var barMs = PreparedLssb.ParseBarIntervalMs(_cfg.BarInterval);
        var scale = Math.Max(1, (int)(HourMs / barMs));
        return _cfg.Strategy.CooldownHours * scale;
    }

    private int MaxHoldBarsTarget()
    {
        if (_cfg.IsLeaderStrategy) return _cfg.Leader.MaxHoldBars;
        var barMs = PreparedLssb.ParseBarIntervalMs(_cfg.BarInterval);
        var scale = Math.Max(1, (int)(HourMs / barMs));
        return _cfg.Strategy.MaxHoldHours * scale;
    }

    private async Task EnsureLeverageLiveLockedAsync(string sym, CancellationToken ct) =>
        await EnsureLeverageForModeAsync(sym, _cfg, _posMode, ct, gateHeld: true).ConfigureAwait(false);

    private async Task EnsureLeverageForModeAsync(string sym, RuntimeConfig cfg, string posMode, CancellationToken ct, bool gateHeld)
    {
        SymbolRule? rule;
        if (gateHeld)
        {
            _rules.TryGetValue(sym, out rule);
        }
        else
        {
            await _gate.WaitAsync(ct).ConfigureAwait(false);
            try
            {
                _rules.TryGetValue(sym, out rule);
            }
            finally
            {
                _gate.Release();
            }
        }
        var targetLev = rule is { MaxLever: > 0 } ? Math.Min(cfg.Leverage, rule.MaxLever) : cfg.Leverage;
        var isOneWay = string.Equals(posMode, "one_way_mode", StringComparison.OrdinalIgnoreCase);
        var holdSides = isOneWay ? new[] { "" } : ["long", "short"];
        foreach (var hs in holdSides)
        {
            var res = await _client.SetLeverageAsync(sym, cfg.ProductType, cfg.MarginCoin, targetLev, hs, ct).ConfigureAwait(false);
            res.VerifyOrThrow(targetLev);
        }
    }

    private (string Side, string TradeSide, bool ReduceOnly) ResolveOrderSides(PositionSide dir, bool closing)
    {
        var isOneWay = string.Equals(_posMode, "one_way_mode", StringComparison.OrdinalIgnoreCase);
        if (!isOneWay)
        {
            return dir == PositionSide.Long
                ? ("buy", closing ? "close" : "open", closing)
                : ("sell", closing ? "close" : "open", closing);
        }
        return dir == PositionSide.Long
            ? (closing ? "sell" : "buy", string.Empty, closing)
            : (closing ? "buy" : "sell", string.Empty, closing);
    }

    private string HoldSideForPos(PositionSide dir)
    {
        var isOneWay = string.Equals(_posMode, "one_way_mode", StringComparison.OrdinalIgnoreCase);
        if (!isOneWay) return dir.ToApiString();
        return dir == PositionSide.Long ? "buy" : "sell";
    }

    private bool PlanMatchesPosSide(PlanOrder o, PositionSide side)
    {
        var ps = o.PosSide.Trim().ToLowerInvariant();
        if (ps == side.ToApiString()) return true;
        return ps == "net" && string.Equals(_posMode, "one_way_mode", StringComparison.OrdinalIgnoreCase);
    }

    private bool StopTriggeredUnsafe(ManagedPositionState p, Candle? curr, double mark, bool isNewBar)
    {
        if (p.Stop <= 0) return false;
        var isDry = IsDryModeUnsafe();
        if (!isDry)
        {
            if (mark <= 0) return false;
            // When Bitget whole-position mark_price pos_loss is verified on exchange,
            // only fire software market-close as a disaster backstop (>=0.8% past stop).
            if (_cfg.ExchangeStopLoss && p.ProtectiveStopVerified)
            {
                return p.SideEnum switch
                {
                    PositionSide.Long => mark <= p.Stop * 0.992,
                    PositionSide.Short => mark >= p.Stop * 1.008,
                    _ => false
                };
            }
            return p.SideEnum switch
            {
                PositionSide.Long => mark <= p.Stop,
                PositionSide.Short => mark >= p.Stop,
                _ => false
            };
        }

        var minWickTs = Math.Max(p.EntryBarTs, p.StopEffectiveBarTs);
        var wick = isNewBar && curr is not null && !p.ManualOrigin && curr.Ts >= minWickTs;
        return p.SideEnum switch
        {
            PositionSide.Long => (mark > 0 && mark <= p.Stop) || (wick && curr!.Low <= p.Stop),
            PositionSide.Short => (mark > 0 && mark >= p.Stop) || (wick && curr!.High >= p.Stop),
            _ => false
        };
    }

    private static bool TpTriggeredUnsafe(ManagedPositionState p, double mark)
    {
        if (p.Tp <= 0 || mark <= 0) return false;
        return p.SideEnum == PositionSide.Long ? mark >= p.Tp : mark <= p.Tp;
    }

    private static void UpdatePositionPeakUnsafe(ManagedPositionState p, Candle? curr, double mark)
    {
        if (p.Peak <= 0) p.Peak = p.Entry;
        void TryBest(double px)
        {
            if (px <= 0) return;
            if ((p.SideEnum == PositionSide.Long && px > p.Peak) || (p.SideEnum == PositionSide.Short && px < p.Peak))
                p.Peak = px;
        }
        TryBest(mark);
        if (curr is not null && !p.ManualOrigin && curr.Ts >= p.EntryBarTs)
        {
            TryBest(p.SideEnum == PositionSide.Long ? curr.High : curr.Low);
        }
    }

    private static List<Candle> MergeDedupeCandles(List<Candle> existing, List<Candle> incoming, string gran, DateTime nowUtc, int maxKeep)
    {
        var byTs = new Dictionary<long, Candle>(existing.Count + incoming.Count);
        foreach (var c in existing) byTs[c.Ts] = c;
        foreach (var c in incoming) byTs[c.Ts] = c;

        var barMs = PreparedLssb.ParseBarIntervalMs(gran);
        var nowMs = new DateTimeOffset(nowUtc).ToUnixTimeMilliseconds();
        var periodStart = nowMs - (((nowMs % barMs) + barMs) % barMs);

        var sorted = byTs.Values.Where(c => c.Ts < periodStart).OrderBy(c => c.Ts).ToList();
        if (maxKeep > 0 && sorted.Count > maxKeep)
        {
            sorted = sorted.GetRange(sorted.Count - maxKeep, maxKeep);
        }
        return sorted;
    }

    private static long NextBarOpenTs(long barOpenTs, string gran) => barOpenTs + PreparedLssb.ParseBarIntervalMs(gran);

    private static string BuildOpenClientOid(string symbol, PositionSide side, long barTs) =>
        $"PAO-{OidSymbol(symbol)}-{SideTag(side)}-{barTs / 1000}";

    internal static string PickAccountQuerySymbol(IEnumerable<string> symbols)
    {
        foreach (var s in symbols)
        {
            if (!string.IsNullOrWhiteSpace(s) && s.All(ch => ch < 128))
            {
                return s;
            }
        }
        return "BTCUSDT";
    }

    internal static string OidSymbol(string symbol)
    {
        var s = symbol.ToUpperInvariant().EndsWith("USDT", StringComparison.Ordinal) ? symbol[..^4] : symbol;
        var isAsciiAlnum = s.Length > 0 && s.All(ch => (ch >= 'A' && ch <= 'Z') || (ch >= '0' && ch <= '9'));
        if (isAsciiAlnum)
        {
            return s.Length > 8 ? s[..8] : s;
        }
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(symbol.Trim().ToUpperInvariant()));
        return "U" + Convert.ToHexString(hash)[..7];
    }

    private static string SideTag(PositionSide side) => side switch
    {
        PositionSide.Long => "L",
        PositionSide.Short => "S",
        _ => "F"
    };

    private async Task NoteRateLimitAsync()
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            _rateLimitedUntilUtc = DateTime.UtcNow.AddSeconds(5);
            AddLogUnsafe("WARN", "触发 Bitget 429 频控，自动退避 5 秒");
            RebuildSnapshotUnsafe();
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task RecordErrorAsync(string msg)
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            _lastError = msg;
            AddLogUnsafe("ERROR", msg);
            RebuildSnapshotUnsafe();
        }
        finally
        {
            _gate.Release();
        }
    }

    private void AddLogUnsafe(string level, string msg)
    {
        _logs.Add(new EngineLogEntry(DateTime.UtcNow.ToString("O"), level, msg));
        if (_logs.Count > 350) _logs.RemoveRange(0, _logs.Count - 300);
    }

    private void AppendJournalUnsafe(TradeJournalEntry entry)
    {
        var tagged = string.IsNullOrWhiteSpace(entry.PlanTag) || entry.PlanTag != _cfg.PlanTag
            ? entry with { PlanTag = _cfg.PlanTag }
            : entry;
        _journal.Add(tagged);
        if (_journal.Count > 250) _journal.RemoveRange(0, _journal.Count - 200);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_journalPath)!);
            File.AppendAllText(_journalPath, JsonSerializer.Serialize(tagged, JournalJsonOpts) + Environment.NewLine);
        }
        catch { }
    }

    private void LoadJournalTail()
    {
        if (!File.Exists(_journalPath)) return;
        try
        {
            foreach (var line in File.ReadLines(_journalPath).TakeLast(200))
            {
                if (string.IsNullOrWhiteSpace(line)) continue;
                var entry = JsonSerializer.Deserialize<TradeJournalEntry>(line, JournalJsonOpts);
                if (entry is not null) _journal.Add(entry);
            }
        }
        catch { }
    }

    private void RebuildSnapshotUnsafe()
    {
        var creds = _client.CurrentCredentials;
        var equity = CurrentEquityUnsafe();
        var totalOpen = TotalOpenNotionalUnsafe();
        var upnl = _state.Symbols.Values.Where(s => s.Position is not null).Sum(s => s.Position!.UnrealizedPnl(MarkPriceUnsafe(s.Symbol)));
        var dayStart = _state.DayStartEquity > 0 ? _state.DayStartEquity : equity;
        var peak = Math.Max(_state.EquityPeak, equity);
        var ddPct = peak > 0 ? Math.Max(0.0, (peak - equity) / peak * 100.0) : 0;

        string status;
        if (_state.Halted) status = "halted";
        else if (string.Equals(_cfg.TradingMode, "dry_run", StringComparison.OrdinalIgnoreCase)) status = "dry_run";
        else if (!creds.IsConfigured) status = "live_wait_keys";
        else status = "live";

        var symDtos = new List<SymbolDashboardDto>(_cfg.Symbols.Count);
        foreach (var toggle in _cfg.Symbols)
        {
            var st = _state.GetOrCreateSymbol(toggle.Symbol);
            _telemetry.TryGetValue(toggle.Symbol, out var tel);
            tel ??= new SymbolTelemetry { StrategyType = _cfg.StrategyType, NeedBars = RequiredWarmupBarsUnsafe() };
            _tickers.TryGetValue(toggle.Symbol, out var tk);
            _rules.TryGetValue(toggle.Symbol, out var rl);
            var warmupPct = tel.NeedBars > 0 ? Math.Min(100.0, Math.Round((double)tel.BarsCount / tel.NeedBars * 100.0, 1)) : 0;
            symDtos.Add(new SymbolDashboardDto
            {
                Symbol = toggle.Symbol,
                EngineRole = toggle.EngineRole,
                Enabled = toggle.Enabled,
                Pinned = toggle.Pinned,
                LastPrice = MarkPriceUnsafe(toggle.Symbol),
                Change24h = tk?.Change24h ?? 0,
                Volume24hUsdt = tk?.UsdtVolume24h ?? 0,
                CooldownBars = st.CooldownBars,
                WarmupPct = warmupPct,
                Telemetry = tel,
                Rule = rl
            });
        }

        var posDtos = new List<PositionDashboardDto>();
        foreach (var st in _state.Symbols.Values.Where(s => s.Position is not null).OrderBy(s => s.Symbol))
        {
            var p = st.Position!;
            var mark = MarkPriceUnsafe(st.Symbol);
            if (mark <= 0) mark = p.Entry;
            var notional = p.Notional(mark);
            var posUpnl = p.UnrealizedPnl(mark);
            var margin = notional / Math.Max(1, _cfg.Leverage);
            posDtos.Add(new PositionDashboardDto
            {
                Symbol = st.Symbol,
                Side = p.Side,
                Size = p.Size,
                Entry = p.Entry,
                Mark = mark,
                NotionalUsdt = Math.Round(notional, 2),
                NotionalMult = equity > 0 ? Math.Round(notional / equity, 2) : 0,
                UnrealizedPl = Math.Round(posUpnl, 2),
                RoePct = margin > 0 ? Math.Round(posUpnl / margin * 100.0, 2) : 0,
                Stop = p.Stop,
                Tp = p.Tp,
                Peak = p.Peak,
                StopDistPct = p.Entry > 0 && p.Stop > 0 ? Math.Round(Math.Abs(p.Entry - p.Stop) / p.Entry * 100.0, 2) : 0,
                Mode = p.Mode,
                AutoManage = p.AutoManage,
                ManualOrigin = p.ManualOrigin,
                BarsSinceEntry = p.BarsSinceEntry,
                ProtectiveStopVerified = p.ProtectiveStopVerified,
                EntryAtUtc = p.EntryAtUtc
            });
        }

        var pendingDtos = IsDryModeUnsafe()
            ? _state.DryLimitOrders.Select(d => new PendingOrder
            {
                OrderId = d.OrderId, Symbol = d.Symbol, Side = d.Side, OrderType = "limit(dry)",
                Price = d.Price.ToString("G6", CultureInfo.InvariantCulture),
                Size = d.Qty.ToString("G6", CultureInfo.InvariantCulture),
                Status = "live", CreatedTime = d.CreatedAtUtc
            }).ToList()
            : [.. _pendingOrders];

        var snap = new DashboardSnapshot
        {
            PlanTag = _cfg.PlanTag,
            GeneratedAtUtc = DateTime.UtcNow.ToString("O"),
            EngineStatus = status,
            TradingMode = _cfg.TradingMode,
            PosMode = IsDryModeUnsafe() ? "dry_run" : _posMode,
            PapTrading = creds.PapTrading,
            CredentialsConfigured = creds.IsConfigured,
            MaskedApiKey = BitgetCredentials.MaskSecret(creds.ApiKey),
            BaseUrl = creds.NormalizedBaseUrl,
            LastError = _lastError,
            LastLeaderScanUtc = _lastLeaderScanUtc,
            MarketBullPct = Math.Round(_lastMarketBullFrac * 100.0, 1),
            Btc4hTrend = _lastBtc4hTrend,
            Account = new AccountSummaryDto
            {
                Equity = Math.Round(equity, 2),
                Available = Math.Round(!IsDryModeUnsafe() && _lastAccount is not null ? _lastAccount.Available : equity - totalOpen / Math.Max(1, _cfg.Leverage), 2),
                UnrealizedPl = Math.Round(upnl, 2),
                DayStartEquity = Math.Round(dayStart, 2),
                TodayPnl = Math.Round(equity - dayStart, 2),
                TodayPnlPct = dayStart > 0 ? Math.Round((equity - dayStart) / dayStart * 100.0, 2) : 0,
                EquityPeak = Math.Round(peak, 2),
                DrawdownPct = Math.Round(ddPct, 2),
                TotalOpenNotional = Math.Round(totalOpen, 2),
                TotalNotionalMult = equity > 0 ? Math.Round(totalOpen / equity, 2) : 0,
                MaxTotalNotional = _cfg.MaxTotalNotional,
                MaxSymbolNotional = _cfg.MaxSymbolNotional,
                MaxOpenPositions = _cfg.MaxOpenPositions,
                OpenPositionsCount = OpenPositionsCountUnsafe(),
                DailyLossPct = _cfg.DailyLossPct,
                MaxDdPct = _cfg.MaxDdPct,
                Halted = _state.Halted,
                HaltReason = _state.HaltReason,
                HaltAtUtc = _state.HaltAtUtc,
                HaltUntilMs = _state.HaltUntilMs,
                LeaderLossStreak = _state.LeaderLossStreak,
                LeaderRiskThrottleUntilMs = _state.LeaderRiskThrottleUntilMs,
                EffectiveLeaderRiskPct = Math.Round(EffectiveLeaderRiskPctUnsafe(new DateTimeOffset(_utcNow()).ToUnixTimeMilliseconds()), 6)
            },
            Config = _cfg.Clone(),
            Symbols = symDtos,
            Positions = posDtos,
            PendingOrders = pendingDtos,
            PlanOrders = [.. _planOrders],
            Journal = _journal.TakeLast(80).Reverse().ToList(),
            Logs = _logs.TakeLast(120).Reverse().ToList()
        };

        _snapshot = snap;
        SnapshotUpdated?.Invoke(snap);
    }
}
