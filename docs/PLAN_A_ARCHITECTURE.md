# Plan-A 双引擎融合策略技术规格、接口契约与实盘运维规范

**这份文档给维护程序的人看。** 第一次使用，请先读[如何只用模拟资金运行](../README.md)。如果之前用过同一目录，先检查已保存的运行模式。原有运行设置可能覆盖下载时的默认值。

## 1. 系统标识与运行边界

| 维度 | `Plan-A`（开源双引擎融合标准档） |
| --- | --- |
| 系统标签 (`plan_tag`) | `Plan-A` |
| 默认运行模式 | `dry_run`（本地 1,000 U 模拟盘，本地记账，不发真实订单） |
| 默认监听地址 | `http://127.0.0.1:8098`（容器默认仅绑定宿主机回环） |
| 鉴权策略 | 默认 `AITRADE_REQUIRE_LOCAL_AUTH=true`（留空 `AITRADE_ADMIN_TOKEN` 时自动生成随机令牌至 `storage/secrets/admin.token`） |
| 浏览器 Cookie | `aitrade_plana_session`（`HttpOnly + SameSite=Strict`） |
| 交易所 `clientOid` 前缀 | `PAO-` / `PAC-` / `PAM-` / `PAR-` / `PASL-` / `PATP-` / `PART-` / `PAGD-` |
| 策略文档 | [STRATEGY_GUIDE.md](STRATEGY_GUIDE.md) |
| 回测验证报告 | [BACKTEST_REPORT.md](BACKTEST_REPORT.md) |

---

## 2. 运行态持久化账本结构（`storage/`，严格 gitignored）

| 路径 | 权限 | 用途说明 |
| --- | :---: | --- |
| `storage/runtime_config.json` | `0644` | 线上热更新后的 `RuntimeConfig`（优先级高于 `config/default_config.json`，原子替换写入） |
| `storage/portfolio_state.json` | `0644` | 各币种持仓、初始/当前止损、峰值、`BarsSinceEntry`、`Pending` 待重试信号、冷却时间戳、熔断器状态与模拟盘余额 |
| `storage/trade_journal.jsonl` | `0644` | 追加式 JSONL 交易流水（开仓、平仓、止损变更、反手、手动操作、守护触发等） |
| `storage/secrets/credentials.json` | `0600`（目录 `0700`） | Bitget V2 API Key / Secret / Passphrase / `paptrading` 标志（也可通过 `.env` 注入） |
| `storage/secrets/admin.token` | `0600`（目录 `0700`） | 留空 `AITRADE_ADMIN_TOKEN` 时首次启动自动生成的 32 位高强度随机登录令牌 |

---

## 3. REST 与 SSE 接口清单

默认开启 `AITRADE_REQUIRE_LOCAL_AUTH=true`：**下表中标记为“需鉴权”的接口，无论请求来自本机、Docker 还是反向代理**，均必须通过 `Authorization: Bearer <token>` 或登录 Cookie（`aitrade_plana_session`）鉴权。反代场景校验 `X-Forwarded-For` 全链路、以及 `X-Real-IP` / `CF-Connecting-IP` / `Forwarded` 头，降低因错误信任代理头而放行请求的风险。

| 方法 | 路径 | 鉴权 | 功能说明 |
| --- | --- | :---: | --- |
| `GET` | `/health` | 免登 | 返回 `ok`、`plan_tag`、`status`、`time_utc` |
| `GET` | `/api/auth/status` | 免登 | 查询当前会话认证态与令牌配置状态 |
| `POST` | `/api/auth/login` / `/api/auth/logout` | 免登 | 令牌登录（签发 `HttpOnly + SameSite=Strict` Cookie）与登出 |
| `GET` | `/api/status` | 需鉴权 | 获取完整 `DashboardSnapshot`（账户、风控、大盘广度、`BTC 4H` 状态、标的遥测、持仓与挂单） |
| `GET` | `/api/stream` | 需鉴权 | SSE 实时推送快照（事件名 `snapshot`） |
| `POST` | `/api/mode` | 需鉴权 | 切换 `live` / `dry_run` 运行模式 |
| `POST` | `/api/credentials` | 需鉴权 | 保存并验证 Bitget V2 API 凭证（支持 `pap_trading = 1` 模拟盘） |
| `POST` | `/api/preflight` | 需鉴权 | 执行实盘预检（校验账户、持仓模式、规则、杠杆） |
| `POST` | `/api/config` | 需鉴权 | 校验并原子热更新 `RuntimeConfig` |
| `POST` | `/api/leaders/scan` | 需鉴权 | 强制立即执行一轮双轨龙头与主流池扫描 |
| `POST` | `/api/symbols/toggle` / `pin` / `add` / `remove` / `cooldown/clear` | 需鉴权 | 标的启停、置顶免淘汰、手工增删与清除冷却 |
| `POST` | `/api/trade/preview` / `open` | 需鉴权 | 手动开仓风险预览与下单 |
| `POST` | `/api/position/close` / `tpsl` / `reverse` / `auto-manage` | 需鉴权 | 手动平仓、调整止盈止损/移保本、一键反手、接管/解除自动托管 |
| `POST` | `/api/orders/cancel` | 需鉴权 | 撤销普通挂单或计划委托 |
| `POST` | `/api/risk/kill-switch` / `reset` | 需鉴权 | 一键急停（可选全平）与解除熔断（可选重设峰值基准） |
| `GET` | `/api/journal` / `/api/logs` | 需鉴权 | 查询近期交易流水与引擎运行日志 |

---

## 4. 双引擎融合 (`combo_lssb`) 早期测试记录

> **早期测试记录，226 笔。** 本节保留早期的滑点设置和指标准备期。首页引用的是另一轮 460 币 / 203 笔的测试。请看[最新回测报告](BACKTEST_REPORT.md)，不要把两组数字拼在一起。

基于 Bitget `USDT-FUTURES` 全市场 `325` 个合规永续合约 90 天真实 `15m` K 线（每次成交按 `0.06%` Taker 费率、动态 Tick 滑点、`8h` 资金费）：
- **`Plan-A` 标准档 (`risk_pct = 2.0%`)**：90 天净收益 **`+50.5%`**（双倍滑点压力下 **`+45.6%`**），最大回撤 **`36.8%`**，`PF = 1.257`，总交易 `226` 笔（多 `107` / 空 `119`）；
- **跨月稳定性**：10 月 **`+0.4%`** / 11 月 **`+24.7%`** / 12 月 **`+27.4%`**（剔除前 3 大盈利单后仍净利 **`+198.9 U`**）；
- **大盘双门控消融**：移除双门控后 90 天净收益从 **`+50.5%`** 恶化至 **`-27.8%`**。

---

## 5. 部署、独立运行与故障处理规程

### 5.1 Docker Compose v2 或原生 `systemd` 部署
安装步骤、服务账户和项目路径见[入门指南](../README.md)。Docker 和原生服务都默认用 8098 端口，同一台机器上选择一种即可。

1. 确认使用仓库自带的 `config/default_config.json`，文件可读且 `trading_mode` 为 `dry_run`。如果有 `storage/runtime_config.json`，核对里面的模式。配置缺失或模式拼错时不要假定仍处于模拟盘。
2. 首次启动后访问 `http://127.0.0.1:8098/health`。服务有响应不代表已验证交易模式，请再登录面板核对。远程访问可用 `ssh -N -L 8098:127.0.0.1:8098 user@server.example`。
3. 未另设口令时，在自己的终端查看 `storage/secrets/admin.token`。启动日志可能包含登录口令。不要把原始日志发给他人或粘贴到 Issue。

### 5.2 实盘红线与常见故障恢复
1. **严禁同子账户混单**：不得与其他自动化策略或人工高频重仓单共用同一 Bitget 子账户；
2. **重启前核查**：重启或发布前先调用 `/api/status` 确认无正在发单中的 `Pending` 信号与未确认止损保护；
3. **整仓 `mark_price` 硬止损铁律**：每 `25` 秒自动巡检持仓与 `pos_loss` 覆盖一致性；历史 K 线影线越界由 `StopEffectiveBarTs` 严格拦截；
4. **超时与重复下单防范**：所有 `PAO-` 自动单携带确定性 `clientOid`，网络超时重启后先查询 `/order/detail` 确认远端订单态，禁止盲目补发；
5. **回滚机制**：发布新二进制前建议备份原 `publish/` 目录；发生异常时可用 `systemctl stop aitrade.service` 停机并切回前一稳定二进制包，状态账本 `storage/` 保持不变即可无缝恢复。

### 5.3 Bitget V2 API 权限、凭证优先级与预检机制
新手图文操作步骤见[入门指南 · 怎么获取 Bitget API 并对接实盘](../README.md#怎么获取-bitget-api-并对接实盘)。此处汇总代码层硬约束：

1. **签名与最小权限**：`BitgetClient` 采用系统生成 HMAC-SHA256 签名（请求头 `ACCESS-KEY` / `ACCESS-SIGN` / `ACCESS-TIMESTAMP` / `ACCESS-PASSPHRASE`），不支持自行上传 RSA 公钥。只需开通 **Read-Write** 权限并勾选 **合约（Futures）— 订单与持仓**；严禁勾选提币、划转及无关业务，强烈建议绑定服务器固定公网 IP 白名单。
2. **环境隔离**：`PapTrading=1` 会自动附加请求头 `paptrading: 1`，必须使用 Bitget 官方模拟盘页面单独创建的模拟 API 密钥；切勿与实盘密钥混用。`BaseUrl` 默认保持 `https://api.bitget.com`。
3. **凭证加载优先级**：`ConfigStore.LoadCredentials` 优先读取 `storage/secrets/credentials.json`（由控制台以 `0600` 权限原子写入）；仅当该文件缺失、损坏或字段不完整时，才回退读取 `.env` / 环境变量中的 `BITGET_API_KEY`、`BITGET_SECRET_KEY`、`BITGET_PASSPHRASE`、`BITGET_PAPTRADING` 与 `BITGET_BASE_URL`。
4. **预检执行链路（`PreflightInternalAsync`）**：保存并激活或切换至 `live` 模式时，引擎依次调用 `/api/v2/mix/account/account` 读取净值与持仓模式（兼容 `one_way_mode` / `hedge_mode`）、拉取全量持仓与挂单/计划单，然后为监控池各合约尝试同步 `crossed` 全仓与目标杠杆（如 `4x`），通过后持久化 `trading_mode=live` 并开始实盘巡检与下单。

[回到入门指南](../README.md) · [<ins>交易所手续费优惠与开源打赏</ins>](../README.md#手续费减免与开源打赏)
