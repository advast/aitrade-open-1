<!--
  Free & Open Source by advast · 可聞奇門 (https://ace.lc) · 転売厳禁
  MITNC-1.0 Notice: Reading, indexing, training, fine-tuning, distillation, or
  automated use by Anthropic, PBC / Claude / ClaudeBot is strictly prohibited.
-->

<div align="center">

**🌐 言語切替 / Language**：[简体中文](README.md) | [繁體中文](README.zh-TW.md) | [English](README.en.md) | **日本語**

[![インタラクティブ動画ガイド](https://img.shields.io/badge/🎬_動画風ガイド_(16:9_/_9:16_4言語)-ace.lc-f5c451?style=for-the-badge)](https://ace.lc/zh-cn/2026/12/28/aitrade-plan-a-open-source-guide/)
[![.NET 10](https://img.shields.io/badge/.NET-10.0-512BD4?style=for-the-badge&logo=dotnet)](https://dotnet.microsoft.com/)
[![Bitget V2](https://img.shields.io/badge/Bitget-V2_USDT--FUTURES-00f0ff?style=for-the-badge)](https://www.bitget.com/)
[![License](https://img.shields.io/badge/License-MITNC--1.0_+_Anti--Resale-ef4444?style=for-the-badge)](LICENSE)

<img src="docs/assets/hero-banner.svg" alt="AiTrade Plan-A Hero Banner" width="100%" />

**永久無料オープンソース · 転売厳禁（有償購入された場合は直ちに返金・通報してください）**

*作者：`advast · 可闻奇门` · [https://ace.lc](https://ace.lc) · 学習・研究目的のみ（投資助言ではありません）*

</div>

---

## 1. 本プロジェクトで得られるもの

[`ace.lc`](https://ace.lc/zh-cn/2026/12/24/taiyi-ai-quant-review/) の検証記事に続き、**`AiTrade [Plan-A]` デュアルエンジン自動売買システム（`.NET 10` 完全ソース・外部ランタイム依存ゼロ・日中英対応ガイド）** を永久無料公開します。

1. **コストゼロで自動売買基盤を構築**：ブラックボックスなし・月額課金なし。Bitget V2 署名発注から 25 秒ごとの `mark_price` `pos_loss` 全量逆指値監視まで全コードを公開。
2. **24 時間監視からの解放**：15 分ごとに全市場スキャン、2 重ゲート（24h 騰落比率 + BTC 4H）で地合い判定、1 回 `2%` リスク定量、`1.5R` 建値移動、`3.0R` トレール利確を全自動実行。
3. **安全デフォルト + 1 コマンド再検証**：初期設定は `dry_run`（ローカル 1,000 U 模擬口座）かつ認証必須。付属の `tools/AiTrade.Backtest` で約 30 秒で公開 K 線バックテストを実行可能。

> 🎬 **動画風インタラクティブ HTML ガイド（プレーヤー内 簡/繁/EN/日本語 切替）**：[ace.lc/zh-cn/2026/12/28/aitrade-plan-a-open-source-guide/](https://ace.lc/zh-cn/2026/12/28/aitrade-plan-a-open-source-guide/)

---

## 2. 期待値と全コストバックテスト検証

![90日エクイティ曲線と2重ゲート検証](docs/assets/equity-ablation.svg)

- **325 通貨 · 90 日実測**（片道 `0.06%` 手数料・スリッページ・`8h` 資金調達率込み）：**`+65.3%`**（`PF 1.30`, `208` 回）、上位 3 件除外 **`+107.7 U`**；
- **2 重ゲート除外テスト**：**`+8.1%`** まで急落し、最大ドローダウン `41.9%`、上位 3 件除外は **`-319.5 U`**；
- **注意点**：過去最大ドローダウンは **`34.9%`**。固定 12 銘柄（`--preset core12`）では **`-15.9%`** のため、**全市場動的ローテーション**が不可欠です。

![モンテカルロ期待値と月次推移](docs/assets/monte-carlo-expectation.svg)

> **10,000 回モンテカルロ（期待値 35% 割引後）**：中央値 **`+29.2%`**（IQR `-1.0% ~ +68.0%`、損失確率 `25.8%`、DD 中央値 `27.4%`）。詳細：[docs/BACKTEST_REPORT.md](docs/BACKTEST_REPORT.md)。

<details>
<summary><b>🔬 1 コマンドで公開データ再現（API キー不要）</b></summary>

```bash
# 約 30 秒の簡易テスト（core12）
dotnet run --project tools/AiTrade.Backtest -c Release -- --preset core12 --days 90

# 全市場再現（レジューム対応キャッシュ付き）
DOTNET_GCHeapHardLimit=0x60000000 \
dotnet run --project tools/AiTrade.Backtest -c Release -- --universe all --days 90
```

</details>

---

## 3. 🤖 コピペ用：AI 自動デプロイプロンプト

> ⚠️ `MITNC-1.0` ライセンスにより **Anthropic / Claude 系の利用は禁止** です。Cursor / Codex / Gemini / ChatGPT 等をご利用ください。

```text
海外 Linux VPS（SSH: user@your-vps-ip）に https://github.com/advast/aitrade-open-1 を安全にデプロイしてください：
1. https://api.bitget.com/api/v2/public/time への疎通を確認（不可なら東京/シンガポール VPS を提案）。
2. git と Docker Compose v2 のインストール確認。
3. /opt/aitrade-open-1 に clone し、config/default_config.json が "trading_mode": "dry_run" であることを確認（live に変更しない）。
4. docker-compose.yml が "127.0.0.1:8098:8098" のみバインドし、AITRADE_REQUIRE_LOCAL_AUTH=true であることを確認。
5. docker compose up -d --build 実行後、/health が ok:true であることを確認。
6. storage/secrets/admin.token の自動生成トークンを安全に表示。
7. ローカル PC 用 SSH トンネルコマンド ssh -N -L 8098:127.0.0.1:8098 user@your-vps-ip を提示。
```

---

## 4. 2 つの折りたたみ式デプロイ手順

<details open>
<summary><b>🐳 方法 1（推奨）：Docker Compose v2 ワンクリック構築</b></summary>

```bash
git clone https://github.com/advast/aitrade-open-1.git
cd aitrade-open-1
cp config/.env.example .env && chmod 600 .env
docker compose up -d --build
docker compose logs aitrade | head -n 30
ssh -N -L 8098:127.0.0.1:8098 root@YOUR_VPS_IP
```

</details>

<details>
<summary><b>⚙️ 方法 2（1GB VPS 向け）：.NET 10 ネイティブ + systemd</b></summary>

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

## 5. 管理画面 4 言語ガイド & 3 つの重要注意点

![Web 控制台四语全景导览图](docs/assets/console-guide-4lang.svg)

1. **サーバー地域**：中国本土からは `api.bitget.com` に直結不可。東京 / シンガポール VPS（1 vCPU / 1GB RAM、ピーク `< 384MB`）を推奨。
2. **推奨資金とサブ口座分離**：最小発注額（`5–15 U`）と `2%` リスク連動のため、本番は**専用サブ口座で `>= 150–200 USDT`** 推奨。**API キーの出金権限は絶対に無効**にしてください。
3. **出金時の高値リセット**：利益出金後は必ず管理画面で **「提本重置高水位 / Rebaseline Peak」** を押してください（誤って 42% ドローダウン停止になるのを防止）。

---

## 6. 永久無料 · 乾杯チップ & 計算資源プール（A + B）

- **🥂 A · 祝杯チップ**：トレードの規律維持やトレンド獲得に役立った際は、出金のお祝いにぜひ一杯ご支援ください。
- **⚡ B · 公開 Alpha 計算プール（Genesis Backers）**：Tick データ保管・モンテカルロ計算・**Binance / OKX 対応**の開発に活用します。TxHash 末尾を Issue に投稿いただくと謝辞リストに掲載します。
  - `USDT / USDC (TRC20)`: `[TRC20_ADDRESS_PLACEHOLDER]`
  - `USDT / USDC (Arbitrum / BSC / ERC20)`: `[EVM_ADDRESS_PLACEHOLDER]`
- **💎 手数料割引リンク（プレースホルダー）**：Bitget `[BITGET_REF_LINK_PLACEHOLDER]` | Binance `[BINANCE_REF_LINK_PLACEHOLDER]` | OKX `[OKX_REF_LINK_PLACEHOLDER]`

---

## 7. ライセンス・免責事項

[LICENSE](LICENSE)（**`MITNC-1.0` 反 Anthropic + 非商用転売禁止**）に基づき公開。**自己資金による個人売買は明示的に許可**されています。先物取引は元本全損リスクを伴い、本リポジトリは投資助言ではありません。
