using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AiTrade.Core.Bitget;

public sealed record BitgetCredentials(
    string BaseUrl,
    string ApiKey,
    string SecretKey,
    string Passphrase,
    int PapTrading = 0)
{
    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(ApiKey) &&
        !string.IsNullOrWhiteSpace(SecretKey) &&
        !string.IsNullOrWhiteSpace(Passphrase);

    public string NormalizedBaseUrl =>
        string.IsNullOrWhiteSpace(BaseUrl)
            ? "https://api.bitget.com"
            : BaseUrl.Trim().TrimEnd('/');

    public static string MaskSecret(string? value)
    {
        var s = value?.Trim() ?? string.Empty;
        if (s.Length == 0) return string.Empty;
        if (s.Length <= 8) return "****";
        return $"{s[..4]}****{s[^4..]}";
    }
}

public sealed record Candle(
    long Ts,
    double Open,
    double High,
    double Low,
    double Close,
    double Volume);

public sealed class ApiResponse
{
    [JsonPropertyName("code")] public string Code { get; set; } = string.Empty;
    [JsonPropertyName("msg")] public string Msg { get; set; } = string.Empty;
    [JsonPropertyName("data")] public JsonElement Data { get; set; }
}

public sealed class TickerInfo
{
    [JsonPropertyName("symbol")] public string Symbol { get; set; } = string.Empty;
    [JsonPropertyName("lastPr")] public string LastPriceRaw { get; set; } = string.Empty;
    [JsonPropertyName("markPrice")] public string MarkPriceRaw { get; set; } = string.Empty;
    [JsonPropertyName("bidPr")] public string BidPriceRaw { get; set; } = string.Empty;
    [JsonPropertyName("askPr")] public string AskPriceRaw { get; set; } = string.Empty;
    [JsonPropertyName("change24h")] public string Change24hRaw { get; set; } = string.Empty;
    [JsonPropertyName("high24h")] public string High24hRaw { get; set; } = string.Empty;
    [JsonPropertyName("low24h")] public string Low24hRaw { get; set; } = string.Empty;
    [JsonPropertyName("usdtVolume")] public string UsdtVolumeRaw { get; set; } = string.Empty;
    [JsonPropertyName("quoteVolume")] public string QuoteVolumeRaw { get; set; } = string.Empty;

    [JsonIgnore] public double LastPrice => ParseDouble(LastPriceRaw) is > 0 and var v ? v : ParseDouble(MarkPriceRaw);
    [JsonIgnore] public double MarkPrice => ParseDouble(MarkPriceRaw) is > 0 and var v ? v : ParseDouble(LastPriceRaw);
    [JsonIgnore] public double BidPrice => ParseDouble(BidPriceRaw);
    [JsonIgnore] public double AskPrice => ParseDouble(AskPriceRaw);
    [JsonIgnore] public double Change24h => ParseDouble(Change24hRaw);
    [JsonIgnore] public double UsdtVolume24h => ParseDouble(UsdtVolumeRaw) is > 0 and var v ? v : ParseDouble(QuoteVolumeRaw);
    [JsonIgnore] public double SpreadBps => BidPrice > 0 && AskPrice >= BidPrice ? (AskPrice - BidPrice) / (0.5 * (AskPrice + BidPrice)) * 10_000.0 : 0.0;

    internal static double ParseDouble(string? raw) =>
        double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : 0.0;
}

public sealed class AccountInfo
{
    [JsonPropertyName("marginCoin")] public string MarginCoin { get; set; } = "USDT";
    [JsonPropertyName("available")] public string AvailableRaw { get; set; } = string.Empty;
    [JsonPropertyName("accountEquity")] public string AccountEquityRaw { get; set; } = string.Empty;
    [JsonPropertyName("usdtEquity")] public string UsdtEquityRaw { get; set; } = string.Empty;
    [JsonPropertyName("unrealizedPL")] public string UnrealizedPlRaw { get; set; } = string.Empty;
    [JsonPropertyName("posMode")] public string PosMode { get; set; } = string.Empty;

    [JsonIgnore]
    public double Equity
    {
        get
        {
            var eq = TickerInfo.ParseDouble(AccountEquityRaw);
            return eq > 0 ? eq : TickerInfo.ParseDouble(UsdtEquityRaw);
        }
    }

    [JsonIgnore] public double Available => TickerInfo.ParseDouble(AvailableRaw);
    [JsonIgnore] public double UnrealizedPl => TickerInfo.ParseDouble(UnrealizedPlRaw);
}

public sealed class ExchangePosition
{
    [JsonPropertyName("symbol")] public string Symbol { get; set; } = string.Empty;
    [JsonPropertyName("holdSide")] public string HoldSide { get; set; } = string.Empty;
    [JsonPropertyName("available")] public string AvailableRaw { get; set; } = string.Empty;
    [JsonPropertyName("total")] public string TotalRaw { get; set; } = string.Empty;
    [JsonPropertyName("openPriceAvg")] public string OpenPriceAvgRaw { get; set; } = string.Empty;
    [JsonPropertyName("markPrice")] public string MarkPriceRaw { get; set; } = string.Empty;
    [JsonPropertyName("leverage")] public string LeverageRaw { get; set; } = string.Empty;
    [JsonPropertyName("unrealizedPL")] public string UnrealizedPlRaw { get; set; } = string.Empty;
    [JsonPropertyName("marginSize")] public string MarginSizeRaw { get; set; } = string.Empty;
    [JsonPropertyName("liquidationPrice")] public string LiqPriceRaw { get; set; } = string.Empty;
    [JsonPropertyName("marginMode")] public string MarginMode { get; set; } = string.Empty;

    [JsonIgnore] public double Size => TickerInfo.ParseDouble(TotalRaw);
    [JsonIgnore] public double Entry => TickerInfo.ParseDouble(OpenPriceAvgRaw);
    [JsonIgnore] public double Mark => TickerInfo.ParseDouble(MarkPriceRaw);
    [JsonIgnore] public double UnrealizedPl => TickerInfo.ParseDouble(UnrealizedPlRaw);
    [JsonIgnore] public double MarginSize => TickerInfo.ParseDouble(MarginSizeRaw);
    [JsonIgnore] public double LiqPrice => TickerInfo.ParseDouble(LiqPriceRaw);
    [JsonIgnore] public int Leverage => int.TryParse(LeverageRaw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var lv) ? lv : 0;
    [JsonIgnore] public string NormalizedSide => HoldSide.Trim().ToLowerInvariant();
}

public sealed class LeverageResult
{
    [JsonPropertyName("symbol")] public string Symbol { get; set; } = string.Empty;
    [JsonPropertyName("marginCoin")] public string MarginCoin { get; set; } = string.Empty;
    [JsonPropertyName("longLeverage")] public string LongLeverage { get; set; } = string.Empty;
    [JsonPropertyName("shortLeverage")] public string ShortLeverage { get; set; } = string.Empty;
    [JsonPropertyName("crossMarginLeverage")] public string CrossMarginLeverage { get; set; } = string.Empty;
    [JsonPropertyName("marginMode")] public string MarginMode { get; set; } = string.Empty;

    public void VerifyOrThrow(int expectedLeverage)
    {
        var seen = false;
        foreach (var (name, raw) in new[]
                 {
                     ("long", LongLeverage),
                     ("short", ShortLeverage),
                     ("cross", CrossMarginLeverage)
                 })
        {
            if (string.IsNullOrWhiteSpace(raw)) continue;
            seen = true;
            if (!int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var got))
            {
                throw new InvalidOperationException($"Bitget 返回非法 {name} 杠杆值: {raw}");
            }
            if (got != expectedLeverage)
            {
                throw new InvalidOperationException($"杠杆校验不匹配 ({name}): 交易所={got}x, 配置={expectedLeverage}x");
            }
        }
        if (!seen)
        {
            throw new InvalidOperationException("Bitget 设置杠杆响应中不包含可核验的杠杆字段");
        }
    }
}

public sealed class BitgetOrderRequest
{
    public string Symbol { get; init; } = string.Empty;
    public string ProductType { get; init; } = "USDT-FUTURES";
    public string MarginCoin { get; init; } = "USDT";
    public string MarginMode { get; init; } = "crossed";
    public string Side { get; init; } = string.Empty;
    public string TradeSide { get; init; } = string.Empty;
    public string OrderType { get; init; } = "market"; // market | limit
    public string Size { get; init; } = string.Empty;
    public string Price { get; init; } = string.Empty;
    public string ClientOid { get; init; } = string.Empty;
    public bool ReduceOnly { get; init; }
    public string PresetStopLossPrice { get; init; } = string.Empty;
    public string PresetTakeProfitPrice { get; init; } = string.Empty;
}

public sealed class OrderResult
{
    [JsonPropertyName("orderId")] public string OrderId { get; set; } = string.Empty;
    [JsonPropertyName("clientOid")] public string ClientOid { get; set; } = string.Empty;
}

public sealed class OrderDetail
{
    [JsonPropertyName("orderId")] public string OrderId { get; set; } = string.Empty;
    [JsonPropertyName("clientOid")] public string ClientOid { get; set; } = string.Empty;
    [JsonPropertyName("state")] public string State { get; set; } = string.Empty;
    [JsonPropertyName("priceAvg")] public string PriceAvg { get; set; } = string.Empty;
    [JsonPropertyName("baseVolume")] public string BaseVolume { get; set; } = string.Empty;

    [JsonIgnore] public bool IsLive => State is not ("canceled" or "rejected");
    [JsonIgnore] public double AvgPrice => TickerInfo.ParseDouble(PriceAvg);
    [JsonIgnore] public double FilledQty => TickerInfo.ParseDouble(BaseVolume);
}

public sealed class PendingOrder
{
    [JsonPropertyName("orderId")] public string OrderId { get; set; } = string.Empty;
    [JsonPropertyName("clientOid")] public string ClientOid { get; set; } = string.Empty;
    [JsonPropertyName("symbol")] public string Symbol { get; set; } = string.Empty;
    [JsonPropertyName("side")] public string Side { get; set; } = string.Empty;
    [JsonPropertyName("tradeSide")] public string TradeSide { get; set; } = string.Empty;
    [JsonPropertyName("posSide")] public string PosSide { get; set; } = string.Empty;
    [JsonPropertyName("orderType")] public string OrderType { get; set; } = string.Empty;
    [JsonPropertyName("price")] public string Price { get; set; } = string.Empty;
    [JsonPropertyName("size")] public string Size { get; set; } = string.Empty;
    [JsonPropertyName("filledQty")] public string FilledQty { get; set; } = string.Empty;
    [JsonPropertyName("status")] public string Status { get; set; } = string.Empty;
    [JsonPropertyName("reduceOnly")] public string ReduceOnly { get; set; } = string.Empty;
    [JsonPropertyName("cTime")] public string CreatedTime { get; set; } = string.Empty;
}

public sealed class PlanOrder
{
    [JsonPropertyName("orderId")] public string OrderId { get; set; } = string.Empty;
    [JsonPropertyName("clientOid")] public string ClientOid { get; set; } = string.Empty;
    [JsonPropertyName("symbol")] public string Symbol { get; set; } = string.Empty;
    [JsonPropertyName("planType")] public string PlanType { get; set; } = string.Empty;
    [JsonPropertyName("posSide")] public string PosSide { get; set; } = string.Empty;
    [JsonPropertyName("side")] public string Side { get; set; } = string.Empty;
    [JsonPropertyName("size")] public string Size { get; set; } = string.Empty;
    [JsonPropertyName("triggerPrice")] public string TriggerPriceRaw { get; set; } = string.Empty;
    [JsonPropertyName("stopLossTriggerPrice")] public string StopLossTriggerPriceRaw { get; set; } = string.Empty;
    [JsonPropertyName("executePrice")] public string ExecutePriceRaw { get; set; } = string.Empty;
    [JsonPropertyName("triggerType")] public string TriggerType { get; set; } = string.Empty;
    [JsonPropertyName("planStatus")] public string PlanStatus { get; set; } = string.Empty;

    [JsonIgnore]
    public double TriggerPrice
    {
        get
        {
            var a = TickerInfo.ParseDouble(TriggerPriceRaw);
            return a > 0 ? a : TickerInfo.ParseDouble(StopLossTriggerPriceRaw);
        }
    }

    [JsonIgnore] public double ParsedSize => TickerInfo.ParseDouble(Size);
    [JsonIgnore] public bool IsLossStop => PlanType is "pos_loss" or "loss_plan";
    [JsonIgnore] public bool IsProfitTp => PlanType is "pos_profit" or "profit_plan";
}

public sealed class SymbolRule
{
    [JsonPropertyName("symbol")] public string Symbol { get; set; } = string.Empty;
    [JsonPropertyName("minTradeNum")] public string MinTradeNumRaw { get; set; } = "0.01";
    [JsonPropertyName("sizeMultiplier")] public string SizeMultiplierRaw { get; set; } = "0.01";
    [JsonPropertyName("minTradeUSDT")] public string MinTradeUsdtRaw { get; set; } = "5";
    [JsonPropertyName("volumePlace")] public string VolumePlaceRaw { get; set; } = "2";
    [JsonPropertyName("pricePlace")] public string PricePlaceRaw { get; set; } = "4";
    [JsonPropertyName("priceEndStep")] public string PriceEndStepRaw { get; set; } = "1";
    [JsonPropertyName("symbolStatus")] public string SymbolStatus { get; set; } = "normal";
    [JsonPropertyName("symbolType")] public string SymbolType { get; set; } = "perpetual";
    [JsonPropertyName("isRwa")] public string IsRwaRaw { get; set; } = "NO";
    [JsonPropertyName("maxLever")] public string MaxLeverRaw { get; set; } = "0";

    [JsonIgnore] public bool IsRwa => string.Equals(IsRwaRaw?.Trim(), "YES", StringComparison.OrdinalIgnoreCase);
    [JsonIgnore] public int MaxLever => int.TryParse(MaxLeverRaw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var lv) ? lv : 0;

    [JsonIgnore] public double MinSize => TickerInfo.ParseDouble(MinTradeNumRaw);
    [JsonIgnore] public double SizeMult => TickerInfo.ParseDouble(SizeMultiplierRaw) is > 0 and var m ? m : 1.0;
    [JsonIgnore] public double MinUsdt => TickerInfo.ParseDouble(MinTradeUsdtRaw) is > 0 and var u ? u : 5.0;

    [JsonIgnore]
    public int PriceDecimals =>
        int.TryParse(PricePlaceRaw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var d) && d is >= 0 and <= 12 ? d : 4;

    [JsonIgnore]
    public int VolumeDecimals =>
        int.TryParse(VolumePlaceRaw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var d) && d is >= 0 and <= 12 ? d : 2;

    [JsonIgnore]
    public double TickSize
    {
        get
        {
            var step = TickerInfo.ParseDouble(PriceEndStepRaw);
            if (step <= 0) step = 1.0;
            return step * Math.Pow(10, -PriceDecimals);
        }
    }

    public double TickBps(double price) => price > 0 ? TickSize / price * 10_000.0 : 0.0;

    public double RoundSize(double qty)
    {
        if (qty <= 0 || double.IsNaN(qty) || double.IsInfinity(qty)) return 0;
        var mult = SizeMult;
        var rounded = Math.Floor(qty / mult + 1e-9) * mult;
        if (rounded <= 0) return 0;
        var min = MinSize;
        if (min > 0 && rounded + 1e-12 < min) return 0;
        return rounded;
    }

    public string FormatSize(double qty)
    {
        var r = RoundSize(qty);
        return r.ToString($"F{VolumeDecimals}", CultureInfo.InvariantCulture);
    }

    public string FormatPrice(double price)
    {
        var tick = TickSize;
        var aligned = tick > 0 ? Math.Round(price / tick) * tick : price;
        return aligned.ToString($"F{PriceDecimals}", CultureInfo.InvariantCulture);
    }
}
