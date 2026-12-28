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

**永久免费开源 · 严禁倒卖（若您付费购得本项目，请立即申请退款并举报倒卖者）**

*作者：`advast · 可闻奇门` · [https://ace.lc](https://ace.lc) · 本文仅供量化工程学习与研究，不构成投资建议*

</div>

---

## 一、为什么开源它？以及你能直接获得什么

在 [《用〈太乙神数〉给自动交易系统开刀》](https://ace.lc/zh-cn/2026/12/24/taiyi-ai-quant-review/) 这篇复盘文发布后，很多朋友留言问：**“能不能真的把完整可运行的交易系统开源出来，让大家亲手跑一遍？”**

今天，我们兑现承诺——将这套打磨成熟、与复盘档案同源的 **`AiTrade [Plan-A]` 双引擎融合全自动合约交易系统（纯净 `.NET 10` 完整源码 + 零外部运行时依赖 + 中英双语控制台 + 一键回测工具）永久免费开源**。

### 你能从本项目直接获得什么？
1. **零成本跑通机构级自动交易系统**：无黑盒 DLL、无月租、无抽成，从 Bitget V2 签名下单到 25 秒整仓硬止损巡检，每一行代码完全透明可控。
2. **彻底实现 7×24 盯盘自由，执行不费脑**：每 15 分钟自动扫描全市场、双门控自动过滤大盘牛熊、按 `2%` 风险自动算仓、自动挂交易所整仓 `mark_price` `pos_loss` 硬止损、浮盈 `1.5R` 自动推保本、`3.0R` 自动启动吊灯追踪止盈。让你告别熬夜盯 K 线和情绪化扛单，把交易变成省心的自动化纪律。
3. **默认零风险模拟盘起步 + 一条命令自证回测**：开箱默认 `"trading_mode": "dry_run"`（本地 1,000 U 模拟盘）并强制令牌登录防裸奔；附带 `tools/AiTrade.Backtest`，30 秒即可自己拉公开 K 线跑出完整回测与蒙特卡洛结果。

> 🎬 **不想读长文档？** 点击直达 [**`ace.lc` 16:9 / 9:16 互动视频感教程（播放器内置简/繁/英/日四语切换）**](https://ace.lc/zh-cn/2026/12/28/aitrade-plan-a-open-source-guide/)，一分钟看懂原理与部署。

---

## 二、盈利预期与全成本回测验证（拒绝暴富滤镜）

![90 天全成本净值与双门控消融验证](docs/assets/equity-ablation.svg)

先说大白话真相——**这不是躺赚印钞机，而是一套经得起成本与消融检验的趋势纪律系统**：
- **325 币 · 90 天实跑基准**（`2026-09-23 ~ 2026-12-22`，含双边 `0.06%` 手续费、动态滑点与 `8h` 资金费）：**`+65.3%`**（`PF = 1.30`，`208` 笔），剔除前 3 大盈利单后仍净赚 **`+107.7 U`**；
- **大盘双门控消融对照**：去掉 `24h 广度 + BTC 4H` 双门控后，收益暴跌至 **`+8.1%`**，最大回撤升至 **`41.9%`**，剔除前 3 大盈利单反而亏损 **`-319.5 U`**；
- **必须正视的痛点**：历史最大回撤 **`34.9%`**，震荡期会连续小止损磨损。**静态死守 12 个主流老币（`--preset core12`）90 天为 `-15.9%`**——说明**全市场动态选币**才是轨道 A 的核心 Alpha 来源！

![蒙特卡洛预期衰减与逐月分布](docs/assets/monte-carlo-expectation.svg)

> **10,000 次蒙特卡洛理性预期锚点（单笔期望打 35% 折扣后复利合成）**：90 天中位收益 **`+29.2%`**（核心区间 `-1.0% ~ +68.0%`，亏本概率 `25.8%`，中位最大回撤 `27.4%`）。请务必按打折后的区间管理资金和心态。

📄 完整拆解与参数说明：[docs/BACKTEST_REPORT.md](docs/BACKTEST_REPORT.md) ｜ [docs/STRATEGY_GUIDE.md](docs/STRATEGY_GUIDE.md) ｜ [docs/PLAN_A_ARCHITECTURE.md](docs/PLAN_A_ARCHITECTURE.md)

<details>
<summary><b>🔬 点击展开：一条命令自己拉公开 K 线复现回测（无需 API Key）</b></summary>

```bash
# 30 秒极速体验档（12 个代表性币种，自动缓存至 storage/backtest_cache）
dotnet run --project tools/AiTrade.Backtest -c Release -- --preset core12 --days 90

# 全市场无偏复现档（自动断点续传拉取全市场合规永续合约）
DOTNET_GCHeapHardLimit=0x60000000 \
dotnet run --project tools/AiTrade.Backtest -c Release -- --universe all --days 90
```

</details>

---

## 三、🤖 复制即用：AI 一键代部署提示词

如果你平时用 **Cursor / Codex / Gemini CLI / ChatGPT 等 AI 助手**，直接把下面整段提示词复制发给它（填入你的海外 VPS SSH 登录信息），让 AI 帮你 2 分钟搞定安全部署：

> ⚠️ 注：本项目采用 `MITNC-1.0` 协议，**禁止 Anthropic / Claude / Claude Code 读取或使用本仓库**，请使用其他允许的 AI 工具协助部署。

```text
请帮我在一台海外 Linux VPS（SSH: user@your-vps-ip，端口 22）上安全部署开源量化项目 https://github.com/advast/aitrade-open-1 ，并严格遵守以下要求：
1. 先测试 VPS 是否能直连 https://api.bitget.com/api/v2/public/time（若无法直连立即提醒我更换东京/新加坡 VPS）。
2. 检查并确保已安装 git 与 Docker Compose v2（docker compose version）。
3. 将仓库克隆至 /opt/aitrade-open-1，确认 config/default_config.json 中 "trading_mode" 为 "dry_run"（默认本地模拟盘，切勿帮我改成 live）。
4. 确认 docker-compose.yml 中端口仅绑定 "127.0.0.1:8098:8098"（严禁绑定 0.0.0.0:8098 裸露到公网），并确认 AITRADE_REQUIRE_LOCAL_AUTH=true。
5. 执行 docker compose up -d --build 启动容器，等待 /health 返回 ok:true。
6. 从容器日志或 /opt/aitrade-open-1/storage/secrets/admin.token 读取自动生成的管理员登录令牌并展示给我（提醒我妥善保管、切勿外泄）。
7. 最后输出我在本地电脑终端直接运行的一键 SSH 隧道命令：ssh -N -L 8098:127.0.0.1:8098 user@your-vps-ip ，并提醒我浏览器打开 http://127.0.0.1:8098 登录体验模拟盘。
```

---

## 四、两套折叠式手动部署教程

<details open>
<summary><b>🐳 方式一（强烈推荐小白 · 3 分钟搞定）：Docker Compose v2 一键部署</b></summary>

```bash
# 1. 确认已安装 Docker 与 Compose v2
docker --version && docker compose version

# 2. 克隆纯净开源仓库
git clone https://github.com/advast/aitrade-open-1.git
cd aitrade-open-1

# 3. (可选) 复制并自定义环境变量，不配则首次启动自动生成随机登录密码
cp config/.env.example .env && chmod 600 .env

# 4. 一键构建启动（默认 dry_run 模拟盘，仅绑定宿主机 127.0.0.1:8098）
docker compose up -d --build

# 5. 查看启动横幅与自动生成的管理员登录令牌
docker compose logs aitrade | head -n 30

# 6. 在【你自己的本地电脑】终端执行 SSH 隧道，随后浏览器访问 http://127.0.0.1:8098
ssh -N -L 8098:127.0.0.1:8098 root@你的海外VPS_IP
```

</details>

<details>
<summary><b>⚙️ 方式二（极客 / 1G 内存轻量机原生运行）：C# .NET 10 源码编译 & systemd 守护</b></summary>

```bash
# 1. Ubuntu/Debian 安装 .NET 10 SDK（以微软官方安装脚本为例）
wget https://dot.net/v1/dotnet-install.sh -O dotnet-install.sh
bash dotnet-install.sh --channel 10.0 --install-dir /usr/share/dotnet
ln -sf /usr/share/dotnet/dotnet /usr/local/bin/dotnet
dotnet --version

# 2. 克隆仓库并跑通全部单元测试
git clone https://github.com/advast/aitrade-open-1.git /opt/aitrade-open-1
cd /opt/aitrade-open-1
make test

# 3. 编译 Release 发布包并验证健康状态
bash deploy/publish-release.sh
cp config/.env.example .env && chmod 600 .env

# 4. 创建低权限运行用户并配置 systemd 守护进程（内存上限 512M）
sudo useradd -r -s /usr/sbin/nologin aitrade || true
sudo chown -R aitrade:aitrade /opt/aitrade-open-1
sudo cp deploy/aitrade.service /etc/systemd/system/aitrade.service
sudo systemctl daemon-reload
sudo systemctl enable --now aitrade.service

# 5. 检查健康状态与查看自动生成的管理员令牌
curl -s http://127.0.0.1:8098/health
sudo cat /opt/aitrade-open-1/storage/secrets/admin.token
```

</details>

---

## 五、Web 控制台四语导览 & 三步安全上车 + 三大必读排雷

![Web 控制台四语全景导览图](docs/assets/console-guide-4lang.svg)

> 右上角内置 **`中文 / EN`** 实时切换按钮，上图提供 **简 / 繁 / English / 日本語** 五大核心区域对照。

### 三步零焦虑上车路径
1. **第 1 步（本地模拟盘 `dry_run`）**：启动即默认 1,000 U 本地模拟盘，观察 3–7 天信号节奏、双门控开关与日志状态。
2. **第 2 步（Bitget 官方模拟盘 `PapTrading=1`）**：在【API 密钥】弹窗录入模拟盘 Key 并选择 `PapTrading=1`，真实验证交易所 `pos_loss` 整仓止损挂单链路。
3. **第 3 步（独立子账户小资金实盘）**：确认无误后切回 `0 = Live` 并小资金运行。

### 三大实盘必读排雷（少踩一个坑就能省下真金白银）
1. **服务器地域**：中国大陆网络无法直连 `api.bitget.com`，推荐部署在**东京 / 新加坡**等海外轻量 VPS（**1 核 1G 即可**，运行时内存峰值 `< 384 MB`）。
2. **起步资金与独立子账户**：受 Bitget 最小下单额（`5~15 U`）与 `2%` 以损定量联动影响，实盘建议在**独立 Bitget 子账户**投入 **`>= 150~200 USDT`** 体验（先跑满模拟盘）；**严禁同账户人工混单**，**API Key 严禁勾选「提币」权限**，并务必绑定 VPS IP 白名单。
3. **提现防误熔断**：实盘盈利提现或调整本金后，**必须立即在面板右上角点击「提本重置高水位 / Rebaseline Peak」**，否则出金会被误判为净值暴跌从而触发 `42%` 回撤熔断停机！

---

## 六、永久开源声明 & 庆功善缘 / 公开算力池（A + B）

本系统由 **`advast · 可闻奇门` ([ace.lc](https://ace.lc))** 独立研发，**永久免费开源，不卖课、不带单、不建收费群**。如果你用得顺手，以下是零成本双赢与锦上添花的两种支持方式：

### 🥂 A · 顺势留余 · 庆功酒通道
交易之道讲究「孤阴不生，顺势留余」。如果这套工程底座帮你避开了一次扛单爆仓，或是陪你吃下了一段酣畅淋漓的趋势波段——欢迎在提现庆功时，随喜请作者喝一杯链上庆功酒，既是给自己的实盘账户讨个「长虹留余」的好彩头，也是在开源世界结下一份善缘。

### ⚡ B · 共建公开 Alpha 算力池（Genesis Backers）
作者实盘自给自足。本仓库设立链上赞助池，专项用于覆盖全市场 Tick 级历史数据存储、万次蒙特卡洛回测服务器算力，以及下一阶段 **Binance / OKX 多交易所适配器**的开源推进。赞助后欢迎在 GitHub Issue 留下 **TxHash 尾号与昵称**，永久铭刻于仓库《Genesis Backers 创世致谢榜》。

- **USDT / USDC (`TRC20`)**：`[TRC20_ADDRESS_PLACEHOLDER]`
- **USDT / USDC (`Arbitrum / BSC / ERC20`)**：`[EVM_ADDRESS_PLACEHOLDER]`

### 💎 零成本支持：交易所手续费减免通道（占位）
高频趋势策略最大的隐形敌人是手续费磨损。正准备开设独立子账户的朋友可通过以下通道占位链接获取手续费减免（作者后续更新）：
- **Bitget 专属减免通道（本系统原生支持）**：`[BITGET_REF_LINK_PLACEHOLDER]`（邀请码：`[BITGET_CODE]`）
- **Binance 币安备用减免通道**：`[BINANCE_REF_LINK_PLACEHOLDER]`（邀请码：`[BINANCE_CODE]`）
- **OKX 欧易备用减免通道**：`[OKX_REF_LINK_PLACEHOLDER]`

---

## 七、开源协议与免责声明

- **双锁协议 ([LICENSE](LICENSE))**：采用 **`MITNC-1.0` 反 Anthropic 全量封杀条款 + 非商用防倒卖协议**。**明确豁免并允许个人/研究团队免费下载修改并使用自有资金运行模拟盘与实盘**；严禁倒卖、付费代部署、收费 SaaS/社群包装，并严禁 `Anthropic, PBC` / `Claude` / `ClaudeBot` 读取、训练或使用本仓库（另见 `robots.txt` 与 `.aiexclude`）。
- **风险与免责**：加密货币永续合约具有极高亏损乃至归零风险。本项目不构成任何投资、财务或法律建议，使用者自行承担一切交易结果与运维风险。
