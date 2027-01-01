# Plan-A 双引擎融合趋势与诱多反包策略完整说明书

**先读这一段。** 程序有两套买卖规则。一套关注交易活跃的币，另一套先看市场整体方向，再找涨跌明显的币。两套规则共用资金和持仓上限。想先试一次，请从[入门指南](../README.md)开始。

| 文中的词 | 具体指什么 |
| --- | --- |
| K 线 | 一段时间内的开盘价、最高价、最低价和收盘价 |
| EMA | 一种平均价，越近的价格对它影响越大 |
| ATR | 一段时间内，价格通常会波动多大 |
| 1R | 一笔交易按原计划到止损时预计损失的金额 |
| 做多 / 做空 | 分别在价格上涨 / 下跌时有机会获利，反向变动会亏损 |
| 双门控 | 先看上涨币种占比，再看比特币走势，只限制第二套规则 |
| 消融测试 | 把一项功能关掉，其他条件保持不变，看结果怎么变 |

> 本文档严格对照当前生产源码（[LssbStrategy.cs](../src/AiTrade.Core/Strategy/LssbStrategy.cs)、[LeaderStrategy.cs](../src/AiTrade.Core/Strategy/LeaderStrategy.cs)、[PortfolioEngine.cs](../src/AiTrade.Core/Engine/PortfolioEngine.cs)）与默认配置（[config/default_config.json](../config/default_config.json)）撰写，涵盖策略逻辑、数学公式、大盘双门控机制、组合风控闭环、参数字典及早期历史测试记录。

---

## 1. 策略定位与设计演进

### 1.1 从前代 Larry 策略到 Plan-A 的演化
前代 `larry` 服务采用的 Larry Williams 外包线反转策略在加密永续 7×24 连续交易环境下暴露出三个结构性缺陷（详见 [BITGET_LIVE_LESSONS.md](BITGET_LIVE_LESSONS.md)）：
1. 固定 `2%` 窄止损使双边 Taker 手续费 + 点差吞噬约 `0.09R` 期望收益；
2. 缺乏大周期牛熊门控，在单边行情中频繁逆势接飞刀；
3. 纳管了 `ACEUSDT` 等粗 Tick 高摩擦标的，实盘成交严重偏离回测。

`Plan-A`（`combo_lssb` 标准档，单笔风险 `2.0%`，最大并发 `2` 仓）在此基础上完成了三项核心重构：
- **大周期结构定态**：用 `1H` 50 日级均线（`LSSB`）和 `2H` 趋势均线（`Leader`）隔离逆势噪音；
- **抗摩擦宽结构止损**：基于 `ATR` 动态定标止损距离并设定最小止损下限（`2.5%` / `3.0%`），把单笔 Taker 成本压缩至 `< 0.07R`；
- **两套规则同时工作**。轨道 B 检查活跃币种的突破和反转。轨道 A 先看大盘，再筛选涨跌幅较大的币种。两套规则都可能等待，不保证始终有持仓。

### 1.2 开源版本说明与设计边界

本仓库公开了 **`Plan-A`（`combo_lssb` 双引擎融合标准档）** 完整 `.NET 10` 源码，与 [`ace.lc`](https://ace.lc)《太乙量化复盘》中披露的策略档案一致：
- **主要规则**：顺势波动率挤压突破 + 熊市诱多反包 + 大盘双门控强趋势龙头波段；
- **交易方向**：多空双向（轨道 A 严格服从大盘双门控；轨道 B 默认关闭多头逆势诱捕）；
- **标的池**：Top 6 主流低点差池 + Top 6 山寨涨/跌幅龙头池；
- **风险档位**：默认设置（`2.0% × 2仓`，`4x` 全仓），默认以 `dry_run` 本地 1,000 U 模拟盘启动。

---

## 2. 双轨选币与大盘双门控机制（`AutoLeader`）

系统每隔 `15` 分钟，在下一个 `15m` K 线收盘边界前 **`25` 秒**自动扫描 Bitget `USDT-FUTURES` 全市场合规永续合约（剔除稳定币/法币/黄金锚定黑名单、RWA 合约、非永续与非 `normal` 状态合约），并根据以下决策流动态分配角色 `EngineRole`：

```mermaid
flowchart TD
    A["全市场 USDT-FUTURES 定时扫描 (每15m边界前25s)"] --> B["基础过滤: 永续/正常状态/非黑名单/非RWA"]
    B --> C["流动性门槛: 成交额>=300万U, tick<=15bp, spread<=25bp"]
    C --> D["轨道 B 选池 (lssb): 成交额>=1,000万U 且 tick<=3.5bp, 取前6"]
    C --> E["计算全市场 24h 上涨广度 bullFrac 与已闭合 BTC 4H 趋势"]
    E --> F{"多头双门控: bullFrac>=55% 且 btc4hTrend>=0"}
    E --> G{"空头双门控: bullFrac<=45% 且 btc4hTrend<=0"}
    F -->|通过| H["轨道 A 多头 (leader_long): 涨幅>=4% 按涨幅降序取前3"]
    G -->|通过| I["轨道 A 空头 (leader_short): 跌幅<=-4% 按跌幅降序取前3"]
    F -->|未通过| J["暂停新增 leader_long"]
    G -->|未通过| K["暂停新增 leader_short"]
    D --> L["合并池 (重合时龙头角色覆盖 lssb) 并保护 pinned / 持仓 / 待重试 / 未决挂单合约"]
    H --> L
    I --> L
```

### 2.1 `BTC 4H` 已闭合趋势门控（`EvaluateCompleted4hTrend`）
仅使用严格早于当前 4 小时周期起点的已闭合 `BTCUSDT 4H` K 线（杜绝未收盘 K 线未来函数），要求至少 `55` 根样本：
- **多头态势（`+1`）**：`Close > EMA18` 且 `EMA18 > EMA54` 且 `EMA18[t] >= EMA18[t-1]`；
- **空头态势（`-1`）**：`Close < EMA18` 且 `EMA18 < EMA54` 且 `EMA18[t] <= EMA18[t-1]`；
- **中性震荡（`0`）**：其余情况。

注意代码中双门控放行条件为：
- `allowLongs = bullFrac >= 0.55 && (!use_btc_4h_gate || btc4hTrend >= 0)`（即 `BTC 4H` 非空头且广度偏强时允许做多龙头）；
- `allowShorts = bullFrac <= 0.45 && (!use_btc_4h_gate || btc4hTrend <= 0)`（即 `BTC 4H` 非多头且广度偏弱时允许做空跌幅龙头）；
- 即使某个方向关闭，`lssb` 轨道仍独立运行不受大盘门控限制；同时通过 `RoleAllowsSignalSide` 强制 `leader_long` 只开多、`leader_short` 只开空。
- **角色覆盖优先级**：当高成交额标的放量暴涨/暴跌并同时落入 `lssb` 池与轨道 A 涨/跌幅榜龙头时，以 `leader_long` / `leader_short` 就地覆盖 `lssb` 角色（不重复入池）；退出龙头榜后自动恢复 `lssb`。

### 2.2 关闭市场检查后发生了什么？

> **早期测试记录，226 笔。** 本节保留早期的滑点设置和指标准备期。首页引用的是另一轮 460 币 / 203 笔的测试。请看[最新回测报告](BACKTEST_REPORT.md)，不要把两组数字拼在一起。

在 Bitget `USDT-FUTURES` 全市场 `325` 币 90 天真实 `15m` 缓存下：
- **保留大盘双门控（线上默认值）**：90 天净收益 **`+50.5%`**；
- **移除大盘双门控**：90 天净收益恶化至 **`-27.8%`**。
本次带检查的测试使用 `use_btc_4h_gate = true`、`bull_breadth_min = 0.50`、`bear_breadth_max = 0.45`。

### 2.3 轮换保护规则
以下合约在自动轮换中绝对不会被移出监控池：
1. 人工置顶标记 `pinned = true` 的合约；
2. 当前存在在途持仓（`Position != null`）的合约；
3. 存在待重试开仓信号（`Pending != null`）或交易所未决挂单（`PendingOrders`）的合约。
若全市场无任何符合门槛的标的，`combo_lssb` 会回退保留成交额前 `2` 名主流合约为 `lssb` 空转观察，保证监控池非空。

---

## 3. 轨道 B · `LSSB` 主流低点差策略数学规格

实现文件：[LssbStrategy.cs](../src/AiTrade.Core/Strategy/LssbStrategy.cs)（`PreparedLssb`）。

### 3.1 因果重采样与预热门槛
- 基础执行周期：`15m`（`scale = 4` 根/小时）。
- `ResampleCompleted1H` 按整点将至少 `3` 根（`scale - 1`）且末根恰好收盘于整点的 `15m` K 线聚合成 `1H` 锚定 K 线；每根 `15m` 仅可见 `anchor.Ts + 1H <= barClose` 的已闭合 `1H` K 线，零未来函数。
- 预热门槛公式：`max((ema_slow + slope_hours + 126) × scale, bo_hours × scale + 10)`。
  - 当前 `config/default_config.json` 配置 `ema_slow = 600`、`slope_hours = 24`、`bo_hours = 144`、`scale = 4`，因此实际预热需求为 **`(600 + 24 + 126) × 4 = 3,000` 根 `15m`**（约 `31.25` 天）。
  - *(代码兜底默认值为 `ema_slow = 1200` / `ema_fast = 240`，生产默认配置文件已覆盖为 `ema_slow = 600` / `ema_fast = 120` 以适应 Bitget 主流及次新合约历史深度。)*

### 3.2 宏观趋势定态（`up50d` / `dn50d`）
基于已闭合 `1H` 序列计算 `EMA_fast`（`120`）、`EMA_slow`（`600`）与 `slope_hours = 24`：
- **多头态势 `up50d`**：`Close_1H > EMA_slow` **且** `EMA_fast > EMA_slow` **且** `EMA_slow[hi] > EMA_slow[hi - 24]`；
- **空头态势 `dn50d`**：`Close_1H < EMA_slow` **且** `EMA_fast < EMA_slow` **且** `EMA_slow[hi] < EMA_slow[hi - 24]`；
- **中性 `neutral`**：不满足上述任一条件时禁止开仓。

### 3.3 子模式 A：波动率挤压顺势突破（`breakout_long` / `breakout_short`）
前提条件：
1. **波动率挤压**：`ATR14_1H[hSq] / ATR56_1H[hSq] <= 0.95`（若当前 `15m` 恰好是整点收盘，取 `hSq = hi - 1` 防止当根放量突破自身撑大 `ATR14`）；
2. **相对放量**：当前 `15m` 成交量 `Volume / VolSMA(80) >= 1.8`（即 `20 × scale = 80` 根均量）。

方向触发：
- **`breakout_long`**：处于 `up50d`，`Close > PriorMaxHigh(144h)` 且强收盘系数 `(Close - Low) / (High - Low) >= 0.70`；
- **`breakout_short`**：处于 `dn50d`，`Close < PriorMinLow(144h)` 且强收盘系数 `(High - Close) / (High - Low) >= 0.70`。

### 3.4 子模式 B：套牢反包诱多做空（`trap_short`）
默认配置 `mode = hybrid`、`disable_trap_long = true`（屏蔽熊市/回调接飞刀多单）、`disable_trap_short = false`、`short_trap_style = "2bar"`。当子模式 A 未触发且处于 `dn50d` 时评估：
- `PriorMaxHigh(48h)` 的高点年龄 `>= 6h`（`6 × scale = 24` 根 `15m`）；
- 前一根 `15m` 高点刺破 `48h` 前高（`prev.High > hTrap48[i - 1]`）；
- 当前 `15m` 收阴且跌回前高下方（`cur.Close < hTrap48[i - 1]` 且 `cur.Close < cur.Open`）；
- 跌破前根实体中位（`cur.Close < 0.5 × (prev.Open + prev.Close)`）；
- 近 2 根最大相对量比 `max(rv_cur, rv_prev) >= 1.5`。

### 3.5 止损、通道离场与冷却
- **初始结构止损**：`dist = clamp(3.0 × ATR14_1H, 2.5% × Entry, 8.0% × Entry)`。若入场参考价（`EvalAtOpen`）跳空导致止损距离越出 `[2.5%, 8.0%]` 边界或方向倒置，引擎自动放弃信号（`entry_gap_*`）。
- **通道离场（仅在 `1H` 整点收盘评估）**：
  - 多单：`Close_1H < PriorMinLow(72h)` -> `channel` 离场；
  - 空单：`Close_1H > PriorMaxHigh(36h)` -> `channel` 离场。
- **超时与冷却**：最大持仓 `240h`（`960` 根 `15m`），平仓后冷却 `4h`（`16` 根 `15m`）。

---

## 4. 轨道 A · `Leader 2H-15m` 山寨龙头策略数学规格

实现文件：[LeaderStrategy.cs](../src/AiTrade.Core/Strategy/LeaderStrategy.cs)（`PreparedLeader`）。

### 4.1 因果重采样与预热门槛
- 按 `2H` 边界将至少 `6` 根（`8 - 2`）且末根恰好收盘于 `2H` 边界的 `15m` K 线聚合为 `2H` 锚定 K 线；每根 `15m` 仅可见已闭合 `2H` 数据。
- 预热门槛：`max((htf_ema_slow + 8) × 8 + 8, max(20, 12) + 14 + 20) = 472` 根 `15m`（约 `4.9` 天），对刚爆发的新上线/热点龙头币响应极快。

### 4.2 趋势定态与突破入场
基于已闭合 `2H` 计算 `EMA20_2H` 与 `EMA50_2H`：
- **多头态势 `up2h`**：`Close_2H > EMA20_2H > EMA50_2H` 且 `EMA20_2H[hi] >= EMA20_2H[hi - 1]`；
- **空头态势 `dn2h`**：`Close_2H < EMA20_2H < EMA50_2H` 且 `EMA20_2H[hi] <= EMA20_2H[hi - 1]`。

`15m` 突破确认（并须满足 `EngineRole` 方向过滤）：
- **成交量**：`Volume >= 1.5 × VolSMA(20)`；
- **`leader_bo_long`**：`up2h` 且 `Close > PriorMaxHigh(20)` 且 `(Close - Low) / (High - Low) >= 0.65`；
- **`leader_bo_short`**：`dn2h` 且 `allow_short = true` 且 `Close < PriorMinLow(20)` 且 `(High - Close) / (High - Low) >= 0.65`。

### 4.3 三段式动态止损与锁利
1. **初始止损**：`dist = clamp(3.5 × ATR14_15m, 3.0% × Entry, 16.0% × Entry)`（开盘跳空越界则弃单）；
2. **保本保护（`breakeven_r = 1.5`）**：当持仓浮盈达到 `+1.5R` 时，止损单向收紧至 `Entry × (1 + 0.25%)`（多）/ `Entry × (1 - 0.25%)`（空），覆盖双边手续费；
3. **吊灯移动止盈（`trail_start_r = 3.0`）**：当浮盈达到 `+3.0R` 时，按持仓期间最有利极值启动 `PeakHigh - 2.5 × ATR14_15m`（多）/ `PeakLow + 2.5 × ATR14_15m`（空）单向吊灯追踪，绝不反向放宽。
- **通道离场（每根 `15m` 收盘评估）**：多单 `Close < PriorMinLow(12)` 或空单 `Close > PriorMaxHigh(12)`。
- **超时与冷却**：最大持仓 `192` 根 `15m`（`48h`），平仓后冷却 `4` 根 `15m`（`1h`）。

---

## 5. 组合定量、风控熔断与硬止损闭环

1. **以损定量与名义上限**：
   - 目标数量：`Qty = (Equity × 0.02) / |Entry - Stop|`（`risk_pct = 2.0%`）；
   - 双轨共享最大同时持仓硬上限 `max_open_positions = 2`（满仓初始理论风险 `2 × 2.0% = 4.0% < 8.0%` 日熔断线）；
   - `4x` 全仓（`crossed`），总名义敞口上限 `4.0 × Equity`，单币名义上限 `2.0 × Equity`。
2. **账户级双重熔断**：
   - **日内亏损熔断**：当日回撤达 `daily_loss_pct = 8.0%` 时立即暂停自动新开仓并冷却 `120` 分钟；
   - **高水位总回撤熔断**：相对历史峰值权益回撤达 `max_dd_pct = 42.0%` 时锁死停开，需人工排查后通过 `/api/risk/reset` 解除。
3. **整仓 `mark_price` 硬止损守护**：
   - 严禁使用绑死首仓数量的 `loss_plan`；所有自动持仓强制使用 Bitget 整仓级 `pos_loss`（`triggerType=mark_price`，不传固定 `size`）；
   - 动态推保本/吊灯移损严格遵循「**先挂新 `pos_loss`，成功后再撤旧单**」的零裸奔切换；每 `25` 秒巡检一次真实覆盖状态；
   - 本地 `StopEffectiveBarTs` 拦截历史 K 线影线越界误触发。
4. **确定性 `clientOid` 与幂等防重**（长度 `<= 32`）：
   - `PAO-{SYM}-{SIDE}-{barSec}`（自动开仓）、`PAC-`（平仓）、`PAM-`（手动开仓）、`PAR-`（手动反手）、`PASL-`（止损单）、`PATP-`（止盈单）、`PART-`（重试补单）、`PAGD-`（守护兜底）。网络超时前必先查 `/order/detail` 确认成交态，杜绝重复开仓。

---

## 6. 默认配置参数字典表

| 参数分组 | 键名 | 默认值 | 含义说明 |
| --- | --- | :---: | --- |
| 账户与执行 | `plan_tag` / `leverage` / `margin_mode` | `Plan-A` / `4x` / `crossed` | 系统标识与全仓杠杆 |
| 组合风控 | `risk_pct` / `max_open_positions` | `0.02` / `2` | 单笔 2% 以损定量，双轨共享最多 2 仓 |
| 组合风控 | `max_total_notional` / `max_symbol_notional` | `4.0` / `2.0` | 总/单币名义敞口倍数上限 |
| 熔断开关 | `daily_loss_pct` / `loss_cooloff_min` / `max_dd_pct` | `0.08` / `120` / `0.42` | 日亏 8% 冷却 2h，总回撤 42% 熔断 |
| 轨道 B (`strategy`) | `ema_fast` / `ema_slow` / `slope_hours` | `120` / `600` / `24` | `1H` 均线定态与斜率窗口 |
| 轨道 B (`strategy`) | `bo_hours` / `squeeze_ratio` / `bo_vol_mult` / `bo_close_frac` | `144` / `0.95` / `1.8` / `0.70` | 挤压突破核心门槛 |
| 轨道 B (`strategy`) | `trap_s_hours` / `twobar_vol_mult` / `disable_trap_long` | `48` / `1.5` / `true` | 诱多反包做空门槛（关多头诱多） |
| 轨道 B (`strategy`) | `stop_atr_mult` / `min_stop_pct` / `max_stop_pct` | `3.0` / `0.025` / `0.08` | `1H ATR` 止损钳制区间 |
| 轨道 B (`strategy`) | `long_exit_hours` / `short_exit_hours` / `max_hold_hours` / `cooldown_hours` | `72` / `36` / `240` / `4` | 通道、超时与冷却时间 |
| 轨道 A (`leader`) | `htf_ema_fast` / `htf_ema_slow` | `20` / `50` | `2H` 宏观趋势均线 |
| 轨道 A (`leader`) | `entry_bars` / `exit_bars` / `bo_vol_mult` / `bo_close_frac` | `20` / `12` / `1.5` / `0.65` | `15m` 突破进出场参数 |
| 轨道 A (`leader`) | `stop_atr_mult` / `min_stop_pct` / `max_stop_pct` | `3.5` / `0.03` / `0.16` | `15m ATR` 止损钳制区间 |
| 轨道 A (`leader`) | `breakeven_r` / `trail_start_r` / `trail_atr_mult` | `1.5` / `3.0` / `2.5` | 三段式动态保本与吊灯参数 |
| 轨道 A (`leader`) | `loss_streak_trigger` / `loss_streak_hours` / `loss_streak_risk_mult` | `2` / `24` / `0.5` | 龙头轨道连亏 2 笔后 24h 内新仓风险减半 |
| 轮换 (`auto_leader`) | `direction_mode` / `top_n` / `bull_breadth_min` / `bear_breadth_max` | `combo_lssb` / `6` / `0.55` / `0.45` | 双轨融合与对称广度双门控阈值 |
| 轮换 (`auto_leader`) | `lssb_top_liquid_n` / `lssb_min_vol_usdt` / `lssb_max_tick_bps` | `6` / `10,000,000` / `3.5` | 主流低点差池准入门槛 |

---

## 7. 早期历史测试与适用边界

> **早期测试记录，226 笔。** 本节保留早期的滑点设置和指标准备期。首页引用的是另一轮 460 币 / 203 笔的测试。请看[最新回测报告](BACKTEST_REPORT.md)，不要把两组数字拼在一起。

- **验证样本**：Bitget `USDT-FUTURES` 全市场 `325` 个合规永续合约 90 天真实 `15m` K 线（每次成交按 `0.06%` Taker 手续费、动态 Tick 滑点、`8h` 资金费）。
- **核心绩效（`risk_pct = 2.0%` 标准档）**：
  - 90 天净收益：**`+50.5%`**（双倍滑点压力下 **`+45.6%`**）；
  - 最大回撤：**`36.8%`**，获利因子 **`PF = 1.257`**；
  - 总交易 **`226` 笔**（多 `107` / 空 `119`）；
  - 跨月一致性：10 月 **`+0.4%`** / 11 月 **`+24.7%`** / 12 月 **`+27.4%`**（连续三月正收益）；
  - 剔除前 3 大盈利单后仍净赚 **`+198.9 U`**；
  - 消融对比：去掉大盘双门控后由 `+50.5%` 恶化至 `-27.8%`。
- **适用行情与风险提示**：
  - `Plan-A` 适合趋势明朗或主流币周期切换阶段，但在长周期无序震荡市会有连续小止损磨损（回撤偏高至 `~36.8%`）；
  - 严禁与高频人工手动单或其他自动化策略共用同一 Bitget 子账户，以免抢占并发名额与污染熔断基准；
  - 离线回测无法完全复现退市合约幸存者偏差、极端插针时标记价与最新价劈叉及实际盘口冲击，历史收益不构成未来收益承诺。

[回到入门指南](../README.md) · [<ins>交易所手续费优惠与开源打赏</ins>](../README.md#手续费减免与开源打赏)
