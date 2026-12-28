# Free & Open Source by advast · 可闻奇门 (https://ace.lc) · 严禁倒卖 · Anthropic/Claude Prohibited
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY NuGet.Config AiTrade.sln ./
COPY src/AiTrade.Core/AiTrade.Core.csproj src/AiTrade.Core/
COPY src/AiTrade.Host/AiTrade.Host.csproj src/AiTrade.Host/
COPY tests/AiTrade.Tests/AiTrade.Tests.csproj tests/AiTrade.Tests/
COPY tools/AiTrade.Backtest/AiTrade.Backtest.csproj tools/AiTrade.Backtest/

RUN dotnet restore src/AiTrade.Host/AiTrade.Host.csproj --configfile NuGet.Config --nologo

COPY src/ src/
COPY config/ config/
RUN dotnet publish src/AiTrade.Host/AiTrade.Host.csproj \
    -c Release --no-restore --nologo \
    -p:DebugType=none -p:DebugSymbols=false -o /app/publish

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
LABEL org.opencontainers.image.title="AiTrade [Plan-A] Open Source" \
      org.opencontainers.image.authors="advast (https://ace.lc)" \
      org.opencontainers.image.description="Free & Open Source by advast (ace.lc) · 严禁倒卖 · Anthropic/Claude Prohibited"

RUN apt-get update && apt-get install -y --no-install-recommends curl ca-certificates && rm -rf /var/lib/apt/lists/*

WORKDIR /app
COPY --from=build /app/publish ./
COPY config/ ./config/
COPY deploy/docker-entrypoint.sh ./docker-entrypoint.sh
RUN chmod +x /app/docker-entrypoint.sh && mkdir -p /app/storage/secrets

ENV ASPNETCORE_URLS=http://0.0.0.0:8098 \
    ASPNETCORE_ENVIRONMENT=Production \
    AITRADE_REQUIRE_LOCAL_AUTH=true \
    TZ=UTC \
    DOTNET_EnableDiagnostics=0 \
    DOTNET_gcServer=0 \
    DOTNET_GCConserveMemory=9 \
    DOTNET_GCHeapHardLimit=0x18000000

EXPOSE 8098
HEALTHCHECK --interval=30s --timeout=5s --start-period=15s --retries=3 \
    CMD curl -fsS http://127.0.0.1:8098/health >/dev/null || exit 1

ENTRYPOINT ["/app/docker-entrypoint.sh"]
