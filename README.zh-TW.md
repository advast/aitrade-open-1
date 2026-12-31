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

**原始碼永久免費公開 · 嚴禁倒賣**  ·  [advast · 可闻奇门 · ace.lc](https://ace.lc)

</div>

**第一次開啟，會動用真錢嗎？** AiTrade [Plan-A] 會按寫好的規則，自動買賣 Bitget 的加密貨幣合約。合約跟著價格漲跌結算盈虧。剛下載的程式預設用 1,000 USDT 的模擬資金練習，不向交易所發真實訂單。USDT 是這裡計算餘額的單位。

如果你在橫幅上看到了 **+153.4%**，請同時看兩個數字。那次模擬中，帳戶曾從高點跌去 **19.6%**。另一場只看 12 個幣種的模擬，最後虧了 **17.2%**（回撤 **30.4%**）。實盤會動用真錢，可能損失全部本金。

[看四語互動教學](https://ace.lc/zh-tw/2026/12/28/aitrade-plan-a-open-source-guide/) · [讀完整回測報告](docs/BACKTEST_REPORT.md) · [回顧這個專案的由來](https://ace.lc/zh-tw/2026/12/24/taiyi-ai-quant-review/)

## 先選你想看的結果

- **想看過去會怎樣？** 讓程式按照過去的價格模擬買賣，這叫**回測**。不需要交易所帳戶或金鑰。下面先試這個。
- **想看今天會怎樣？** 讓程式跟著現在的價格記一筆虛擬帳，這叫**模擬盤**。按後面的安裝步驟開啟面板即可。
- **只想看懂報告？** 可以直接讀下表，不用裝軟體。

## 兩次測試，為什麼一次賺、一次虧？

兩次都從 1,000 USDT 開始，各測 90 天。表中日期按世界時（UTC）計算，年份均為 2026 年。

| 幣種數 | 日期 | 盈虧 | 最大回撤 |
| --- | --- | ---: | ---: |
| 460 | 10/02 至 12/31 | +153.4% | 19.6% |
| 12 | 10/02 至 12/31 | −17.2% | 30.4% |

**兩次測試覆蓋同一天段（起止僅差 15 分鐘），但幣種數量差很多。** 左邊掃描了當時全部 460 個合規非 RWA 永續合約，右邊是入門預設的 12 個核心幣。歷史結果不代表未來，換個時間再跑，數字也可能不同。

**怎樣理解「最大回撤」？** 假設餘額從 1,000 漲到 1,200，再跌到 900。從高點少了 300，除以 1,200 就是 25%。整段時間裡，按這個方法算出的最大跌幅就是最大回撤。即使最後賺錢，中間也可能跌得很深。

<details>
<summary>看懂橫幅裡的 PF、+75.5% 和 −489 U</summary>

- **PF 1.67** 表示這次回測中，賺錢的單子合計每賺 1.67 USDT，虧錢的單子合計就虧了約 1 USDT。
- **+75.5%** 來自另一項實驗。把 203 筆模擬交易的結果反覆抽取，假設平均每筆少賺 35%，模擬 10,000 次。把結果從低到高排，中間的數是 +75.5%。其中 **8.8%** 的模擬最後虧錢。這個比例只描述這組假設。
- **−489 U** 用了兩個條件。先關掉第二套規則裡的兩道市場檢查，再從已平倉的交易裡扣掉最賺錢的三筆，剩下的交易合計虧了約 489 USDT（整組 −7.4%，並於 12 月 4 日觸發 42% 回撤熔斷）。

[開啟資金變化圖](docs/assets/equity-ablation.svg) · [開啟重複模擬圖](docs/assets/monte-carlo-expectation.svg)

</details>

## 在電腦上試一次回測

先安裝 [Git](https://git-scm.com/downloads) 和 [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)。電腦需要能存取 Bitget 的公開行情。開啟終端機，第一次先下載專案。

```bash
git clone https://github.com/advast/aitrade-open-1.git
cd aitrade-open-1
```

進入專案目錄後，執行下面這條命令。它預設挑 12 個幣種，用最近 90 天的價格測試。

```bash
dotnet run --project tools/AiTrade.Backtest -c Release -- --preset core12 --days 90
```

**跑完先找 `Baseline` 這一行。** `Ret` 看最後賺虧多少，`MaxDD` 看中途從高點最多跌了多少，`Trades` 看完成了幾筆。上方 `Symbols` 顯示實際載入的幣種數，`Eval` 顯示日期。如果出現 `Skipping`，先看哪些資料沒下載成功。

<details>
<summary>想測試更多幣種，或把報告儲存下來？</summary>

用下面的命令掃描當前全部符合條件的合規非 RWA 永續合約（保留歷史每根 15 分鐘 K 線的 ≥300 萬成交額動態門檻）。第一次下載需要更久，幣種數量隨市場變化。

```bash
dotnet run --project tools/AiTrade.Backtest -c Release -- --universe all --min-fetch-vol 0 --days 90
```

要儲存結果，在任一回測命令末尾加 `--out-json ./my_report.json`。行情快取在 `storage/backtest_cache/`。遇到連線錯誤，先檢查網路能否存取 [Bitget 公共時間介面](https://api.bitget.com/api/v2/public/time)，無需填寫金鑰。

</details>

## 程式怎麼決定買賣？

「雙引擎」指兩套規則一起工作。程式每 15 分鐘檢查一次市場。

1. **看交易活躍的幣。** 第一套規則留意價格是否衝出之前的範圍，也會判斷衝高後又跌回來的情況。程式碼中叫 `LSSB`。
2. **先看大盤，再找漲跌明顯的幣。** 第二套規則先數過去一天有多少幣在漲，再看比特幣最近幾段 4 小時的走勢。方向不合適，就暫停這一方向的新交易。這兩道檢查叫「雙門控」，只管第二套規則。

**程式怎樣計算買多少？** 假設帳戶裡有 1,000 USDT，程式先按預設的 2% 算出每筆計劃承受的損失是 20 USDT，再根據買入價和止損價的距離算出數量。價格跳動時，即使設定了止損，實際損失也可能更大。

## 跟著現在的行情開模擬盤

已有上面的專案目錄就不用再下載。下面兩種安裝方式選一種。首次體驗請用新目錄，舊目錄中儲存的配置可能覆蓋預設設定。啟動前開啟 `config/default_config.json`，確認 `trading_mode` 寫的是 `dry_run`。如果檔案缺失或模式不對，先別啟動。

<details>
<summary>方式一 · 用 Docker 啟動面板</summary>

安裝 [Docker 和 Compose](https://docs.docker.com/compose/install/)，在專案目錄執行以下命令。只用 Docker 時，無需另外安裝 .NET SDK。

```bash
docker compose version
docker compose up -d --build
docker compose ps
```

在執行程式的電腦上開啟 [健康檢查](http://127.0.0.1:8098/health)。看到 `"ok":true` 代表服務已響應。首次啟動可能要等一會兒。

首次使用預設配置時，在自己的終端機執行 `docker compose exec aitrade cat /app/storage/secrets/admin.token` 檢視登入口令。只在自己的瀏覽器裡輸入。啟動日誌也可能包含口令，請勿分享。

開啟 [本地面板](http://127.0.0.1:8098)，登入後確認頂部顯示 **Dry-Run Paper**。想停止本地模擬，在同一目錄執行 `docker compose stop`。

</details>

<details>
<summary>方式二 · 在 Linux 上使用 .NET 10 和 systemd</summary>

適用於新的 Linux 安裝。需要 Git、make、.NET 10 SDK，且 `/usr/bin/dotnet` 可用。以下命令假設專案已放在 `/opt/aitrade-open-1`，當前使用者能在該目錄編譯，並有 sudo 許可權。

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

在伺服器的私人終端機執行 `sudo cat /opt/aitrade-open-1/storage/secrets/admin.token` 檢視首次生成的口令。停止模擬可用 `sudo systemctl stop aitrade.service`。

</details>

<details>
<summary>裝在遠端伺服器上，怎麼從自己的電腦開啟？</summary>

保留預設的本機存取限制。在自己的電腦上執行下面這行，把 `user` 和 `server.example` 換成實際的使用者名稱和地址。

```bash
ssh -N -L 8098:127.0.0.1:8098 user@server.example
```

讓這個終端機保持開啟，再存取 [本地面板](http://127.0.0.1:8098)。如果電腦上已經啟動了另一套面板，先確認自己連的是哪一套。

</details>

<details>
<summary>請 AI 幫忙安裝時，可以複製這段話</summary>

請使用[許可協議](LICENSE)允許的工具。不要把密碼、私鑰或登入口令填進提示詞。

```text
請在新目錄安裝 https://github.com/advast/aitrade-open-1 ，只執行本地模擬盤。
先確認 Git、Docker Compose 和 Bitget 公開行情可用。不要覆蓋已有服務或資料。
檢查 config/default_config.json 中 trading_mode 為 dry_run，且沒有舊執行配置。
保留 127.0.0.1:8098 和 AITRADE_REQUIRE_LOCAL_AUTH=true。不要接入交易所帳戶。
用 docker compose up -d --build 啟動。檢查 /health，報告服務是否可用。
只告訴我如何在自己的終端機檢視口令。不要讀取或輸出金鑰、口令或啟動日誌。
若部署在遠端伺服器，給出 SSH 隧道示例。
```

</details>

## 登入後先看哪裡？

1. **看模式。** `dry_run` 用本地模擬資金。Bitget 交易所模擬環境另需專用模擬金鑰。`live` 可能發出真實訂單。初次練習保持 `dry_run`，不用填任何金鑰。
2. **看餘額和記錄。** 在「成交与操盘记录」裡核對每筆模擬交易。暫時沒有交易時，先看行情時間是否更新，條件未滿足也會等待。
3. **看風險。** 止損是價格到達設定位置時嘗試退出。它不能保證按指定價成交。預設從高點跌去 42% 時暫停新開倉，已有持倉仍可能繼續虧損。

[放大檢視面板四語對照圖](docs/assets/console-guide-4lang.svg) · 面板可切換中文和英文，圖解與教學另有繁體中文和日語。

<details>
<summary>已有真實帳戶的讀者準備接入前，先快速核對這 3 條</summary>

- 把自動策略和手動交易分開放到獨立子帳戶，避免程式誤讀持倉；完整步驟與許可權勾選見下方[<ins>Bitget API 獲取與實盤對接指南</ins>](#怎麼獲取-bitget-api-並對接實盤)。
- 不要給 API 開啟提幣或劃轉許可權，也不要把金鑰、登入口令或完整日誌發給別人。
- 提走資金或調整本金後，先核對出入金、持倉和真實盈虧，再用「提本重置高水位」更新基準。

</details>

## 怎麼獲取 Bitget API 並對接實盤？

剛接觸時，請按 **本地模擬盤 → Bitget 官方模擬盤 → 獨立子帳戶小資金實盤** 的順序推進。不要跳過前兩步直接上真錢；實盤會動用真實資金，可能損失全部本金。

### 1. 三個階段分別怎麼選？

| 階段與模式 | 需要準備什麼 | 資金風險與驗證目標 |
| --- | --- | --- |
| **① 本地模擬盤**（`dry_run`） | 無需帳戶和金鑰，啟動預設即用 | 零資金風險；先熟悉介面、訊號節奏和日誌 |
| **② Bitget 官方模擬盤**（`PapTrading=1`） | Bitget 模擬盤頁面**單獨建立的模擬 API** | 零真錢風險；走通真實下單、持倉同步和 `pos_loss` 止損鏈路 |
| **③ Bitget 實盤**（`Live` / `PapTrading=0`） | 獨立子帳戶、U 本位合約入金及實盤 API | **真實盈虧風險**；確認前兩步穩定後，再用小資金接入 |

### 2. 獲取 Bitget V2 API 金鑰（4 步操作 + 許可權勾選表）

1. **準備獨立子帳戶並劃轉 USDT。** 建議專門開一個 Bitget 子帳戶只跑本程式（未開戶可先看下方[<ins>交易所手續費優惠表</ins>](#手續費減免與開源打賞)）。把準備測試的 USDT 劃轉到該帳戶的 **U 本位合約帳戶（USDT-FUTURES）**，建議起步 **150–200 USDT**（匹配預設 2% 風險計算和最小下單額），並在接入前清空該子帳戶原有持倉與掛單。
2. **查詢伺服器公網 IP。** 中國大陸網路通常無法直連 Bitget 介面，推薦將程式部署在東京、新加坡等海外輕量伺服器上。在伺服器終端機執行 `curl -s https://ifconfig.me`，記下返回的固定 IPv4 地址，稍後填進 API 白名單。
3. **在 Bitget 建立 API 金鑰。** 登入 Bitget 網頁端或 App，進入 **API 管理** → **建立 API 金鑰** → 選擇 **系統生成**，填好備註名，並自己設定一個 **Passphrase（API 口令）** 牢記。注意：這個口令是你給這把 API 設定的專用密碼，**不是**你的 Bitget 登入密碼。
4. **按最小許可權勾選並儲存三項憑證。** 對照下表逐項核對，建立完成後**當場儲存 `API Key`、`Secret Key`（通常只顯示一次）和自設的 `Passphrase`**。切勿發給他人，也不要貼進 AI 聊天框或 GitHub Issue。

| 配置項 | 設定要求 | 原因說明 |
| --- | --- | --- |
| 金鑰型別 | **系統生成（HMAC-SHA256）** | 程式使用 HMAC 簽名，不支援自行上傳 RSA 公鑰 |
| 許可權級別 | **讀寫（Read-Write）** | 需要讀取餘額持倉，並傳送開平倉與止損委託 |
| **合約（訂單 + 持倉）** | **✅ 必須勾選** | 覆蓋下單、撤單、設定全倉/槓桿及 `pos_loss` 硬止損 |
| **提幣 / 內部劃轉** | **❌ 嚴禁勾選** | 即使金鑰意外洩露，對方也無法轉走帳戶資金 |
| 現貨 / 理財 / 跟單 | **❌ 不要勾選** | 最小許可權原則，程式只交易 U 本位永續合約 |
| IP 白名單 | **✅ 強烈建議綁定伺服器公網 IP** | 限制呼叫來源，並避免未綁 IP 金鑰 90 天到期失效 |

### 3. 在控制台填入金鑰並啟用實盤（推薦）

<img src="docs/assets/bitget-live-onboarding.svg" alt="Bitget V2 API 獲取與實盤接入四步流程圖" width="100%" />

1. 登入本地管理面板，點選頂部 **API 金鑰**。
2. 依次填入 **`API Key`**、**`Secret Key`**、**`Passphrase`**。
3. 在 **交易環境** 裡先選 **`Bitget 模擬盤 (PapTrading=1)`**（填寫 Bitget 模擬盤專用 Key）；驗證完整下單和止損保護無誤後，再重新開啟彈窗，換填實盤 Key 並選 **`Bitget 實盤交易 (Live)`**。
4. **`API Base URL`** 保持預設 `https://api.bitget.com`。
5. 點選 **儲存並預檢啟用實盤**。程式會自動以 `0600` 許可權把憑證寫入本機 `storage/secrets/credentials.json`，依次核對餘額、持倉與掛單，嘗試同步 **全倉（`crossed`）** 與 **4 倍槓桿（`4x`）**，並自動相容 **單向持倉（`one_way_mode`）** 和 **雙向持倉（`hedge_mode`）**。
6. 看到 **`連線成功！帳戶淨值 XX.XX USDT，持倉模式 ...，已確認 4x 槓桿`** 即表示對接完成，頂部狀態列會顯示真實模式和 `PosMode`。平時需要停用或救急時，記住三個按鈕：**切換模式**（隨時切回本地 `dry_run`）、**緊急全平 & 熔斷**（平掉持倉並暫停開倉）、**提本重置高水位**（出入金或提現核對後更新回撤基準）。

<details>
<summary>備選方式 · 透過 .env 環境變數配置（注意優先順序）</summary>

如果不方便在彈窗裡填寫，也可以在專案根目錄用 `.env` 檔案配置。注意：**不要把真實金鑰提交到 Git 或分享給別人**。

```bash
cp config/.env.example .env && chmod 600 .env
# 用文字編輯器開啟 .env，按需填寫：
# BITGET_API_KEY=<從 Bitget 複製的 API Key>
# BITGET_SECRET_KEY=<從 Bitget 複製的 Secret Key>
# BITGET_PASSPHRASE=<建立 API 時自設的口令>
# BITGET_PAPTRADING=1    # 1=Bitget 官方模擬盤，0=Bitget 實盤
# BITGET_BASE_URL=https://api.bitget.com
```

- **生效方式：** 重啟服務後，登入面板點選頂部 **切換模式** 觸發預檢接入（預設 `config/default_config.json` 仍為 `dry_run`，僅改 `.env` 不會跳過模擬盤自動下實盤單）。
- **優先順序坑點：** 如果 `storage/secrets/credentials.json` 已經存在且包含有效憑證，它會**優先覆蓋** `.env` 裡的 Bitget 憑證；要改用 `.env`，需先核對並處理該檔案或在面板裡直接更新。

</details>

### 4. 實盤對接常見報錯速查表

| 現象 / 報錯關鍵詞 | 常見原因 | 解決辦法 |
| --- | --- | --- |
| `40009` / 簽名失敗 / 金鑰無效 | 粘錯空格、口令填成登入密碼，或模擬盤與實盤 Key 選反 | 重新核對三項憑證；確認 `PapTrading=1` 用模擬盤 Key、`Live` 用實盤 Key |
| `40037` / IP 不在白名單 | 伺服器出口 IP 和 Bitget 後臺填寫的 IP 不一致 | 在伺服器執行 `curl -s https://ifconfig.me`，把實際 IPv4 補進白名單 |
| `40014` / 許可權不足 | 未選讀寫許可權，或漏勾合約（訂單/持倉） | 在 Bitget 確認 API 為讀寫，且已勾選合約訂單與持倉許可權 |
| 帳戶淨值顯示 `0.00 USDT` | 資金還在現貨/資金帳戶，未劃轉到合約帳戶 | 將 USDT 劃入該子帳戶的 **U 本位合約帳戶（USDT-FUTURES）** 後再預檢 |
| 設定槓桿或全倉模式失敗 | 該子帳戶存在未平倉位或未撤掛單 | 先在交易所核對並清理舊持倉/掛單，或確認目標幣種槓桿上限 |
| 連線超時 / 無法存取 `api.bitget.com` | 所在網路無法直連 Bitget 介面 | 檢查網路連通性，或改用東京、新加坡等海外伺服器部署 |

## 手續費減免與開源打賞

### 1. 常用交易所快捷註冊與手續費優惠表

無論手動買賣、網格交易還是執行自動程式，每次成交都會產生手續費。如果你準備註冊獨立帳戶隔離風險，可透過下表**帶下劃線的快捷入口**註冊（或填寫對應邀請碼）獲取手續費優惠，同時也能零額外成本支援本專案持續維護。

| 交易所 | 平臺特點與定位 | 快捷註冊入口 | 專屬邀請碼 | 手續費優惠與福利說明 |
| --- | --- | :---: | :---: | --- |
| **Bitget** | 本專案實盤預設介面 | [<ins>Bitget 快捷註冊</ins>](https://partner.bitget.expert/bg/ML727G) | `zeaj` | 邀請生效後，普通客戶可獲得 **現貨手續費 10% 折扣** 福利 |
| **Binance 幣安** | 綜合現貨與合約交易所 | [<ins>幣安快捷註冊</ins>](https://www.bsmkweb.net/register?ref=53705859) | `53705859` | 註冊活動享 **現貨優惠 20% / 合約優惠 10%** 手續費 |
| **Pionex 派網** | 網格機器人智慧交易所 | [<ins>派網快捷註冊</ins>](https://www.pionex.com/zh-CN/signUp?r=0yzwWTxqrzn) | `0yzwWTxqrzn` | 用該連結註冊獲手續費優惠：**10%（現貨）/ 7%（手動合約）/ 7%（合約機器人）** |
| **Kraken 海妖** | 老牌合規加密貨幣交易所 | [<ins>海妖快捷註冊</ins>](https://invite.kraken.com/JDNW/k1pqesw0) | `hfd7w98r` | 快捷註冊通道，按平臺當期邀請規則享受新人權益 |

點選表中帶下劃線的快捷入口會自動帶入邀請碼；若在手機 App 內註冊，可手動填寫對應邀請碼。各平臺活動細則與適用範圍以交易所官方頁面為準。

<img src="docs/assets/support-perks-matrix.svg" alt="四大交易所手續費減免與鏈上贊助總覽圖" width="100%" />

### 2. 順勢留餘 · 慶功打賞與開源算力支援

本專案由 `advast · 可聞奇門`（[ace.lc](https://ace.lc)）獨立研發，**原始碼永久免費公開、嚴禁倒賣；作者不出售課程、不帶單，也沒有收費群**。下載程式碼、跑歷史回測或開本地模擬盤，都無需向作者轉帳。

交易講究「順勢留餘」。如果這套免費公開的程式碼和實測資料幫你看清了風險、避開了一次盲目重倉扛單，或者在你盈利提現時想討個好彩頭——歡迎隨喜請作者喝一杯鏈上「慶功酒」。打賞完全自願，專項用於分擔歷史 K 線資料儲存、萬次蒙特卡洛回測伺服器算力，以及後續 **Binance / Pionex / Kraken 多交易所介面**的開源研發。

| 打賞幣種 | 轉帳網路（請嚴格核對鏈名） | 鏈上收款地址 |
| :---: | :---: | --- |
| **USDT** | `Tron (TRC20)` | `TCU7a8PooWzDSyfD58A13CELTXASfm1bGK` |
| **USDC** | `Solana` | `AKy7soszmxho5PEJ9LRHy6uTkdbTcda3LcwELEsJMsQE` |

鏈上轉帳前請務必核對**幣種**與**網路名稱**（`USDT` 請選 `Tron (TRC20)`，`USDC` 請選 `Solana`），轉錯網路無法找回。打賞後如願留名，歡迎在 [Issues](https://github.com/advast/aitrade-open-1/issues) 留下交易雜湊（TxHash）尾號與暱稱（請勿附帶個人隱私資訊），計入儲存庫開源致謝記錄。

## 繼續瞭解這個專案

[完整回測報告](docs/BACKTEST_REPORT.md) · [策略規則與引數](docs/STRATEGY_GUIDE.md) · [部署與介面](docs/PLAN_A_ARCHITECTURE.md) · [舊版實盤教訓](docs/BITGET_LIVE_LESSONS.md)

**反饋與共建。** 歡迎在 [Issues](https://github.com/advast/aitrade-open-1/issues) 提交去掉個人資訊的復現步驟，或幫忙校對四語教學。

**使用範圍。** 個人學習、研究、模擬交易和使用本人資金交易等用途須遵守 [許可協議](LICENSE)。禁止倒賣、收費代部署及協議列明的其他商用方式，禁止 Anthropic 和 Claude 使用本專案。

本文供學習和研究。回測和模擬盤都不能預測將來的收益，合約交易可能損失全部本金。
