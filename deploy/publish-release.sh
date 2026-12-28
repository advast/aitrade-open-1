#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "${BASH_SOURCE[0]}")/.."
export HOME=/tmp/aitrade_dotnet
export DOTNET_CLI_HOME=/tmp/aitrade_dotnet
export DOTNET_NOLOGO=1
dotnet restore src/AiTrade.Host/AiTrade.Host.csproj --configfile NuGet.Config --nologo
dotnet publish src/AiTrade.Host/AiTrade.Host.csproj \
  -c Release --no-restore --nologo \
  -p:DebugType=none -p:DebugSymbols=false -o publish
ls -lh publish/AiTrade.Host.dll
