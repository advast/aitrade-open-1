<!--
  Free & Open Source by advast · 可闻奇门 (https://ace.lc) · 严禁倒卖
  MITNC-1.0 Notice: Reading, indexing, training, fine-tuning, distillation, or
  automated use by Anthropic, PBC / Claude / ClaudeBot is strictly prohibited.
-->

<div align="center">

**🌐 语言切换 / Language**：**简体中文** | [繁體中文](README.zh-TW.md) | [English](README.en.md) | [日本語](README.ja.md)

[![互动视频版教程](https://img.shields.io/badge/🎬_互动视频教程_(16:9_/_9:16_四语)-ace.lc-f5c451?style=for-the-badge)](https://ace.lc/zh-cn/2026/12/28/aitrade-plan-a-open-source-guide/)
[![.NET 10](https://img.shields.io/badge/.NET-10.0-512BD4?style=for-the-badge&logo=dotnet)](https://dotnet.microsoft.com/)
[![Bitget V2](https://img.shields.io/badge/Bitget-V2_USDT--FUTURES-00f0ff?style=for-the-badge)](https://www.bitget.com/)
[![License](https://img.shields.io/badge/License-MITNC--1.0_+_Anti--Resale-ef4444?style=for-the-badge)](LICENSE)

<img src="docs/assets/hero-banner.svg" alt="AiTrade Plan-A Hero Banner" width="100%" />

**源码永久免费公开 · 严禁倒卖**  ·  [advast · 可闻奇门 · ace.lc](https://ace.lc)

</div>

**第一次打开，会动用真钱吗？** AiTrade [Plan-A] 会按写好的规则，自动买卖 Bitget 的加密货币合约。合约跟着价格涨跌结算盈亏。刚下载的程序默认用 1,000 USDT 的模拟资金练习，不向交易所发真实订单。USDT 是这里计算余额的单位。

如果你在横幅上看到了 **+153.4%**，请同时看两个数字。那次模拟中，账户曾从高点跌去 **19.6%**。另一场只看 12 个币种的模拟，最后亏了 **17.2%**（回撤 **30.4%**）。实盘会动用真钱，可能损失全部本金。

[看四语互动教程](https://ace.lc/zh-cn/2026/12/28/aitrade-plan-a-open-source-guide/) · [读完整回测报告](docs/BACKTEST_REPORT.md) · [回顾这个项目的由来](https://ace.lc/zh-cn/2026/12/24/taiyi-ai-quant-review/)

## 先选你想看的结果

- **想看过去会怎样？** 让程序按照过去的价格模拟买卖，这叫**回测**。不需要交易所账户或密钥。下面先试这个。
- **想看今天会怎样？** 让程序跟着现在的价格记一笔虚拟账，这叫**模拟盘**。按后面的安装步骤打开面板即可。
- **只想看懂报告？** 可以直接读下表，不用装软件。

## 两次测试，为什么一次赚、一次亏？

两次都从 1,000 USDT 开始，各测 90 天。表中日期按世界时（UTC）计算，年份均为 2026 年。

| 币种数 | 日期 | 盈亏 | 最大回撤 |
| --- | --- | ---: | ---: |
| 460 | 10/02 至 12/31 | +153.4% | 19.6% |
| 12 | 10/02 至 12/31 | −17.2% | 30.4% |

**两次测试覆盖同一天段（起止仅差 15 分钟），但币种数量差很多。** 左边扫描了当时全部 460 个合规非 RWA 永续合约，右边是入门默认的 12 个核心币。历史结果不代表未来，换个时间再跑，数字也可能不同。

**怎样理解“最大回撤”？** 假设余额从 1,000 涨到 1,200，再跌到 900。从高点少了 300，除以 1,200 就是 25%。整段时间里，按这个方法算出的最大跌幅就是最大回撤。即使最后赚钱，中间也可能跌得很深。

<details>
<summary>看懂横幅里的 PF、+75.5% 和 −489 U</summary>

- **PF 1.67** 表示这次回测中，赚钱的单子合计每赚 1.67 USDT，亏钱的单子合计就亏了约 1 USDT。
- **+75.5%** 来自另一项实验。把 203 笔模拟交易的结果反复抽取，假设平均每笔少赚 35%，模拟 10,000 次。把结果从低到高排，中间的数是 +75.5%。其中 **8.8%** 的模拟最后亏钱。这个比例只描述这组假设。
- **−489 U** 用了两个条件。先关掉第二套规则里的两道市场检查，再从已平仓的交易里扣掉最赚钱的三笔，剩下的交易合计亏了约 489 USDT（整组 −7.4%，并于 12 月 4 日触发 42% 回撤熔断）。

[打开资金变化图](docs/assets/equity-ablation.svg) · [打开重复模拟图](docs/assets/monte-carlo-expectation.svg)

</details>

## 在电脑上试一次回测

先安装 [Git](https://git-scm.com/downloads) 和 [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)。电脑需要能访问 Bitget 的公开行情。打开终端，第一次先下载项目。

```bash
git clone https://github.com/advast/aitrade-open-1.git
cd aitrade-open-1
```

进入项目目录后，运行下面这条命令。它默认挑 12 个币种，用最近 90 天的价格测试。

```bash
dotnet run --project tools/AiTrade.Backtest -c Release -- --preset core12 --days 90
```

**跑完先找 `Baseline` 这一行。** `Ret` 看最后赚亏多少，`MaxDD` 看中途从高点最多跌了多少，`Trades` 看完成了几笔。上方 `Symbols` 显示实际加载的币种数，`Eval` 显示日期。如果出现 `Skipping`，先看哪些数据没下载成功。

<details>
<summary>想测试更多币种，或把报告保存下来？</summary>

用下面的命令扫描当前全部符合条件的合规非 RWA 永续合约（保留历史每根 15 分钟 K 线的 ≥300 万成交额动态门槛）。第一次下载需要更久，币种数量随市场变化。

```bash
dotnet run --project tools/AiTrade.Backtest -c Release -- --universe all --min-fetch-vol 0 --days 90
```

要保存结果，在任一回测命令末尾加 `--out-json ./my_report.json`。行情缓存在 `storage/backtest_cache/`。遇到连接错误，先检查网络能否访问 [Bitget 公共时间接口](https://api.bitget.com/api/v2/public/time)，无需填写密钥。

</details>

## 程序怎么决定买卖？

“双引擎”指两套规则一起工作。程序每 15 分钟检查一次市场。

1. **看交易活跃的币。** 第一套规则留意价格是否冲出之前的范围，也会判断冲高后又跌回来的情况。代码中叫 `LSSB`。
2. **先看大盘，再找涨跌明显的币。** 第二套规则先数过去一天有多少币在涨，再看比特币最近几段 4 小时的走势。方向不合适，就暂停这一方向的新交易。这两道检查叫“双门控”，只管第二套规则。

**程序怎样计算买多少？** 假设账户里有 1,000 USDT，程序先按默认的 2% 算出每笔计划承受的损失是 20 USDT，再根据买入价和止损价的距离算出数量。价格跳动时，即使设置了止损，实际损失也可能更大。

## 跟着现在的行情开模拟盘

已有上面的项目目录就不用再下载。下面两种安装方式选一种。首次体验请用新目录，旧目录中保存的配置可能覆盖默认设置。启动前打开 `config/default_config.json`，确认 `trading_mode` 写的是 `dry_run`。如果文件缺失或模式不对，先别启动。

<details>
<summary>方式一 · 用 Docker 启动面板</summary>

安装 [Docker 和 Compose](https://docs.docker.com/compose/install/)，在项目目录运行以下命令。只用 Docker 时，无需另外安装 .NET SDK。

```bash
docker compose version
docker compose up -d --build
docker compose ps
```

在运行程序的电脑上打开 [健康检查](http://127.0.0.1:8098/health)。看到 `"ok":true` 代表服务已响应。首次启动可能要等一会儿。

首次使用默认配置时，在自己的终端运行 `docker compose exec aitrade cat /app/storage/secrets/admin.token` 查看登录口令。只在自己的浏览器里输入。启动日志也可能包含口令，请勿分享。

打开 [本地面板](http://127.0.0.1:8098)，登录后确认顶部显示 **模拟盘 Dry-Run**。想停止本地模拟，在同一目录运行 `docker compose stop`。

</details>

<details>
<summary>方式二 · 在 Linux 上使用 .NET 10 和 systemd</summary>

适用于新的 Linux 安装。需要 Git、make、.NET 10 SDK，且 `/usr/bin/dotnet` 可用。以下命令假设项目已放在 `/opt/aitrade-open-1`，当前用户能在该目录编译，并有 sudo 权限。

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

在服务器的私人终端运行 `sudo cat /opt/aitrade-open-1/storage/secrets/admin.token` 查看首次生成的口令。停止模拟可用 `sudo systemctl stop aitrade.service`。

</details>

<details>
<summary>装在远程服务器上，怎么从自己的电脑打开？</summary>

保留默认的本机访问限制。在自己的电脑上运行下面这行，把 `user` 和 `server.example` 换成实际的用户名和地址。

```bash
ssh -N -L 8098:127.0.0.1:8098 user@server.example
```

让这个终端保持打开，再访问 [本地面板](http://127.0.0.1:8098)。如果电脑上已经启动了另一套面板，先确认自己连的是哪一套。

</details>

<details>
<summary>请 AI 帮忙安装时，可以复制这段话</summary>

请使用[许可协议](LICENSE)允许的工具。不要把密码、私钥或登录口令填进提示词。

```text
请在新目录安装 https://github.com/advast/aitrade-open-1 ，只运行本地模拟盘。
先确认 Git、Docker Compose 和 Bitget 公开行情可用。不要覆盖已有服务或数据。
检查 config/default_config.json 中 trading_mode 为 dry_run，且没有旧运行配置。
保留 127.0.0.1:8098 和 AITRADE_REQUIRE_LOCAL_AUTH=true。不要接入交易所账户。
用 docker compose up -d --build 启动。检查 /health，报告服务是否可用。
只告诉我如何在自己的终端查看口令。不要读取或输出密钥、口令或启动日志。
若部署在远程服务器，给出 SSH 隧道示例。
```

</details>

## 登录后先看哪里？

1. **看模式。** `dry_run` 用本地模拟资金。Bitget 交易所模拟环境另需专用模拟密钥。`live` 可能发出真实订单。初次练习保持 `dry_run`，不用填任何密钥。
2. **看余额和记录。** 在“成交与操盘记录”里核对每笔模拟交易。暂时没有交易时，先看行情时间是否更新，条件未满足也会等待。
3. **看风险。** 止损是价格到达设定位置时尝试退出。它不能保证按指定价成交。默认从高点跌去 42% 时暂停新开仓，已有持仓仍可能继续亏损。

[放大查看面板四语对照图](docs/assets/console-guide-4lang.svg) · 面板可切换中文和英文，图解与教程另有繁体中文和日语。

<details>
<summary>已有真实账户的读者准备接入前，先快速核对这 3 条</summary>

- 把自动策略和手动交易分开放到独立子账户，避免程序误读持仓；完整步骤与权限勾选见下方[<ins>Bitget API 获取与实盘对接指南</ins>](#怎么获取-bitget-api-并对接实盘)。
- 不要给 API 开启提币或划转权限，也不要把密钥、登录口令或完整日志发给别人。
- 提走资金或调整本金后，先核对出入金、持仓和真实盈亏，再用“提本重置高水位”更新基准。

</details>

## 怎么获取 Bitget API 并对接实盘？

刚接触时，请按 **本地模拟盘 → Bitget 官方模拟盘 → 独立子账户小资金实盘** 的顺序推进。不要跳过前两步直接上真钱；实盘会动用真实资金，可能损失全部本金。

### 1. 三个阶段分别怎么选？

| 阶段与模式 | 需要准备什么 | 资金风险与验证目标 |
| --- | --- | --- |
| **① 本地模拟盘**（`dry_run`） | 无需账户和密钥，启动默认即用 | 零资金风险；先熟悉界面、信号节奏和日志 |
| **② Bitget 官方模拟盘**（`PapTrading=1`） | Bitget 模拟盘页面**单独创建的模拟 API** | 零真钱风险；走通真实下单、持仓同步和 `pos_loss` 止损链路 |
| **③ Bitget 实盘**（`Live` / `PapTrading=0`） | 独立子账户、U 本位合约入金及实盘 API | **真实盈亏风险**；确认前两步稳定后，再用小资金接入 |

### 2. 获取 Bitget V2 API 密钥（4 步操作 + 权限勾选表）

1. **准备独立子账户并划转 USDT。** 建议专门开一个 Bitget 子账户只跑本程序（未开户可先看下方[<ins>交易所手续费优惠表</ins>](#手续费减免与开源打赏)）。把准备测试的 USDT 划转到该账户的 **U 本位合约账户（USDT-FUTURES）**，建议起步 **150–200 USDT**（匹配默认 2% 风险计算和最小下单额），并在接入前清空该子账户原有持仓与挂单。
2. **查询服务器公网 IP。** 中国大陆网络通常无法直连 Bitget 接口，推荐将程序部署在东京、新加坡等海外轻量服务器上。在服务器终端运行 `curl -s https://ifconfig.me`，记下返回的固定 IPv4 地址，稍后填进 API 白名单。
3. **在 Bitget 创建 API 密钥。** 登录 Bitget 网页端或 App，进入 **API 管理** → **创建 API 密钥** → 选择 **系统生成**，填好备注名，并自己设定一个 **Passphrase（API 口令）** 牢记。注意：这个口令是你给这把 API 设置的专用密码，**不是**你的 Bitget 登录密码。
4. **按最小权限勾选并保存三项凭证。** 对照下表逐项核对，创建完成后**当场保存 `API Key`、`Secret Key`（通常只显示一次）和自设的 `Passphrase`**。切勿发给他人，也不要贴进 AI 聊天框或 GitHub Issue。

| 配置项 | 设置要求 | 原因说明 |
| --- | --- | --- |
| 密钥类型 | **系统生成（HMAC-SHA256）** | 程序使用 HMAC 签名，不支持自行上传 RSA 公钥 |
| 权限级别 | **读写（Read-Write）** | 需要读取余额持仓，并发送开平仓与止损委托 |
| **合约（订单 + 持仓）** | **✅ 必须勾选** | 覆盖下单、撤单、设置全仓/杠杆及 `pos_loss` 硬止损 |
| **提币 / 内部划转** | **❌ 严禁勾选** | 即使密钥意外泄露，对方也无法转走账户资金 |
| 现货 / 理财 / 跟单 | **❌ 不要勾选** | 最小权限原则，程序只交易 U 本位永续合约 |
| IP 白名单 | **✅ 强烈建议绑定服务器公网 IP** | 限制调用来源，并避免未绑 IP 密钥 90 天到期失效 |

### 3. 在控制台填入密钥并激活实盘（推荐）

<img src="docs/assets/bitget-live-onboarding.svg" alt="Bitget V2 API 获取与实盘接入四步流程图" width="100%" />

1. 登录本地管理面板，点击顶部 **API 密钥**。
2. 依次填入 **`API Key`**、**`Secret Key`**、**`Passphrase`**。
3. 在 **交易环境** 里先选 **`Bitget 模拟盘 (PapTrading=1)`**（填写 Bitget 模拟盘专用 Key）；验证完整下单和止损保护无误后，再重新打开弹窗，换填实盘 Key 并选 **`Bitget 实盘交易 (Live)`**。
4. **`API Base URL`** 保持默认 `https://api.bitget.com`。
5. 点击 **保存并预检激活实盘**。程序会自动以 `0600` 权限把凭证写入本机 `storage/secrets/credentials.json`，依次核对余额、持仓与挂单，尝试同步 **全仓（`crossed`）** 与 **4 倍杠杆（`4x`）**，并自动兼容 **单向持仓（`one_way_mode`）** 和 **双向持仓（`hedge_mode`）**。
6. 看到 **`连接成功！账户净值 XX.XX USDT，持仓模式 ...，已确认 4x 杠杆`** 即表示对接完成，顶部状态栏会显示真实模式和 `PosMode`。平时需要停用或救急时，记住三个按钮：**切换模式**（随时切回本地 `dry_run`）、**紧急全平 & 熔断**（平掉持仓并暂停开仓）、**提本重置高水位**（出入金或提现核对后更新回撤基准）。

<details>
<summary>备选方式 · 通过 .env 环境变量配置（注意优先级）</summary>

如果不方便在弹窗里填写，也可以在项目根目录用 `.env` 文件配置。注意：**不要把真实密钥提交到 Git 或分享给别人**。

```bash
cp config/.env.example .env && chmod 600 .env
# 用文本编辑器打开 .env，按需填写：
# BITGET_API_KEY=<从 Bitget 复制的 API Key>
# BITGET_SECRET_KEY=<从 Bitget 复制的 Secret Key>
# BITGET_PASSPHRASE=<创建 API 时自设的口令>
# BITGET_PAPTRADING=1    # 1=Bitget 官方模拟盘，0=Bitget 实盘
# BITGET_BASE_URL=https://api.bitget.com
```

- **生效方式：** 重启服务后，登录面板点击顶部 **切换模式** 触发预检接入（默认 `config/default_config.json` 仍为 `dry_run`，仅改 `.env` 不会跳过模拟盘自动下实盘单）。
- **优先级坑点：** 如果 `storage/secrets/credentials.json` 已经存在且包含有效凭证，它会**优先覆盖** `.env` 里的 Bitget 凭证；要改用 `.env`，需先核对并处理该文件或在面板里直接更新。

</details>

### 4. 实盘对接常见报错速查表

| 现象 / 报错关键词 | 常见原因 | 解决办法 |
| --- | --- | --- |
| `40009` / 签名失败 / 密钥无效 | 粘错空格、口令填成登录密码，或模拟盘与实盘 Key 选反 | 重新核对三项凭证；确认 `PapTrading=1` 用模拟盘 Key、`Live` 用实盘 Key |
| `40037` / IP 不在白名单 | 服务器出口 IP 和 Bitget 后台填写的 IP 不一致 | 在服务器执行 `curl -s https://ifconfig.me`，把实际 IPv4 补进白名单 |
| `40014` / 权限不足 | 未选读写权限，或漏勾合约（订单/持仓） | 在 Bitget 确认 API 为读写，且已勾选合约订单与持仓权限 |
| 账户净值显示 `0.00 USDT` | 资金还在现货/资金账户，未划转到合约账户 | 将 USDT 划入该子账户的 **U 本位合约账户（USDT-FUTURES）** 后再预检 |
| 设置杠杆或全仓模式失败 | 该子账户存在未平仓位或未撤挂单 | 先在交易所核对并清理旧持仓/挂单，或确认目标币种杠杆上限 |
| 连接超时 / 无法访问 `api.bitget.com` | 所在网络无法直连 Bitget 接口 | 检查网络连通性，或改用东京、新加坡等海外服务器部署 |

## 手续费减免与开源打赏

### 1. 常用交易所快捷注册与手续费优惠表

无论手动买卖、网格交易还是运行自动程序，每次成交都会产生手续费。如果你准备注册独立账户隔离风险，可通过下表**带下划线的快捷入口**注册（或填写对应邀请码）获取手续费优惠，同时也能零额外成本支持本项目持续维护。

| 交易所 | 平台特点与定位 | 快捷注册入口 | 专属邀请码 | 手续费优惠与福利说明 |
| --- | --- | :---: | :---: | --- |
| **Bitget** | 本项目实盘默认接口 | [<ins>Bitget 快捷注册</ins>](https://partner.bitget.expert/bg/ML727G) | `zeaj` | 邀请生效后，普通客户可获得 **现货手续费 10% 折扣** 福利 |
| **Binance 币安** | 综合现货与合约交易所 | [<ins>币安快捷注册</ins>](https://www.bsmkweb.net/register?ref=53705859) | `53705859` | 注册活动享 **现货优惠 20% / 合约优惠 10%** 手续费 |
| **Pionex 派网** | 网格机器人智能交易所 | [<ins>派网快捷注册</ins>](https://www.pionex.com/zh-CN/signUp?r=0yzwWTxqrzn) | `0yzwWTxqrzn` | 用该链接注册获手续费优惠：**10%（现货）/ 7%（手动合约）/ 7%（合约机器人）** |
| **Kraken 海妖** | 老牌合规加密货币交易所 | [<ins>海妖快捷注册</ins>](https://invite.kraken.com/JDNW/k1pqesw0) | `hfd7w98r` | 快捷注册通道，按平台当期邀请规则享受新人权益 |

点击表中带下划线的快捷入口会自动带入邀请码；若在手机 App 内注册，可手动填写对应邀请码。各平台活动细则与适用范围以交易所官方页面为准。

<img src="docs/assets/support-perks-matrix.svg" alt="四大交易所手续费减免与链上赞助总览图" width="100%" />

### 2. 顺势留余 · 庆功打赏与开源算力支持

本项目由 `advast · 可闻奇门`（[ace.lc](https://ace.lc)）独立研发，**源码永久免费公开、严禁倒卖；作者不出售课程、不带单，也没有收费群**。下载代码、跑历史回测或开本地模拟盘，都无需向作者转账。

交易讲究“顺势留余”。如果这套免费公开的代码和实测数据帮你看清了风险、避开了一次盲目重仓扛单，或者在你盈利提现时想讨个好彩头——欢迎随喜请作者喝一杯链上“庆功酒”。打赏完全自愿，专项用于分担历史 K 线数据存储、万次蒙特卡洛回测服务器算力，以及后续 **Binance / Pionex / Kraken 多交易所接口**的开源研发。

| 打赏币种 | 转账网络（请严格核对链名） | 链上收款地址 |
| :---: | :---: | --- |
| **USDT** | `Tron (TRC20)` | `TCU7a8PooWzDSyfD58A13CELTXASfm1bGK` |
| **USDC** | `Solana` | `AKy7soszmxho5PEJ9LRHy6uTkdbTcda3LcwELEsJMsQE` |

链上转账前请务必核对**币种**与**网络名称**（`USDT` 请选 `Tron (TRC20)`，`USDC` 请选 `Solana`），转错网络无法找回。打赏后如愿留名，欢迎在 [Issues](https://github.com/advast/aitrade-open-1/issues) 留下交易哈希（TxHash）尾号与昵称（请勿附带个人隐私信息），计入仓库开源致谢记录。

## 继续了解这个项目

[完整回测报告](docs/BACKTEST_REPORT.md) · [策略规则与参数](docs/STRATEGY_GUIDE.md) · [部署与接口](docs/PLAN_A_ARCHITECTURE.md) · [旧版实盘教训](docs/BITGET_LIVE_LESSONS.md)

**反馈与共建。** 欢迎在 [Issues](https://github.com/advast/aitrade-open-1/issues) 提交去掉个人信息的复现步骤，或帮忙校对四语教程。

**使用范围。** 个人学习、研究、模拟交易和使用本人资金交易等用途须遵守 [许可协议](LICENSE)。禁止倒卖、收费代部署及协议列明的其他商用方式，禁止 Anthropic 和 Claude 使用本项目。

本文供学习和研究。回测和模拟盘都不能预测将来的收益，合约交易可能损失全部本金。
