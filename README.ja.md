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

**ソースコードを無料公開 · 転売禁止** · [advast · 可闻奇门 · ace.lc](https://ace.lc)

</div>

**起動すると実際のお金が動くのでしょうか。** AiTrade [Plan-A] は、決めたルールに従って Bitget の暗号資産の無期限先物を売買するプログラムです。初期設定の `dry_run` では、仮想の 1,000 USDT を使ってパソコン上で練習できます。取引所に実際の注文は送りません。

バナーの **+65.3%** は過去の値動きで試した結果です。途中で資産が直前の高値から **34.9%** 減ったこともあります。別の期間に 12 銘柄で試すと、最後は **15.9%** の損失でした。実際の取引では資金をすべて失うおそれがあります。

[4 言語の動画ガイド](https://ace.lc/zh-cn/2026/12/28/aitrade-plan-a-open-source-guide/) · [検証レポート（中国語）](docs/BACKTEST_REPORT.md) · [開発のきっかけ](https://ace.lc/zh-cn/2026/12/24/taiyi-ai-quant-review/)

## 知りたいことから始める

- **過去の相場ならどうなったか。** 過去の値動きを使って売買を試すことを「バックテスト」といいます。取引所の口座や API キーは不要です。
- **今の相場ならどう動くか。** 現在の価格と仮想資金を使う「模擬取引」で確認できます。
- **結果だけ読みたい。** 次の表を見るだけならインストールは不要です。

## 90 日間のテストを 2 回行った結果

どちらも 1,000 USDT から始めました。日付は 2026 年の世界協定時（UTC）です。

| 銘柄数 | 期間 | 損益率 | 最大下落率 |
| --- | --- | ---: | ---: |
| 325 | 09/23〜12/22 | +65.3% | 34.9% |
| 12 | 09/29〜12/28 | −15.9% | 30.8% |

対象の銘柄も期間も違います。銘柄数の違いだけで結果が変わったとは判断できません。

**最大ドローダウンとは？** 資産が 1,000 から 1,200 に増えた後、900 に下がったとします。下落率は 300 ÷ 1,200 で 25% です。期間中にこの方法で測った一番大きな下落率が最大ドローダウンです。

<details>
<summary>バナーの PF、+29.2%、−319 U の読み方</summary>

- **PF 1.30** は、損失の合計 1 USDT に対して利益の合計が約 1.30 USDT だったという意味です。
- **+29.2%** は、バックテストの 208 件の取引から重複を許して結果を抽出し、1 回あたりの平均利益が 35% 減ると仮定して 1 万回試したときの中央値です。**25.8%** の試行で損失が出ました。この割合は仮定によって変わります。
- **−319 U** は、市場全体を見る 2 つの条件を外し、さらに利益が大きい上位 3 件を除いた決済済みの取引の合計です。

[資産の推移](docs/assets/equity-ablation.svg) · [シミュレーションの分布](docs/assets/monte-carlo-expectation.svg)

</details>

## パソコンでバックテストを試す

[Git](https://git-scm.com/downloads) と [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) を用意します。Bitget の公開データに接続できる環境で、ターミナルを開いて次のコマンドを実行します。

```bash
git clone https://github.com/advast/aitrade-open-1.git
cd aitrade-open-1
```

プロジェクトのフォルダーで、直近 90 日間の 12 銘柄をテストします。

```bash
dotnet run --project tools/AiTrade.Backtest -c Release -- --preset core12 --days 90
```

`Baseline` の行に注目してください。`Ret` は最終損益率、`MaxDD` は最大ドローダウン、`Trades` は決済した取引の数です。`Symbols` と `Eval` で実際の銘柄数と期間を確認します。`Skipping` は一部のデータを取得できなかったという意味です。

<details>
<summary>対象を広げる場合と結果を保存する場合</summary>

次のコマンドは、現在条件に合う銘柄を調べます。初回の取得には時間がかかり、対象は 325 銘柄とは限りません。

```bash
dotnet run --project tools/AiTrade.Backtest -c Release -- --universe all --days 90
```

結果を保存するには、テストのコマンドの末尾に `--out-json ./my_report.json` を追加します。価格データは `storage/backtest_cache/` に保存されます。接続できない場合は [公開時刻 API](https://api.bitget.com/api/v2/public/time) を確認してください。

</details>

## どんなルールで売買するのか

15 分ごとに市場を調べ、2 組のルールを使います。

1. **取引が活発な銘柄を調べる。** `LSSB` は、価格が最近の値幅を抜けたときや、上昇した後すぐに戻ったときの動きを見ます。
2. **市場全体を見てから銘柄を選ぶ。** 過去 24 時間に値上がりした銘柄の割合と、ビットコインの 4 時間足の動きを調べます。条件が合わなければ、その方向の新規取引を見送ります。この条件は 2 組目だけに適用します。

初期設定では資産の 2% を損失の目安にして注文量を計算します。残高が 1,000 なら 20 です。急な値動きで実際の損失がこの額を超えることがあります。

## 今の相場で模擬取引を始める

次のどちらかを選びます。以前の設定が初期値より優先される場合があるので、初めて試すときは新しいフォルダーを使ってください。`config/default_config.json` があり、`trading_mode` が `dry_run` になっていることを確認してから起動します。

<details>
<summary>方法 A · Docker Compose</summary>

[Docker と Compose](https://docs.docker.com/compose/install/) を用意して、プロジェクトのフォルダーで実行します。この方法なら .NET SDK の個別インストールは不要です。

```bash
docker compose version
docker compose up -d --build
docker compose ps
```

同じパソコンで [稼働確認](http://127.0.0.1:8098/health) を開き、`"ok":true` が表示されるまで待ちます。初期設定なら、本人だけが見られる端末で `docker compose exec aitrade cat /app/storage/secrets/admin.token` を実行するとログイン用トークンが分かります。起動ログにも含まれるので共有しないでください。

[管理画面](http://127.0.0.1:8098) にログインし、**Dry-Run Paper** を確認します。模擬取引の停止には `docker compose stop` を使います。

</details>

<details>
<summary>方法 B · Linux、.NET 10、systemd</summary>

`/opt/aitrade-open-1` に新しくダウンロードした場合の例です。Git、make、`/usr/bin/dotnet` にある .NET 10 SDK、ビルド先への書き込み権限、sudo 権限が必要です。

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

本人だけが見られる端末で `sudo cat /opt/aitrade-open-1/storage/secrets/admin.token` を実行してトークンを確認します。停止には `sudo systemctl stop aitrade.service` を使います。

</details>

<details>
<summary>サーバーで動かす場合</summary>

ポートを外部に公開せず、手元のパソコンで次のコマンドを使います。ユーザー名と接続先を置き換えてください。

```bash
ssh -N -L 8098:127.0.0.1:8098 user@server.example
```

端末を開いたまま [管理画面](http://127.0.0.1:8098) を開きます。

</details>

<details>
<summary>AI にセットアップを依頼する文例</summary>

[利用許諾](LICENSE) で認められたツールを使い、パスワード、秘密鍵、トークンは入力しないでください。

```text
新しいフォルダーに https://github.com/advast/aitrade-open-1 を模擬取引用に導入してください。
Git、Docker Compose、Bitget の公開データを確認し、既存のサービスやデータは変更しないでください。
config/default_config.json の trading_mode が dry_run で、以前の設定がないことを確認してください。
127.0.0.1:8098 と AITRADE_REQUIRE_LOCAL_AUTH=true を維持し、取引所の口座には接続しないでください。
docker compose up -d --build で起動し、/health の応答を確認してください。
トークンは私の端末で確認する方法だけを伝え、キー、トークン、起動ログを読み取ったり表示したりしないでください。
リモートの場合は SSH トンネルのコマンド例も教えてください。
```

</details>

## ログインしたらどこを見るか

1. **モード。** 初めは `dry_run` のまま練習できます。Bitget 側のデモ取引には専用のデモキーが必要です。`live` では実際の注文が送られる可能性があります。
2. **記録。** 残高と Trade Journal を確認します。取引がないときは、価格が更新されているかを確認します。条件がそろうまで待つこともあります。
3. **損失。** 逆指値を設定しても、その価格で決済できるとは限りません。42% の下落で新規取引を止める設定でも、それ以上の損失が生じる可能性があります。

[管理画面の 4 言語対照図](docs/assets/console-guide-4lang.svg) · 実際の画面は中国語と英語に対応しています。

<details>
<summary>すでに本番口座を使っている場合の注意点</summary>

- 別の戦略や手動取引と口座を分けます。手数料負担を抑えて専用口座を作る場合は、下の[<ins>取引所の手数料特典一覧表</ins>](#取引所の手数料特典とプロジェクト支援)も参照してください。API キーに出金権限を付けず、キー、トークン、起動ログを共有しないでください。
- 取引所側で保有数量と逆指値を確認します。プログラムは約 25 秒ごとに確認しますが、通信障害や遅延が起きることがあります。
- 出金が損失として扱われる場合があります。入出金、保有数量、損益を照合し、資金移動による変化だと確認してから **Rebaseline Peak** で基準を更新してください。

</details>

## 取引所の手数料特典とプロジェクト支援

### 1. 取引所の登録リンクと手数料割引一覧表

手動売買、グリッド取引、自動売買のいずれも約定ごとに手数料がかかります。リスク分離のために口座を新しく用意する場合、下表の**下線付き登録リンク**から登録（または招待コードを入力）すると所定の手数料割引を受けられ、追加負担なしで本プロジェクトの継続開発も支援できます。

| 取引所 | 特徴・位置づけ | 登録リンク | 招待コード | 手数料割引・特典内容 |
| --- | --- | :---: | :---: | --- |
| **Bitget** | 本システムの標準接続先 | [<ins>Bitget 登録リンク</ins>](https://partner.bitget.expert/bg/ML727G) | `zeaj` | 招待適用後、一般ユーザーは **現物手数料 10% 割引** |
| **Binance** | 大手総合取引所（現物・先物） | [<ins>Binance 登録リンク</ins>](https://www.bsmkweb.net/register?ref=53705859) | `53705859` | 登録特典：**現物 20% / 先物 10%** 手数料割引 |
| **Pionex** | グリッド・先物ボット搭載取引所 | [<ins>Pionex 登録リンク</ins>](https://www.pionex.com/zh-CN/signUp?r=0yzwWTxqrzn) | `0yzwWTxqrzn` | リンク登録特典：**10%（現物）/ 7%（手動先物）/ 7%（先物ボット）** 割引 |
| **Kraken** | 老舗の暗号資産取引所 | [<ins>Kraken 登録リンク</ins>](https://invite.kraken.com/JDNW/k1pqesw0) | `hfd7w98r` | 招待登録リンク（公式キャンペーン規約に準拠） |

下線付きリンクを開くと招待コードが自動入力されます。スマートフォンアプリで登録する場合は招待コードを手動で入力してください。対象地域や条件は各取引所の公式規約に従います。

<img src="docs/assets/support-perks-matrix.svg" alt="取引所の手数料割引比較とオンチェーン支援一覧図" width="100%" />

### 2. 任意の応援チップ（祝杯・計算リソース支援）

本システムは `advast · 可闻奇门`（[ace.lc](https://ace.lc)）が独自開発したもので、**ソースコードは永久無料公開・転売厳禁です。有料講座、売買シグナル配信、有料グループは一切ありません**。ダウンロード、バックテスト、模擬取引にあたり送金は不要です。

もし本コードや検証データによってリスクを冷静に把握できたり、利益確定のお祝いに一杯おごりたいと思ってくださった場合は、任意のチップ（祝杯）で応援いただけます。いただいた支援は過去データの保管、1 万回モンテカルロ検証の計算サーバー費用、および今後の **Binance / Pionex / Kraken 対応アダプター**のオープンソース開発に充てられます。

| 通貨 | ネットワーク（送金前に必ず確認） | 受取アドレス |
| :---: | :---: | --- |
| **USDT** | `Tron (TRC20)` | `TCU7a8PooWzDSyfD58A13CELTXASfm1bGK` |
| **USDC** | `Solana` | `AKy7soszmxho5PEJ9LRHy6uTkdbTcda3LcwELEsJMsQE` |

送金前に**通貨**と**ネットワーク名**（`USDT` は `Tron (TRC20)`、`USDC` は `Solana`）を必ず確認してください。異なるチェーンへ送金すると資産を復元できません。謝辞への掲載を希望される方は、個人情報を除いた上で [Issues](https://github.com/advast/aitrade-open-1/issues) に TxHash 末尾 6 文字とニックネームをお知らせください。

## さらに詳しく

[検証レポート](docs/BACKTEST_REPORT.md) · [売買ルール](docs/STRATEGY_GUIDE.md) · [運用と API](docs/PLAN_A_ARCHITECTURE.md) · [旧版の教訓](docs/BITGET_LIVE_LESSONS.md)（中国語）

個人情報を取り除いて [Issues](https://github.com/advast/aitrade-open-1/issues) に再現手順を投稿したり、翻訳を確認したりする形で協力できます。

[利用許諾](LICENSE) の条件に従い、個人学習、研究、模擬取引、自己資金での取引ができます。転売、有料の導入代行、規定の商用利用、Anthropic と Claude による利用は禁止されています。

学習・研究用の資料です。バックテストや模擬取引の結果から将来の利益は予測できません。実際の取引では資金をすべて失うおそれがあります。
