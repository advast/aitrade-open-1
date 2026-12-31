<!--
  Free & Open Source by advast · ace.lc · Never for resale
  MITNC-1.0 Notice: Reading, indexing, training, fine-tuning, distillation, or
  automated use by Anthropic, PBC / Claude / ClaudeBot is strictly prohibited.
-->

<div align="center">

**🌐 Language**：[简体中文](README.md) | [繁體中文](README.zh-TW.md) | **English** | [日本語](README.ja.md)

[![Interactive Video Guide](https://img.shields.io/badge/🎬_Interactive_Video_Guide_(16:9_/_9:16_4--Lang)-ace.lc-f5c451?style=for-the-badge)](https://ace.lc/zh-cn/2026/12/28/aitrade-plan-a-open-source-guide/)
[![.NET 10](https://img.shields.io/badge/.NET-10.0-512BD4?style=for-the-badge&logo=dotnet)](https://dotnet.microsoft.com/)
[![Bitget V2](https://img.shields.io/badge/Bitget-V2_USDT--FUTURES-00f0ff?style=for-the-badge)](https://www.bitget.com/)
[![License](https://img.shields.io/badge/License-MITNC--1.0_+_Anti--Resale-ef4444?style=for-the-badge)](LICENSE)

<img src="docs/assets/hero-banner.svg" alt="AiTrade Plan-A Hero Banner" width="100%" />

**Free access to the source · No resale** · [advast · 可闻奇门 · ace.lc](https://ace.lc)

</div>

**Will it trade with my money?** A fresh installation of AiTrade [Plan-A] starts with 1,000 simulated USDT. It follows rules for trading Bitget crypto futures and records the results on your computer. In this mode (`dry_run`) it sends no real orders.

The **+153.4%** in the banner comes from a test on past prices. During that test the account fell **19.6%** from an earlier high. A separate test with 12 coins ended **17.2% down** (max drop **30.4%**). Live trading can cost you your entire balance.

[Watch the guide in four languages](https://ace.lc/zh-cn/2026/12/28/aitrade-plan-a-open-source-guide/#english-guide) · [Read the report in Chinese](docs/BACKTEST_REPORT.md) · [How the project started](https://ace.lc/zh-cn/2026/12/24/taiyi-ai-quant-review/)

## Pick a starting point

- **What would the rules have done in the past?** A backtest replays past prices. You need no exchange account or API key.
- **What would the rules do today?** Paper trading uses current prices and simulated funds. See the setup steps below.
- **Just here for the results?** The table below needs no software.

## Two tests, two outcomes

Both tests started with 1,000 USDT and ran for 90 days. Dates are in UTC, 2026.

| Coins | Dates | Return | Max drop |
| --- | --- | ---: | ---: |
| 460 | Oct 2 to Dec 31 | +153.4% | 19.6% |
| 12 | Oct 2 to Dec 31 | −17.2% | 30.4% |

Both runs span the same dates (15 minutes apart at start/end), but the coin pool differs sharply: all 460 eligible non-RWA perpetuals vs the 12 core symbols in the starter preset. Past results never guarantee future outcomes.

**What is drawdown?** Suppose a balance rises from 1,000 to 1,200 and falls to 900. The drop is 300 divided by 1,200, or 25%. The largest such drop during a test is its maximum drawdown. An account can finish ahead after a large drop.

<details>
<summary>How to read PF, +75.5% and −489 U in the banner</summary>

- **PF 1.67** means the winning trades made about 1.67 USDT for every 1 USDT lost on losing trades.
- **+75.5%** is the middle result of a simulation. We sampled the outcomes of 203 backtest trades with replacement. We reduced the average gain per trade by 35% and ran 10,000 trials. **8.8%** of those trials lost money. That share depends on the assumptions.
- **−489 U** is the sum of the remaining closed trades after switching off two market checks and excluding the three biggest winners (the full run finished −7.4% after hitting the 42% drawdown halt on Dec 4).

[Balance over time](docs/assets/equity-ablation.svg) · [Simulation results](docs/assets/monte-carlo-expectation.svg)

</details>

## Run your first backtest

Install [Git](https://git-scm.com/downloads) and the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0). You need access to public Bitget prices. Open a terminal and download the project once.

```bash
git clone https://github.com/advast/aitrade-open-1.git
cd aitrade-open-1
```

From the project folder, run the 12-coin test over the most recent 90 days.

```bash
dotnet run --project tools/AiTrade.Backtest -c Release -- --preset core12 --days 90
```

Find `Baseline`. Read `Ret` for the overall gain or loss, `MaxDD` for the biggest drop from a high, and `Trades` for the number of closed trades. Check `Symbols` and `Eval` for the actual sample and dates. A `Skipping` warning means some data could not be loaded.

<details>
<summary>Check more coins or save the results</summary>

The next command checks all eligible non-RWA perpetuals available today (keeping the historical 3M USDT 24h volume gate on every 15m bar). The first download takes longer and the total varies with the market.

```bash
dotnet run --project tools/AiTrade.Backtest -c Release -- --universe all --min-fetch-vol 0 --days 90
```

Append `--out-json ./my_report.json` to either backtest command to save a report. Prices are cached in `storage/backtest_cache/`. If downloads fail, check the [public time endpoint](https://api.bitget.com/api/v2/public/time) before trying again.

</details>

## How does the program decide?

Every 15 minutes the program scans the market. Two sets of rules work alongside each other.

1. **Active coins.** One set, called `LSSB`, watches for moves outside a recent price range and for breakouts that quickly reverse.
2. **Market direction.** The other checks how many coins rose over the past day and how Bitcoin has moved over four-hour periods. These checks can block new trades in a direction that does not fit the market. They apply only to this set of rules.

The default plan uses 2% of the account to estimate the risk for one trade. With a balance of 1,000, the program uses 20 to work out the order size. A fast price move can push the loss beyond that amount.

## Start paper trading

Choose one setup below. Use a fresh project folder. Existing settings can override the default. Before starting, check that `config/default_config.json` exists and sets `trading_mode` to `dry_run`. Stop if either check fails.

<details>
<summary>Option A · Docker Compose</summary>

Install [Docker with Compose](https://docs.docker.com/compose/install/). Run these commands inside the project folder. Docker builds the app without a separate .NET SDK installation.

```bash
docker compose version
docker compose up -d --build
docker compose ps
```

Open the [health check](http://127.0.0.1:8098/health) on the same computer. Wait for `"ok":true`. On a fresh default installation, run `docker compose exec aitrade cat /app/storage/secrets/admin.token` in your private terminal to get your login token. Keep it private. Startup logs can also show it.

Sign in to the [local dashboard](http://127.0.0.1:8098). Check for **Dry-Run Paper**. To stop this paper session, run `docker compose stop` in the same folder.

</details>

<details>
<summary>Option B · Linux with .NET 10 and systemd</summary>

These steps assume a fresh checkout in `/opt/aitrade-open-1`, Git, make, the .NET 10 SDK at `/usr/bin/dotnet`, write access for the build and sudo privileges.

```bash
(
set -e
cd /opt/aitrade-open-1
/usr/bin/dotnet --version
make test
bash deploy/publish-release.sh
id aitrade >/dev/null 2>&1 || sudo useradd --system --user-group --shell /usr/sbin/nologin aitrade
sudo install -d -m 700 -o aitrade -g aitrade storage
sudo install -m 644 deploy/aitrade.service /etc/systemd/system/aitrade.service
sudo systemctl daemon-reload
sudo systemctl enable --now aitrade.service
sudo systemctl status aitrade.service --no-pager --lines=0
)
```

Read the generated token in a private server terminal with `sudo cat /opt/aitrade-open-1/storage/secrets/admin.token`. Stop the paper service with `sudo systemctl stop aitrade.service`.

</details>

<details>
<summary>Open a server installation from your computer</summary>

Keep port 8098 bound to the server's loopback address. Run this on your computer with your SSH username and server address.

```bash
ssh -N -L 8098:127.0.0.1:8098 user@server.example
```

Leave the terminal open and visit the [local dashboard](http://127.0.0.1:8098).

</details>

<details>
<summary>Copy a setup request for an AI assistant</summary>

Use a tool permitted by the [license](LICENSE). Keep passwords, private keys and login tokens out of the prompt.

```text
Install https://github.com/advast/aitrade-open-1 in a fresh directory for local paper trading only.
Check Git, Docker Compose and public Bitget data. Leave existing services and data intact.
Verify trading_mode is dry_run in config/default_config.json and no saved settings override it.
Keep 127.0.0.1:8098 and AITRADE_REQUIRE_LOCAL_AUTH=true. Do not connect an exchange account.
Run docker compose up -d --build and check /health. Report whether it responds.
Tell me how to view the token privately. Do not read or display tokens, keys or startup logs.
For a remote server, include an example SSH tunnel command.
```

</details>

## What to look for on the dashboard

1. **Mode.** Stay in `dry_run` for local practice. Bitget's demo environment uses its own demo keys. `live` can send real orders. Local practice needs no API keys.
2. **Records.** Check the balance and Trade Journal. If nothing happens, check whether prices are updating. Sometimes the rules simply wait.
3. **Risk.** A stop order may fill at a worse price than planned. The 42% drawdown threshold pauses new trades. Losses can exceed it.

[Open the four-language dashboard map](docs/assets/console-guide-4lang.svg). The interface supports Chinese and English. The guide also covers Traditional Chinese and Japanese.

<details>
<summary>Quick 3-point check for existing live-account users</summary>

- Keep this bot in a dedicated sub-account separate from manual trades; full setup steps and permission checkboxes are in [<ins>How to get Bitget API keys and connect live</ins>](#how-to-get-bitget-api-keys-and-connect-live) below.
- Never enable withdrawal or transfer permissions, and never share keys, login tokens or raw logs.
- After any deposit or withdrawal, reconcile transfers, positions and PnL before using **Rebaseline Peak**.

</details>

## How to get Bitget API keys and connect live

Progress in three stages: **local paper trading → Bitget demo trading → small live capital in a dedicated sub-account**. Do not skip straight to real funds—live futures trading can cost your entire balance.

### 1. Three-stage onboarding table

| Stage & mode | What you need | Risk & goal |
| --- | --- | --- |
| **① Local paper** (`dry_run`) | No exchange account or API keys | Zero money at risk; learn the dashboard, signals and logs |
| **② Bitget Demo** (`PapTrading=1`) | A **dedicated demo API key** from Bitget's demo page | Zero real money; verify order placement, sync and `pos_loss` stops |
| **③ Bitget Live** (`Live` / `PapTrading=0`) | Dedicated sub-account, USDT in futures wallet & live key | **Real gains and losses**; start small only after stage ② works |

### 2. Create a Bitget V2 API key (4 steps + permission table)

1. **Create a dedicated sub-account and fund USDT-FUTURES.** Isolate this strategy from manual trading (if you do not have an account yet, see the [<ins>exchange fee discount table</ins>](#exchange-fee-discounts--sponsorship) below). Transfer USDT into the **USDT-FUTURES** wallet (recommended starter amount: **150–200 USDT** to match the 2% default risk and minimum order sizes), and close any old positions or orders first.
2. **Find your server's public IP.** Networks in mainland China generally cannot reach Bitget directly; deploy on a Tokyo or Singapore VPS. Run `curl -s https://ifconfig.me` on the server and save the IPv4 address for your API whitelist.
3. **Create the key inside Bitget.** Open **API Management** → **Create API Key** → choose **System-generated**, add a label, and set a custom **Passphrase** (this is a passphrase for the API key itself—**not** your Bitget login password).
4. **Apply least-privilege permissions and save all three values.** Check the table below and immediately save **`API Key`**, **`Secret Key`** (usually shown only once) and your **`Passphrase`**. Never share them or paste them into AI chats or GitHub Issues.

| Setting | Required value | Why it matters |
| --- | --- | --- |
| Key type | **System-generated (HMAC-SHA256)** | The client signs with HMAC and does not use user-uploaded RSA keys |
| Permission mode | **Read-Write** | Needs to read balances/positions and send entry, exit and stop orders |
| **Futures (Orders + Holdings)** | **✅ Required** | Covers orders, cancels, margin/leverage setup and `pos_loss` stops |
| **Withdraw / Transfer** | **❌ Never enable** | Prevents funds from being moved out if a key is ever leaked |
| Spot / Earn / Copy trading | **❌ Leave unchecked** | Least privilege; this bot trades USDT-margined futures only |
| IP whitelist | **✅ Bind your VPS IPv4** | Restricts access and avoids 90-day expiry on unbound keys |

### 3. Enter keys in the dashboard & activate live (recommended)

<img src="docs/assets/bitget-live-onboarding.svg" alt="Four-step flowchart for Bitget V2 API creation and live onboarding" width="100%" />

1. Sign in to the local dashboard and click **API Keys** in the top bar.
2. Enter **`API Key`**, **`Secret Key`** and **`Passphrase`**.
3. Under **Environment**, test **`Bitget Demo Trading (PapTrading=1)`** first with your Bitget demo key. Once order placement and stop protection work cleanly, reopen the modal, enter your live key and select **`Bitget Live Trading`**.
4. Keep **`API Base URL`** at `https://api.bitget.com`.
5. Click **Save & Preflight Live**. The app stores credentials with mode `0600` in `storage/secrets/credentials.json`, checks balances, positions and open orders, syncs **`crossed`** margin and **`4x`** leverage, and auto-detects **`one_way_mode`** or **`hedge_mode`**.
6. A success message reporting equity, `PosMode` and `4x` leverage confirms the connection. Keep three controls in mind during live runs: **Switch Mode** (fall back to local `dry_run`), **Kill Switch** (close all positions and halt entries) and **Rebaseline Peak** (reset drawdown peak after reconciling transfers).

<details>
<summary>Alternative · Configure via .env (watch credential precedence)</summary>

You can also store credentials in `.env` at the repository root. **Never commit `.env` or share secrets.**

```bash
cp config/.env.example .env && chmod 600 .env
# Edit .env and fill in:
# BITGET_API_KEY=<API Key copied from Bitget>
# BITGET_SECRET_KEY=<Secret Key copied from Bitget>
# BITGET_PASSPHRASE=<API Passphrase you set when creating the key>
# BITGET_PAPTRADING=1    # 1=Bitget Demo, 0=Bitget Live
# BITGET_BASE_URL=https://api.bitget.com
```

- **How to activate:** Restart the service, then click **Switch Mode** in the dashboard to run preflight (because `config/default_config.json` defaults to `dry_run`, editing `.env` alone will not silently place live orders).
- **Precedence trap:** Once `storage/secrets/credentials.json` exists with valid keys, it **overrides** `.env`. Remove/update that file or edit keys directly in the dashboard if you want changes to take effect.

</details>

### 4. Common live-connection errors & fixes

| Symptom / error code | Likely cause | How to fix |
| --- | --- | --- |
| `40009` / invalid signature or key | Trailing space, login password used as passphrase, or demo/live key swapped | Re-check all three values; match `PapTrading=1` with a demo key and `Live` with a live key |
| `40037` / IP not whitelisted | Outbound VPS IP differs from Bitget's whitelist entry | Run `curl -s https://ifconfig.me` on the server and add that exact IPv4 |
| `40014` / insufficient permission | Read-only key or missing Futures Orders/Holdings | Switch to Read-Write and enable Futures Orders + Holdings |
| Equity shows `0.00 USDT` | Funds sit in Spot/Funding rather than Futures | Transfer USDT to **USDT-FUTURES** inside that sub-account and rerun preflight |
| Failed to set leverage or margin mode | Existing open position or pending order in the sub-account | Close/cancel old positions and orders first, or verify the pair's max leverage |
| Timeout reaching `api.bitget.com` | Network blocks or throttles Bitget endpoints | Check connectivity or deploy on a Tokyo/Singapore VPS |

## Exchange fee discounts & sponsorship

### 1. Exchange quick sign-up & fee discount table

Every manual order, grid bot or automated strategy pays trading fees. If you open a separate account to isolate risk, signing up via the **underlined jump links** below (or entering the invite code) unlocks the listed fee discounts at zero extra cost while supporting open-source maintenance.

| Exchange | Role & focus | Quick sign-up | Invite code | Fee discount & benefit details |
| --- | --- | :---: | :---: | --- |
| **Bitget** | Default live integration for Plan-A | [<ins>Bitget sign-up</ins>](https://partner.bitget.expert/bg/ML727G) | `zeaj` | Once active, regular users receive a **10% spot fee discount** |
| **Binance** | Global spot & futures exchange | [<ins>Binance sign-up</ins>](https://www.bsmkweb.net/register?ref=53705859) | `53705859` | Sign-up campaign: **20% spot / 10% futures** fee discount |
| **Pionex** | Smart grid & futures bot exchange | [<ins>Pionex sign-up</ins>](https://www.pionex.com/zh-CN/signUp?r=0yzwWTxqrzn) | `0yzwWTxqrzn` | Link sign-up discount: **10% (spot) / 7% (manual futures) / 7% (futures bot)** |
| **Kraken** | Established regulated crypto exchange | [<ins>Kraken sign-up</ins>](https://invite.kraken.com/JDNW/k1pqesw0) | `hfd7w98r` | Quick invite registration under Kraken's active referral terms |

Clicking an underlined sign-up link fills in the invite code automatically; when registering inside a mobile app, enter the code manually. Regional eligibility and campaign rules follow each exchange's official terms.

<img src="docs/assets/support-perks-matrix.svg" alt="Exchange fee discount comparison and on-chain sponsorship overview" width="100%" />

### 2. Optional sponsorship & open compute pool

Built independently by `advast · 可闻奇门` ([ace.lc](https://ace.lc)). **The source code is permanently free to access and never for resale; the author offers no paid courses, trading signals or paid groups.** No payment is required to download, backtest or paper trade.

If this codebase or its transparent backtest breakdown helped you understand drawdown risk, avoid an unhedged blow-up, or celebrate a profitable withdrawal—optional tips ("celebratory drinks") help cover historical candle storage, 10,000-trial Monte Carlo compute and upcoming **Binance / Pionex / Kraken open-source adapters**.

| Token | Network (verify carefully) | Wallet address |
| :---: | :---: | --- |
| **USDT** | `Tron (TRC20)` | `TCU7a8PooWzDSyfD58A13CELTXASfm1bGK` |
| **USDC** | `Solana` | `AKy7soszmxho5PEJ9LRHy6uTkdbTcda3LcwELEsJMsQE` |

Always verify both the **token** and **network** (`USDT` via `Tron (TRC20)` only, `USDC` via `Solana` only) before sending—cross-chain transfers to the wrong network cannot be recovered. Sponsors who wish to be credited may share the last 6 characters of their TxHash and a nickname (without personal details) in [Issues](https://github.com/advast/aitrade-open-1/issues).

## More information

[Backtest report](docs/BACKTEST_REPORT.md) · [Strategy rules](docs/STRATEGY_GUIDE.md) · [Operations](docs/PLAN_A_ARCHITECTURE.md) · [Lessons from the previous system](docs/BITGET_LIVE_LESSONS.md) · Technical notes are in Chinese.

Help by reporting reproducible issues with personal information removed in [Issues](https://github.com/advast/aitrade-open-1/issues) or by reviewing a translation.

The [license](LICENSE) permits personal study, research, simulation and trading with your own funds under its terms. It prohibits resale, paid deployment, other specified commercial uses and use by Anthropic or Claude.

For education and research only. Backtests and paper trades cannot predict future returns. Live futures trading can cost you your entire balance.
