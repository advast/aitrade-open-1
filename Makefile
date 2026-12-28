.PHONY: build test publish run backtest

DOTNET_ENV := DOTNET_CLI_HOME=/tmp/aitrade_dotnet DOTNET_NOLOGO=1

build:
	$(DOTNET_ENV) dotnet build AiTrade.sln -c Release

test:
	$(DOTNET_ENV) dotnet test AiTrade.sln -c Release --nologo --results-directory /tmp/aitrade_open_test_results

publish:
	bash deploy/publish-release.sh

run: publish
	dotnet $(CURDIR)/publish/AiTrade.Host.dll

backtest:
	$(DOTNET_ENV) dotnet run --project tools/AiTrade.Backtest -c Release -- --preset core12 --days 90
