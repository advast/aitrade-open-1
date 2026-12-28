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

**Permanently Free & Open Source · Never for Resale (If you paid for this, demand a refund immediately)**

*Author: `advast · 可闻奇门` · [https://ace.lc](https://ace.lc) · Educational & research purposes only — NOT financial advice*

</div>

---

## 1. Why Open Source & What You Get

Following our [Taiyi Quant Engineering Review](https://ace.lc/zh-cn/2026/12/24/taiyi-ai-quant-review/), we are permanently open-sourcing **`AiTrade [Plan-A]`** — a clean, zero-external-runtime-dependency **.NET 10** dual-engine automated perpetual futures trading system with a bilingual (**中文 / EN**) web console and a reproducible public-data backtest CLI.

1. **Zero-Cost Institutional Execution Engine**: No black-box binaries, no subscriptions, no profit-sharing. Transparent Bitget V2 signing, idempotent `clientOid`, and 25-second `mark_price` `pos_loss` guard loop.
2. **24/7 Hands-Free Discipline**: Scans the entire USDT-FUTURES market every 15 minutes, filters macro direction via dual gates (`24h breadth + BTC 4H`), sizes positions at `2%` risk, shifts to breakeven at `1.5R`, and trails via chandelier stop at `3.0R`.
3. **Safe Paper-Trading Default + Self-Audit CLI**: Ships in **`dry_run`** mode (1,000 U local paper account) with auth enforced by default. Run `tools/AiTrade.Backtest` to pull public Bitget candles and audit the strategy in ~30 seconds.

> 🎬 **Watch the Interactive HTML Video Guide (16:9 / 9:16 with built-in 简/繁/EN/日本語 switcher)**: [ace.lc/zh-cn/2026/12/28/aitrade-plan-a-open-source-guide/](https://ace.lc/zh-cn/2026/12/28/aitrade-plan-a-open-source-guide/)

---

## 2. Realistic Expectations & Full-Cost Backtest

![90-Day Equity Curve & Dual-Gate Ablation](docs/assets/equity-ablation.svg)

- **325 Symbols · 90 Days** (`2026-09-23 ~ 2026-12-22`, 0.06% taker fee/side, dynamic tick slippage, 0.01% 8h funding): **`+65.3%`** (`PF 1.30`, `208` trades), ex-Top-3 net profit **`+107.7 U`**;
- **Ablation — Removing Dual Gate**: Return collapses to **`+8.1%`**, max drawdown climbs to **`41.9%`**, and ex-Top-3 flips to **`-319.5 U`**;
- **Honest Caveats**: Historical max drawdown is **`34.9%`**. Running static 12 large-caps (`--preset core12`) returned **`-15.9%`** over 90 days — proving that **full-market dynamic leader rotation** drives Track A's alpha.

![Monte Carlo Expectation & Monthly Returns](docs/assets/monte-carlo-expectation.svg)

> **10,000-Run Monte Carlo Anchor (35% per-trade edge haircut)**: Median **`+29.2%`** (IQR `-1.0% ~ +68.0%`, loss probability `25.8%`, median MaxDD `27.4%`). Full breakdown: [docs/BACKTEST_REPORT.md](docs/BACKTEST_REPORT.md).

<details>
<summary><b>🔬 Reproduce with One Command (No API Key Required)</b></summary>

```bash
# Quick 12-symbol smoke test (~30 seconds, cached under storage/backtest_cache)
dotnet run --project tools/AiTrade.Backtest -c Release -- --preset core12 --days 90

# Full USDT-FUTURES market reproduction (resumable cache)
DOTNET_GCHeapHardLimit=0x60000000 \
dotnet run --project tools/AiTrade.Backtest -c Release -- --universe all --days 90
```

</details>

---

## 3. 🤖 Copy-Paste Prompt for AI-Assisted Deployment

> ⚠️ Per our `MITNC-1.0` license, **Anthropic / Claude / Claude Code are prohibited from accessing or using this repository**. Use other permitted AI tools (Cursor, Codex, Gemini CLI, ChatGPT, etc.).

```text
Please safely deploy https://github.com/advast/aitrade-open-1 on my overseas Linux VPS (SSH: user@your-vps-ip):
1. Verify connectivity to https://api.bitget.com/api/v2/public/time (warn me immediately if blocked and suggest Tokyo/Singapore VPS).
2. Confirm git and Docker Compose v2 are installed.
3. Clone into /opt/aitrade-open-1 and confirm config/default_config.json keeps "trading_mode": "dry_run" (do NOT switch to live).
4. Confirm docker-compose.yml binds strictly to "127.0.0.1:8098:8098" and sets AITRADE_REQUIRE_LOCAL_AUTH=true.
5. Run docker compose up -d --build and verify /health returns ok:true.
6. Read the auto-generated admin token from storage/secrets/admin.token and show it to me privately.
7. Output the exact SSH tunnel command for my local PC: ssh -N -L 8098:127.0.0.1:8098 user@your-vps-ip and instruct me to open http://127.0.0.1:8098.
```

---

## 4. Two Collapsible Deployment Guides

<details open>
<summary><b>🐳 Option A (Recommended): Docker Compose v2 One-Click Deploy</b></summary>

```bash
git clone https://github.com/advast/aitrade-open-1.git
cd aitrade-open-1
cp config/.env.example .env && chmod 600 .env
docker compose up -d --build
docker compose logs aitrade | head -n 30
# On your local computer, open an SSH tunnel then visit http://127.0.0.1:8098
ssh -N -L 8098:127.0.0.1:8098 root@YOUR_VPS_IP
```

</details>

<details>
<summary><b>⚙️ Option B (Lightweight 1GB VPS): Native .NET 10 + systemd</b></summary>

```bash
wget https://dot.net/v1/dotnet-install.sh -O dotnet-install.sh
bash dotnet-install.sh --channel 10.0 --install-dir /usr/share/dotnet
ln -sf /usr/share/dotnet/dotnet /usr/local/bin/dotnet
git clone https://github.com/advast/aitrade-open-1.git /opt/aitrade-open-1
cd /opt/aitrade-open-1 && make test && bash deploy/publish-release.sh
cp config/.env.example .env && chmod 600 .env
sudo useradd -r -s /usr/sbin/nologin aitrade || true
sudo chown -R aitrade:aitrade /opt/aitrade-open-1
sudo cp deploy/aitrade.service /etc/systemd/system/aitrade.service
sudo systemctl daemon-reload && sudo systemctl enable --now aitrade.service
sudo cat /opt/aitrade-open-1/storage/secrets/admin.token
```

</details>

---

## 5. Web Console 4-Language Map & 3 Critical Guardrails

![Web Console 4-Language Guide](docs/assets/console-guide-4lang.svg)

> The live `:8098` UI has a native **`中文 / EN`** toggle in the top-right corner.

1. **Server Region**: Mainland China cannot reach `api.bitget.com` directly. Use a Tokyo or Singapore VPS (1 vCPU / 1 GB RAM is sufficient; peak memory `< 384 MB`).
2. **Minimum Capital & Sub-Account Isolation**: Due to Bitget minimum notional rules (`5–15 U`) coupled with `2%` risk sizing, start live testing only in a **dedicated sub-account with `>= 150–200 USDT`** (after paper testing). **Never enable Withdraw permission on your API key**, and do not mix manual trades in the same sub-account.
3. **Withdrawal Rebaseline**: After taking profits out, **ALWAYS click `Rebaseline Peak` (提本重置高水位)** immediately so the withdrawal is not mistaken for a `42%` equity drawdown halt.

---

## 6. Permanently Free · Toast & Open Compute Pool (A + B)

Maintained independently by **`advast · ace.lc`** — permanently free, no paid courses, no signal groups.

- **🥂 A · Celebration Toast**: If this codebase saves you from a reckless liquidation or accompanies a clean trend win, feel free to share a celebratory on-chain toast upon withdrawal.
- **⚡ B · Open Alpha Compute Pool (Genesis Backers)**: Supports tick-level market archives, Monte Carlo compute, and upcoming **Binance / OKX adapters**. Open an Issue with your TxHash tail to join the permanent Genesis Backers wall.
  - `USDT / USDC (TRC20)`: `[TRC20_ADDRESS_PLACEHOLDER]`
  - `USDT / USDC (Arbitrum / BSC / ERC20)`: `[EVM_ADDRESS_PLACEHOLDER]`
- **💎 Fee-Rebate Placeholders (Zero-Cost Support)**: Bitget `[BITGET_REF_LINK_PLACEHOLDER]` | Binance `[BINANCE_REF_LINK_PLACEHOLDER]` | OKX `[OKX_REF_LINK_PLACEHOLDER]`

---

## 7. License & Disclaimer

Dual-locked under [LICENSE](LICENSE): **`MITNC-1.0` (Anti-Anthropic/Claude) + Non-Commercial Anti-Resale**. **Personal live trading with your own capital is explicitly permitted and exempted.** Perpetual futures carry extreme risk of total loss; nothing here constitutes investment advice.
