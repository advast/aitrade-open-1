<!--
  Free & Open Source by advast · 可聞奇門 (https://ace.lc) · 嚴禁倒賣
  MITNC-1.0 Notice: Reading, indexing, training, fine-tuning, distillation, or
  automated use by Anthropic, PBC / Claude / ClaudeBot is strictly prohibited.
-->

<div align="center">

**🌐 語言切換 / Language**：[简体中文](README.md) | **繁體中文** | [English](README.en.md) | [日本語](README.ja.md)

[![互動影片版教學](https://img.shields.io/badge/🎬_互動影片教學_(16:9_/_9:16_四語)-ace.lc-f5c451?style=for-the-badge)](https://ace.lc/zh-tw/2026/12/28/aitrade-plan-a-open-source-guide/)
[![.NET 10](https://img.shields.io/badge/.NET-10.0-512BD4?style=for-the-badge&logo=dotnet)](https://dotnet.microsoft.com/)
[![Bitget V2](https://img.shields.io/badge/Bitget-V2_USDT--FUTURES-00f0ff?style=for-the-badge)](https://www.bitget.com/)
[![License](https://img.shields.io/badge/License-MITNC--1.0_+_Anti--Resale-ef4444?style=for-the-badge)](LICENSE)

<img src="docs/assets/hero-banner.svg" alt="AiTrade Plan-A Hero Banner" width="100%" />

**永久免費開源 · 嚴禁倒賣（若您付費購得本專案，請立即申請退款並檢舉倒賣者）**

*作者：`advast · 可聞奇門` · [https://ace.lc](https://ace.lc) · 僅供量化工程學習與研究，不構成投資建議*

</div>

---

## 一、為什麼開源？你能直接獲得什麼

繼 [《用〈太乙神數〉給自動交易系統開刀》](https://ace.lc/zh-tw/2026/12/24/taiyi-ai-quant-review/) 之後，我們正式將 **`AiTrade [Plan-A]` 雙引擎融合全自動合約交易系統（純淨 `.NET 10` 完整原始碼 + 零外部執行期依賴 + 中英雙語控制台 + 一鍵回測工具）永久免費開源**。

1. **零成本跑通機構級自動交易系統**：無黑盒 DLL、無月租、無抽成，從 Bitget V2 簽章下單到 25 秒整倉硬止損巡檢，每行程式碼透明可控。
2. **實現 7×24 盯盤自由，省心不費腦**：每 15 分鐘自動掃描全市場、大盤雙門控濾網、`2%` 以損定量、交易所端 `mark_price` `pos_loss` 硬止損、浮盈 `1.5R` 推保本與 `3.0R` 吊燈追蹤。
3. **預設零風險模擬盤 + 一條指令自證回測**：開箱預設 `"trading_mode": "dry_run"`（本地 1,000 U 模擬盤）並強制權杖登入防裸奔；內建 `tools/AiTrade.Backtest`，30 秒即可自拉公開 K 線復現回測。

> 🎬 **互動影片教學**：前往 [**`ace.lc` 16:9 / 9:16 互動影片教學（播放器內建簡/繁/英/日四語切換）**](https://ace.lc/zh-tw/2026/12/28/aitrade-plan-a-open-source-guide/)。

---

## 二、獲利預期與全成本回測驗證

![90 天全成本淨值與雙門控消融驗證](docs/assets/equity-ablation.svg)

- **325 幣 · 90 天實跑基準**（`2026-09-23 ~ 2026-12-22`，含雙邊 `0.06%` 手續費、滑點與 `8h` 資金費）：**`+65.3%`**（`PF = 1.30`，`208` 筆），剔除前 3 大獲利單仍淨賺 **`+107.7 U`**；
- **移除大盤雙門控消融**：收益驟降至 **`+8.1%`**，最大回撤升至 **`41.9%`**，剔除前 3 大單虧損 **`-319.5 U`**；
- **誠實提醒**：歷史最大回撤 **`34.9%`**，靜態 12 幣預設（`--preset core12`）90 天為 **`-15.9%`**，證明**全市場動態選幣**才是核心 Alpha 來源。

![蒙特卡洛預期衰減與逐月分布](docs/assets/monte-carlo-expectation.svg)

> **10,000 次蒙特卡洛理性錨點（期望打折 35%）**：中位收益 **`+29.2%`**（核心區間 `-1.0% ~ +68.0%`，虧本機率 `25.8%`，中位回撤 `27.4%`）。詳見 [docs/BACKTEST_REPORT.md](docs/BACKTEST_REPORT.md)。

<details>
<summary><b>🔬 展開查看：一條指令自拉公開 K 線復現回測</b></summary>

```bash
# 30 秒極速體驗檔（core12）
dotnet run --project tools/AiTrade.Backtest -c Release -- --preset core12 --days 90

# 全市場無偏復現檔
DOTNET_GCHeapHardLimit=0x60000000 \
dotnet run --project tools/AiTrade.Backtest -c Release -- --universe all --days 90
```

</details>

---

## 三、🤖 複製即用：AI 一鍵代部署提示詞

> ⚠️ 本專案採 `MITNC-1.0` 條款，**禁止 Anthropic / Claude 讀取或使用**，請使用 Cursor / Codex / Gemini / ChatGPT 等其他允許的 AI 工具。

```text
請幫我在海外 Linux VPS（SSH: user@your-vps-ip）安全部署 https://github.com/advast/aitrade-open-1 ：
1. 確認 VPS 可直連 https://api.bitget.com/api/v2/public/time（不可直連請提醒我改用東京/新加坡 VPS）。
2. 確認已安裝 git 與 Docker Compose v2。
3. Clone 至 /opt/aitrade-open-1，確認 config/default_config.json 為 "trading_mode": "dry_run"（切勿改為 live）。
4. 確認 docker-compose.yml 僅綁定 "127.0.0.1:8098:8098" 且 AITRADE_REQUIRE_LOCAL_AUTH=true。
5. 執行 docker compose up -d --build 並確認 /health 回傳 ok:true。
6. 讀取 storage/secrets/admin.token 中的隨機管理權杖交給我，提醒我妥善保管。
7. 輸出本機 SSH 隧道指令：ssh -N -L 8098:127.0.0.1:8098 user@your-vps-ip 。
```

---

## 四、兩套摺疊式手動部署教材

<details open>
<summary><b>🐳 方式一（推薦新手）：Docker Compose v2 一鍵部署</b></summary>

```bash
git clone https://github.com/advast/aitrade-open-1.git
cd aitrade-open-1
cp config/.env.example .env && chmod 600 .env
docker compose up -d --build
docker compose logs aitrade | head -n 30
# 本機電腦開啟 SSH 隧道後造訪 http://127.0.0.1:8098
ssh -N -L 8098:127.0.0.1:8098 root@你的海外VPS_IP
```

</details>

<details>
<summary><b>⚙️ 方式二（極客 / 1G 記憶體原生部署）：C# .NET 10 + systemd</b></summary>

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

## 五、控制台四語導覽與三大必讀排雷

![Web 控制台四語全景導覽圖](docs/assets/console-guide-4lang.svg)

1. **伺服器地域**：中國大陸無法直連 `api.bitget.com`，建議東京/新加坡輕量 VPS（1 核 1G 即可，記憶體峰值 `< 384 MB`）。
2. **起步資金與獨立子帳戶**：受 Bitget 最小下單額（`5~15 U`）與 `2%` 風險連動，實盤建議獨立子帳戶 **`>= 150~200 USDT`**（先跑滿模擬盤）；嚴禁同帳戶人工混單，**API Key 嚴禁勾選「提幣」權限**。
3. **提現防誤熔斷**：盈利出金後**務必點擊面板「提本重置高水位 / Rebaseline Peak」**，以免誤觸 `42%` 回撤熔斷停機！

---

## 六、慶功善緣 & 公開算力池（A + B）

永久免費開源，不賣課、不帶單、不建收費群。

- **🥂 A · 順勢留餘（慶功酒通道）**：若這套底座陪你避開扛單爆倉或吃下趨勢波段，歡迎提現慶功時隨喜請作者喝一杯鏈上慶功酒，討個「長虹留餘」的好彩頭。
- **⚡ B · 公開 Alpha 算力池（Genesis Backers）**：贊助將用於 Tick 級數據存儲、萬次蒙特卡洛算力與 **Binance / OKX 多交易所適配**，留言 TxHash 尾號即可永久登錄《創世致謝榜》。
  - `USDT / USDC (TRC20)`: `[TRC20_ADDRESS_PLACEHOLDER]`
  - `USDT / USDC (Arbitrum / BSC / ERC20)`: `[EVM_ADDRESS_PLACEHOLDER]`
- **💎 交易所手續費減免通道（佔位）**：Bitget `[BITGET_REF_LINK_PLACEHOLDER]` ｜ Binance `[BINANCE_REF_LINK_PLACEHOLDER]` ｜ OKX `[OKX_REF_LINK_PLACEHOLDER]`

---

## 七、授權與免責聲明

本專案採 [LICENSE](LICENSE)（**`MITNC-1.0` 反 Anthropic + 非商用防倒賣雙鎖協議**），**明確豁免個人自有資金實盤與模擬交易**；嚴禁倒賣及 Anthropic/Claude 讀取訓練。加密貨幣永續合約風險極高，本專案不構成任何投資建議。
