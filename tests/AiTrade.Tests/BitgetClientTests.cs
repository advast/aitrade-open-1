using System.Net;
using System.Text;
using System.Text.Json;
using AiTrade.Core.Bitget;
using Xunit;

namespace AiTrade.Tests;

public sealed class BitgetClientTests
{
    private sealed class CaptureHandler : HttpMessageHandler
    {
        public HttpRequestMessage? LastRequest { get; private set; }
        public string LastBody { get; private set; } = string.Empty;
        public Func<HttpRequestMessage, (HttpStatusCode Status, string Json)> Responder { get; set; } =
            _ => (HttpStatusCode.OK, """{"code":"00000","msg":"success","data":{}}""");

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            LastRequest = request;
            LastBody = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
            var (st, json) = Responder(request);
            return new HttpResponseMessage(st)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            };
        }
    }

    [Fact]
    public void CredentialsMaskAndSymbolRulePrecisionWork()
    {
        Assert.False(new BitgetCredentials("", "", "", "").IsConfigured);
        var creds = new BitgetCredentials("", "bg_1234567890abcd", "sec", "pass");
        Assert.True(creds.IsConfigured);
        Assert.Equal("bg_1****abcd", BitgetCredentials.MaskSecret(creds.ApiKey));
        Assert.Equal("****", BitgetCredentials.MaskSecret("abc"));

        var rule = new SymbolRule
        {
            Symbol = "SOLUSDT",
            MinTradeNumRaw = "0.1",
            SizeMultiplierRaw = "0.1",
            MinTradeUsdtRaw = "5",
            PricePlaceRaw = "3",
            VolumePlaceRaw = "1",
            PriceEndStepRaw = "1"
        };
        Assert.Equal(1.2, rule.RoundSize(1.29), 6);
        Assert.Equal(0.0, rule.RoundSize(0.09), 6);
        Assert.Equal("3.0", rule.FormatSize(3.0));
        Assert.Equal("132.457", rule.FormatPrice(132.4567));
        Assert.Equal(0.001, rule.TickSize, 6);
    }

    [Fact]
    public async Task PlaceLimitOrderAndPosTpslAnd40109DetailWork()
    {
        var handler = new CaptureHandler
        {
            Responder = req =>
            {
                var uri = req.RequestUri!.PathAndQuery;
                if (uri.Contains("/order/detail", StringComparison.Ordinal))
                {
                    return (HttpStatusCode.BadRequest, """{"code":"40109","msg":"not found","data":null}""");
                }
                return (HttpStatusCode.OK, """{"code":"00000","msg":"success","data":{"orderId":"ord-99","clientOid":"c-99"}}""");
            }
        };

        using var http = new HttpClient(handler);
        using var cl = new BitgetClient(new BitgetCredentials("https://mock.bitget", "k1", "sec1", "pass1", 1), http);

        var res = await cl.PlaceOrderAsync(new BitgetOrderRequest
        {
            Symbol = "AVAXUSDT",
            Side = "buy",
            TradeSide = "open",
            OrderType = "limit",
            Size = "12.5",
            Price = "24.50",
            ClientOid = "c-99",
            PresetStopLossPrice = "23.20",
            PresetTakeProfitPrice = "28.00"
        });

        Assert.Equal("ord-99", res.OrderId);
        Assert.Equal("/api/v2/mix/order/place-order", handler.LastRequest!.RequestUri!.AbsolutePath);
        Assert.Equal("k1", handler.LastRequest.Headers.GetValues("ACCESS-KEY").Single());
        Assert.Equal("1", handler.LastRequest.Headers.GetValues("paptrading").Single());
        Assert.NotEmpty(handler.LastRequest.Headers.GetValues("ACCESS-SIGN").Single());

        using var doc = JsonDocument.Parse(handler.LastBody);
        Assert.Equal("limit", doc.RootElement.GetProperty("orderType").GetString());
        Assert.Equal("24.50", doc.RootElement.GetProperty("price").GetString());
        Assert.Equal("23.20", doc.RootElement.GetProperty("presetStopLossPrice").GetString());

        var tpRes = await cl.PlacePosTpslAsync("AVAXUSDT", "USDT-FUTURES", "USDT", "crossed", "pos_profit", "long", "29.00", "tp-1");
        Assert.Equal("ord-99", tpRes.OrderId);
        Assert.Contains("\"planType\":\"pos_profit\"", handler.LastBody, StringComparison.Ordinal);

        var missing = await cl.GetOrderDetailAsync("AVAXUSDT", "USDT-FUTURES", null, "missing-oid");
        Assert.Null(missing);
    }

    [Fact]
    public async Task BatchTickersAndContractsParseVolumeSpreadAndTickBps()
    {
        var handler = new CaptureHandler
        {
            Responder = req =>
            {
                var path = req.RequestUri!.AbsolutePath;
                if (path == "/api/v2/mix/market/tickers")
                {
                    return (HttpStatusCode.OK, """
                    {"code":"00000","msg":"success","data":[
                      {"symbol":"SKYAIUSDT","lastPr":"0.1000","bidPr":"0.0999","askPr":"0.1001","change24h":"0.22","usdtVolume":"25000000"}
                    ]}
                    """);
                }
                return (HttpStatusCode.OK, """
                {"code":"00000","msg":"success","data":[
                  {"symbol":"SKYAIUSDT","minTradeNum":"1","sizeMultiplier":"1","minTradeUSDT":"5","volumePlace":"0","pricePlace":"4","priceEndStep":"1","symbolStatus":"normal","symbolType":"perpetual"}
                ]}
                """);
            }
        };

        using var http = new HttpClient(handler);
        using var cl = new BitgetClient(new BitgetCredentials("https://mock.bitget", "", "", ""), http);

        var tickers = await cl.GetAllTickersAsync("USDT-FUTURES");
        var t = Assert.Single(tickers);
        Assert.Equal("SKYAIUSDT", t.Symbol);
        Assert.Equal(25_000_000, t.UsdtVolume24h, 1);
        Assert.InRange(t.SpreadBps, 19.9, 20.1);

        var rules = await cl.GetAllSymbolRulesAsync("USDT-FUTURES");
        var r = Assert.Single(rules);
        Assert.Equal("perpetual", r.SymbolType);
        Assert.InRange(r.TickBps(t.LastPrice), 9.9, 10.1);
    }

    [Fact]
    public async Task AuthenticatedGetWithCjkSymbolSignsUnescapedQueryPath()
    {
        var handler = new CaptureHandler
        {
            Responder = _ => (HttpStatusCode.OK, """{"code":"00000","msg":"success","data":{"marginCoin":"USDT","accountEquity":"500"}}""")
        };

        using var http = new HttpClient(handler);
        using var cl = new BitgetClient(new BitgetCredentials("https://mock.bitget", "k1", "sec1", "pass1", 0), http);

        var acc = await cl.GetAccountAsync("龙虾USDT", "USDT-FUTURES", "USDT");
        Assert.Equal(500, acc.Equity, 2);
        var req = handler.LastRequest!;
        var ts = req.Headers.GetValues("ACCESS-TIMESTAMP").Single();
        var gotSign = req.Headers.GetValues("ACCESS-SIGN").Single();
        var expectedUnescapedPath = Uri.UnescapeDataString(req.RequestUri!.PathAndQuery);
        Assert.Contains("symbol=龙虾USDT", expectedUnescapedPath, StringComparison.Ordinal);
        Assert.Equal(BitgetClient.ComputeSign("sec1", ts, "GET", expectedUnescapedPath, string.Empty), gotSign);
    }
}
