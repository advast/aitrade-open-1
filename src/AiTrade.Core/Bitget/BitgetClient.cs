using System.Globalization;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace AiTrade.Core.Bitget;

public interface IBitgetClient
{
    BitgetCredentials CurrentCredentials { get; }
    bool IsConfigured { get; }
    void UpdateCredentials(BitgetCredentials credentials);

    Task<List<Candle>> GetCandlesAsync(string symbol, string productType, string granularity, int limit, long startTime = 0, long endTime = 0, CancellationToken ct = default);
    Task<List<Candle>> GetHistoryCandlesAsync(string symbol, string productType, string granularity, int limit, long endTime, CancellationToken ct = default);
    Task<TickerInfo> GetTickerAsync(string symbol, string productType, CancellationToken ct = default);
    Task<List<TickerInfo>> GetAllTickersAsync(string productType, CancellationToken ct = default);
    Task<SymbolRule> GetSymbolRuleAsync(string symbol, string productType, CancellationToken ct = default);
    Task<List<SymbolRule>> GetAllSymbolRulesAsync(string productType, CancellationToken ct = default);

    Task<AccountInfo> GetAccountAsync(string symbol, string productType, string marginCoin, CancellationToken ct = default);
    Task<List<ExchangePosition>> GetSinglePositionAsync(string symbol, string productType, string marginCoin, CancellationToken ct = default);
    Task<List<ExchangePosition>> GetAllPositionsAsync(string productType, string marginCoin, CancellationToken ct = default);
    Task SetMarginModeAsync(string symbol, string productType, string marginCoin, string marginMode, CancellationToken ct = default);
    Task<LeverageResult> SetLeverageAsync(string symbol, string productType, string marginCoin, int leverage, string holdSide, CancellationToken ct = default);

    Task<OrderResult> PlaceOrderAsync(BitgetOrderRequest request, CancellationToken ct = default);
    Task<OrderDetail?> GetOrderDetailAsync(string symbol, string productType, string? orderId, string? clientOid, CancellationToken ct = default);
    Task<List<PendingOrder>> GetPendingOrdersAsync(string productType, string? symbol = null, CancellationToken ct = default);
    Task CancelOrderAsync(string symbol, string productType, string orderId, CancellationToken ct = default);

    Task<OrderResult> PlacePosTpslAsync(string symbol, string productType, string marginCoin, string marginMode, string planType, string holdSide, string triggerPrice, string clientOid, CancellationToken ct = default);
    Task<List<PlanOrder>> GetPendingPlanOrdersAsync(string? symbol, string productType, string planType = "profit_loss", CancellationToken ct = default);
    Task CancelPlanOrderAsync(string symbol, string productType, string planType, string orderId, CancellationToken ct = default);
}

public sealed class BitgetException : Exception
{
    public int HttpStatus { get; }
    public string Code { get; }

    public BitgetException(string message, int httpStatus = 0, string code = "") : base(message)
    {
        HttpStatus = httpStatus;
        Code = code;
    }

    public bool IsRateLimit => HttpStatus == 429 || Code == "429";
    public bool IsOrderNotFound => Code is "40109" or "43001";
    public bool IsNoPositionClose => Code == "22002" || Message.Contains("22002", StringComparison.Ordinal) || Message.Contains("暂无仓位", StringComparison.Ordinal);
}

public sealed class BitgetClient : IBitgetClient, IDisposable
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private readonly Lock _credLock = new();
    private readonly HttpClient _http;
    private readonly bool _ownsHttp;
    private BitgetCredentials _creds;

    public BitgetClient(BitgetCredentials credentials, HttpClient? httpClient = null)
    {
        _creds = credentials;
        if (httpClient is not null)
        {
            _http = httpClient;
            _ownsHttp = false;
        }
        else
        {
            _http = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
            _ownsHttp = true;
        }
    }

    public BitgetCredentials CurrentCredentials
    {
        get
        {
            lock (_credLock) return _creds;
        }
    }

    public bool IsConfigured => CurrentCredentials.IsConfigured;

    public void UpdateCredentials(BitgetCredentials credentials)
    {
        lock (_credLock) _creds = credentials;
    }

    public void Dispose()
    {
        if (_ownsHttp) _http.Dispose();
    }

    internal static string ComputeSign(string secretKey, string timestamp, string method, string requestPath, string body)
    {
        var prehash = $"{timestamp}{method.ToUpperInvariant()}{requestPath}{body}";
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(secretKey));
        var hash = hmac.ComputeHash(Encoding.UTF8.GetBytes(prehash));
        return Convert.ToBase64String(hash);
    }

    private static string BuildSortedQuery(IReadOnlyDictionary<string, string>? parameters)
    {
        if (parameters is null || parameters.Count == 0) return string.Empty;
        var pairs = parameters
            .Where(kv => !string.IsNullOrEmpty(kv.Value))
            .OrderBy(kv => kv.Key, StringComparer.Ordinal)
            .Select(kv => $"{kv.Key}={Uri.EscapeDataString(kv.Value)}");
        return string.Join("&", pairs);
    }

    private async Task<JsonElement> SendAsync(
        HttpMethod method,
        string path,
        IReadOnlyDictionary<string, string>? queryParams,
        object? bodyObj,
        bool auth,
        CancellationToken ct)
    {
        var creds = CurrentCredentials;
        if (auth && !creds.IsConfigured)
        {
            throw new BitgetException("Bitget API 凭证未配置", 401, "NO_KEYS");
        }

        var query = method == HttpMethod.Get ? BuildSortedQuery(queryParams) : string.Empty;
        var requestPath = string.IsNullOrEmpty(query) ? path : $"{path}?{query}";
        var bodyStr = bodyObj is null ? string.Empty : JsonSerializer.Serialize(bodyObj, JsonOpts);
        var ts = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds().ToString(CultureInfo.InvariantCulture);

        using var req = new HttpRequestMessage(method, creds.NormalizedBaseUrl + requestPath);
        if (method != HttpMethod.Get && !string.IsNullOrEmpty(bodyStr))
        {
            req.Content = new StringContent(bodyStr, Encoding.UTF8, "application/json");
        }
        req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        req.Headers.TryAddWithoutValidation("locale", "zh-CN");
        if (creds.PapTrading != 0)
        {
            req.Headers.TryAddWithoutValidation("paptrading", "1");
        }

        if (auth)
        {
            var signBody = method == HttpMethod.Get ? string.Empty : bodyStr;
            var signPath = method == HttpMethod.Get ? Uri.UnescapeDataString(requestPath) : requestPath;
            var sign = ComputeSign(creds.SecretKey, ts, method.Method, signPath, signBody);
            req.Headers.TryAddWithoutValidation("ACCESS-KEY", creds.ApiKey);
            req.Headers.TryAddWithoutValidation("ACCESS-SIGN", sign);
            req.Headers.TryAddWithoutValidation("ACCESS-TIMESTAMP", ts);
            req.Headers.TryAddWithoutValidation("ACCESS-PASSPHRASE", creds.Passphrase);
        }

        HttpResponseMessage resp;
        try
        {
            resp = await _http.SendAsync(req, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            throw new BitgetException($"Bitget 网络请求异常: {ex.Message}", 0, "HTTP_ERR");
        }

        using (resp)
        {
            var raw = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            ApiResponse? wrapper;
            try
            {
                wrapper = JsonSerializer.Deserialize<ApiResponse>(raw, JsonOpts);
            }
            catch (JsonException)
            {
                throw new BitgetException($"Bitget 返回非 JSON ({(int)resp.StatusCode}): {raw}", (int)resp.StatusCode, "NON_JSON");
            }

            if (wrapper is null)
            {
                throw new BitgetException($"Bitget 空响应 ({(int)resp.StatusCode})", (int)resp.StatusCode, "EMPTY");
            }

            var okCode = string.IsNullOrEmpty(wrapper.Code) || wrapper.Code is "00000" or "0";
            if ((int)resp.StatusCode >= 400 || !okCode)
            {
                throw new BitgetException(
                    $"Bitget error status={(int)resp.StatusCode} code={wrapper.Code} msg={wrapper.Msg}",
                    (int)resp.StatusCode,
                    wrapper.Code);
            }

            return wrapper.Data.Clone();
        }
    }

    public async Task<List<Candle>> GetCandlesAsync(string symbol, string productType, string granularity, int limit, long startTime = 0, long endTime = 0, CancellationToken ct = default)
    {
        var q = new Dictionary<string, string>
        {
            ["symbol"] = symbol,
            ["productType"] = productType,
            ["granularity"] = granularity,
            ["limit"] = limit.ToString(CultureInfo.InvariantCulture)
        };
        if (startTime > 0) q["startTime"] = startTime.ToString(CultureInfo.InvariantCulture);
        if (endTime > 0) q["endTime"] = endTime.ToString(CultureInfo.InvariantCulture);

        var data = await SendAsync(HttpMethod.Get, "/api/v2/mix/market/candles", q, null, false, ct).ConfigureAwait(false);
        return ParseCandles(data);
    }

    public async Task<List<Candle>> GetHistoryCandlesAsync(string symbol, string productType, string granularity, int limit, long endTime, CancellationToken ct = default)
    {
        var q = new Dictionary<string, string>
        {
            ["symbol"] = symbol,
            ["productType"] = productType,
            ["granularity"] = granularity,
            ["limit"] = limit.ToString(CultureInfo.InvariantCulture)
        };
        if (endTime > 0) q["endTime"] = endTime.ToString(CultureInfo.InvariantCulture);

        var data = await SendAsync(HttpMethod.Get, "/api/v2/mix/market/history-candles", q, null, false, ct).ConfigureAwait(false);
        return ParseCandles(data);
    }

    private static List<Candle> ParseCandles(JsonElement data)
    {
        var list = new List<Candle>();
        if (data.ValueKind != JsonValueKind.Array) return list;
        foreach (var row in data.EnumerateArray())
        {
            if (row.ValueKind != JsonValueKind.Array || row.GetArrayLength() < 6) continue;
            var ts = ReadLong(row[0]);
            var o = ReadDouble(row[1]);
            var h = ReadDouble(row[2]);
            var l = ReadDouble(row[3]);
            var c = ReadDouble(row[4]);
            var v = ReadDouble(row[5]);
            if (ts > 0 && o > 0)
            {
                list.Add(new Candle(ts, o, h, l, c, v));
            }
        }
        return list;
    }

    private static long ReadLong(JsonElement el) => el.ValueKind switch
    {
        JsonValueKind.Number => el.GetInt64(),
        JsonValueKind.String => long.TryParse(el.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? v : 0,
        _ => 0
    };

    private static double ReadDouble(JsonElement el) => el.ValueKind switch
    {
        JsonValueKind.Number => el.GetDouble(),
        JsonValueKind.String => double.TryParse(el.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : 0,
        _ => 0
    };

    public async Task<TickerInfo> GetTickerAsync(string symbol, string productType, CancellationToken ct = default)
    {
        var q = new Dictionary<string, string> { ["symbol"] = symbol, ["productType"] = productType };
        var data = await SendAsync(HttpMethod.Get, "/api/v2/mix/market/ticker", q, null, false, ct).ConfigureAwait(false);
        if (data.ValueKind == JsonValueKind.Array)
        {
            var arr = JsonSerializer.Deserialize<List<TickerInfo>>(data, JsonOpts);
            if (arr is { Count: > 0 }) return arr[0];
        }
        else if (data.ValueKind == JsonValueKind.Object)
        {
            var t = JsonSerializer.Deserialize<TickerInfo>(data, JsonOpts);
            if (t is not null && t.LastPrice > 0) return t;
        }
        throw new BitgetException($"解析 {symbol} 行情失败", 0, "PARSE_TICKER");
    }

    public async Task<List<TickerInfo>> GetAllTickersAsync(string productType, CancellationToken ct = default)
    {
        var q = new Dictionary<string, string> { ["productType"] = productType };
        var data = await SendAsync(HttpMethod.Get, "/api/v2/mix/market/tickers", q, null, false, ct).ConfigureAwait(false);
        if (data.ValueKind != JsonValueKind.Array) return [];
        return JsonSerializer.Deserialize<List<TickerInfo>>(data, JsonOpts) ?? [];
    }

    public async Task<SymbolRule> GetSymbolRuleAsync(string symbol, string productType, CancellationToken ct = default)
    {
        var q = new Dictionary<string, string> { ["symbol"] = symbol, ["productType"] = productType };
        var data = await SendAsync(HttpMethod.Get, "/api/v2/mix/market/contracts", q, null, false, ct).ConfigureAwait(false);
        if (data.ValueKind == JsonValueKind.Array)
        {
            var list = JsonSerializer.Deserialize<List<SymbolRule>>(data, JsonOpts);
            var hit = list?.FirstOrDefault(x => string.Equals(x.Symbol, symbol, StringComparison.OrdinalIgnoreCase));
            if (hit is not null) return hit;
        }
        throw new BitgetException($"未找到合约规则: {symbol}", 404, "SYMBOL_NOT_FOUND");
    }

    public async Task<List<SymbolRule>> GetAllSymbolRulesAsync(string productType, CancellationToken ct = default)
    {
        var q = new Dictionary<string, string> { ["productType"] = productType };
        var data = await SendAsync(HttpMethod.Get, "/api/v2/mix/market/contracts", q, null, false, ct).ConfigureAwait(false);
        if (data.ValueKind != JsonValueKind.Array) return [];
        return JsonSerializer.Deserialize<List<SymbolRule>>(data, JsonOpts) ?? [];
    }

    public async Task<AccountInfo> GetAccountAsync(string symbol, string productType, string marginCoin, CancellationToken ct = default)
    {
        var q = new Dictionary<string, string>
        {
            ["symbol"] = symbol,
            ["productType"] = productType,
            ["marginCoin"] = marginCoin
        };
        var data = await SendAsync(HttpMethod.Get, "/api/v2/mix/account/account", q, null, true, ct).ConfigureAwait(false);
        return JsonSerializer.Deserialize<AccountInfo>(data, JsonOpts) ?? new AccountInfo();
    }

    public async Task<List<ExchangePosition>> GetSinglePositionAsync(string symbol, string productType, string marginCoin, CancellationToken ct = default)
    {
        var q = new Dictionary<string, string>
        {
            ["symbol"] = symbol,
            ["productType"] = productType,
            ["marginCoin"] = marginCoin
        };
        var data = await SendAsync(HttpMethod.Get, "/api/v2/mix/position/single-position", q, null, true, ct).ConfigureAwait(false);
        if (data.ValueKind != JsonValueKind.Array) return [];
        return JsonSerializer.Deserialize<List<ExchangePosition>>(data, JsonOpts) ?? [];
    }

    public async Task<List<ExchangePosition>> GetAllPositionsAsync(string productType, string marginCoin, CancellationToken ct = default)
    {
        var q = new Dictionary<string, string>
        {
            ["productType"] = productType,
            ["marginCoin"] = marginCoin
        };
        var data = await SendAsync(HttpMethod.Get, "/api/v2/mix/position/all-position", q, null, true, ct).ConfigureAwait(false);
        if (data.ValueKind != JsonValueKind.Array) return [];
        return JsonSerializer.Deserialize<List<ExchangePosition>>(data, JsonOpts) ?? [];
    }

    public async Task SetMarginModeAsync(string symbol, string productType, string marginCoin, string marginMode, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(marginMode)) return;
        var body = new Dictionary<string, string>
        {
            ["symbol"] = symbol,
            ["productType"] = productType,
            ["marginCoin"] = marginCoin,
            ["marginMode"] = marginMode
        };
        _ = await SendAsync(HttpMethod.Post, "/api/v2/mix/account/set-margin-mode", null, body, true, ct).ConfigureAwait(false);
    }

    public async Task<LeverageResult> SetLeverageAsync(string symbol, string productType, string marginCoin, int leverage, string holdSide, CancellationToken ct = default)
    {
        var body = new Dictionary<string, string>
        {
            ["symbol"] = symbol,
            ["productType"] = productType,
            ["marginCoin"] = marginCoin,
            ["leverage"] = leverage.ToString(CultureInfo.InvariantCulture)
        };
        if (!string.IsNullOrEmpty(holdSide))
        {
            body["holdSide"] = holdSide;
        }
        var data = await SendAsync(HttpMethod.Post, "/api/v2/mix/account/set-leverage", null, body, true, ct).ConfigureAwait(false);
        return JsonSerializer.Deserialize<LeverageResult>(data, JsonOpts) ?? new LeverageResult();
    }

    public async Task<OrderResult> PlaceOrderAsync(BitgetOrderRequest r, CancellationToken ct = default)
    {
        var otype = string.IsNullOrWhiteSpace(r.OrderType) ? "market" : r.OrderType.Trim().ToLowerInvariant();
        var body = new Dictionary<string, string>
        {
            ["symbol"] = r.Symbol,
            ["productType"] = r.ProductType,
            ["marginMode"] = r.MarginMode,
            ["marginCoin"] = r.MarginCoin,
            ["size"] = r.Size,
            ["side"] = r.Side,
            ["orderType"] = otype,
            ["force"] = "gtc"
        };
        if (otype == "limit" && !string.IsNullOrEmpty(r.Price)) body["price"] = r.Price;
        if (!string.IsNullOrEmpty(r.TradeSide)) body["tradeSide"] = r.TradeSide;
        if (!string.IsNullOrEmpty(r.ClientOid)) body["clientOid"] = r.ClientOid;
        if (r.ReduceOnly) body["reduceOnly"] = "YES";
        if (!string.IsNullOrEmpty(r.PresetStopLossPrice)) body["presetStopLossPrice"] = r.PresetStopLossPrice;
        if (!string.IsNullOrEmpty(r.PresetTakeProfitPrice)) body["presetStopSurplusPrice"] = r.PresetTakeProfitPrice;

        var data = await SendAsync(HttpMethod.Post, "/api/v2/mix/order/place-order", null, body, true, ct).ConfigureAwait(false);
        return JsonSerializer.Deserialize<OrderResult>(data, JsonOpts) ?? new OrderResult();
    }

    public async Task<OrderDetail?> GetOrderDetailAsync(string symbol, string productType, string? orderId, string? clientOid, CancellationToken ct = default)
    {
        var q = new Dictionary<string, string> { ["symbol"] = symbol, ["productType"] = productType };
        if (!string.IsNullOrEmpty(orderId)) q["orderId"] = orderId;
        else if (!string.IsNullOrEmpty(clientOid)) q["clientOid"] = clientOid;
        else throw new ArgumentException("orderId 或 clientOid 必须至少传一个");

        try
        {
            var data = await SendAsync(HttpMethod.Get, "/api/v2/mix/order/detail", q, null, true, ct).ConfigureAwait(false);
            if (data.ValueKind != JsonValueKind.Object) return null;
            var d = JsonSerializer.Deserialize<OrderDetail>(data, JsonOpts);
            if (d is null || (string.IsNullOrEmpty(d.OrderId) && string.IsNullOrEmpty(d.ClientOid))) return null;
            return d;
        }
        catch (BitgetException ex) when (ex.IsOrderNotFound)
        {
            return null;
        }
    }

    public async Task<List<PendingOrder>> GetPendingOrdersAsync(string productType, string? symbol = null, CancellationToken ct = default)
    {
        var q = new Dictionary<string, string> { ["productType"] = productType };
        if (!string.IsNullOrEmpty(symbol)) q["symbol"] = symbol;
        var data = await SendAsync(HttpMethod.Get, "/api/v2/mix/order/orders-pending", q, null, true, ct).ConfigureAwait(false);
        if (data.ValueKind != JsonValueKind.Object) return [];
        if (data.TryGetProperty("entrustedList", out var listEl) && listEl.ValueKind == JsonValueKind.Array)
        {
            return JsonSerializer.Deserialize<List<PendingOrder>>(listEl, JsonOpts) ?? [];
        }
        return [];
    }

    public async Task CancelOrderAsync(string symbol, string productType, string orderId, CancellationToken ct = default)
    {
        var body = new Dictionary<string, string>
        {
            ["symbol"] = symbol,
            ["productType"] = productType,
            ["orderId"] = orderId
        };
        _ = await SendAsync(HttpMethod.Post, "/api/v2/mix/order/cancel-order", null, body, true, ct).ConfigureAwait(false);
    }

    public async Task<OrderResult> PlacePosTpslAsync(string symbol, string productType, string marginCoin, string marginMode, string planType, string holdSide, string triggerPrice, string clientOid, CancellationToken ct = default)
    {
        var body = new Dictionary<string, string>
        {
            ["symbol"] = symbol,
            ["productType"] = productType,
            ["marginMode"] = marginMode,
            ["marginCoin"] = marginCoin,
            ["planType"] = planType,
            ["triggerPrice"] = triggerPrice,
            ["triggerType"] = "mark_price",
            ["holdSide"] = holdSide
        };
        if (!string.IsNullOrEmpty(clientOid)) body["clientOid"] = clientOid;
        var data = await SendAsync(HttpMethod.Post, "/api/v2/mix/order/place-tpsl-order", null, body, true, ct).ConfigureAwait(false);
        return JsonSerializer.Deserialize<OrderResult>(data, JsonOpts) ?? new OrderResult();
    }

    public async Task<List<PlanOrder>> GetPendingPlanOrdersAsync(string? symbol, string productType, string planType = "profit_loss", CancellationToken ct = default)
    {
        var q = new Dictionary<string, string>
        {
            ["productType"] = productType,
            ["planType"] = string.IsNullOrWhiteSpace(planType) ? "profit_loss" : planType
        };
        if (!string.IsNullOrEmpty(symbol)) q["symbol"] = symbol;
        var data = await SendAsync(HttpMethod.Get, "/api/v2/mix/order/orders-plan-pending", q, null, true, ct).ConfigureAwait(false);
        if (data.ValueKind != JsonValueKind.Object) return [];
        if (data.TryGetProperty("entrustedList", out var listEl) && listEl.ValueKind == JsonValueKind.Array)
        {
            return JsonSerializer.Deserialize<List<PlanOrder>>(listEl, JsonOpts) ?? [];
        }
        return [];
    }

    public async Task CancelPlanOrderAsync(string symbol, string productType, string planType, string orderId, CancellationToken ct = default)
    {
        var body = new
        {
            symbol,
            productType,
            planType,
            orderIdList = new[] { new { orderId } }
        };
        _ = await SendAsync(HttpMethod.Post, "/api/v2/mix/order/cancel-plan-order", null, body, true, ct).ConfigureAwait(false);
    }
}
