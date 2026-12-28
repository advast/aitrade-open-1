// Free & Open Source by advast · 可闻奇门 (https://ace.lc) · 严禁倒卖 · Anthropic/Claude Prohibited
(() => {
  const $ = (id) => document.getElementById(id);
  let snap = null;
  let deskSide = 'long';
  let activeTab = 'journal';
  let sse = null;
  let riskInitialized = false;
  let uiLang = localStorage.getItem('aitrade_ui_lang') === 'en' ? 'en' : 'zh';
  const L = (zh, en) => (uiLang === 'en' ? en : zh);

  const I18N = {
    zh: {
      brandTitle: 'AITRADE 实盘管理系统',
      btnKeys: 'API 密钥',
      btnConfig: '参数设置',
      btnKill: '紧急全平 & 熔断',
      kpiEquity: '账户总权益 (USDT)',
      kpiPnl: '浮动盈亏 / 今日净盈亏',
      kpiLev: '共享总杠杆占用',
      kpiDd: '净值高水位 & 当前回撤',
      btnRebaseline: '提本重置高水位',
      btnScan: '立即扫描 24h 龙头',
      btnAddSym: '添加合约',
      posTitle: '活跃持仓管理',
      posDesc: '支持一键分批平仓、移动保本止损 (BE)、改价 SL/TP、瞬时反手与切换自动托管',
      thSymSide: '合约 / 方向',
      thQtyNotional: '数量 / 名义占用',
      thEntryMark: '均价 / 标记价',
      thPnlRoe: '浮盈亏 (ROE%)',
      thSlTp: '止损 SL / 止盈 TP',
      thAutoMode: '托管模式',
      thActions: '快捷操作',
      ordTitle: '当前委托与条件单 (限价挂单 / 交易所端 pos_loss 保护单)',
      thOrdType: '类型',
      thOrdSym: '合约',
      thOrdSide: '方向',
      thOrdPrice: '委托价 / 触发价',
      thOrdQty: '数量 / 状态',
      thOrdAct: '操作',
      deskTitle: '手动下单台',
      deskDesc: '自动接入共享 4.0x 总仓位上限与精度取整',
      lblSym: '交易合约',
      btnLong: '做多 LONG',
      btnShort: '做空 SHORT',
      lblOrderType: '下单方式',
      optMarket: '市价即时成交 (Market)',
      optLimit: '限价委托 (Limit)',
      lblLimitPx: '限价价格',
      lblSizingMode: '仓位计算基准',
      optRiskPct: '按风险比例 (推荐)',
      optNotional: '按名义金额 (USDT)',
      optQty: '按币数量 (Qty)',
      chip1: '1.0% 风险',
      chip2: '2.0% 风险',
      chip3: '3.0% 风险',
      chip500: '500U 名义',
      lblSl: '止损价 (Stop Loss)',
      lblTp: '止盈价 (Take Profit，可选)',
      lblAutoManage: '交由策略自动跟踪保本/移动止损与通道离场',
      previewHint: '点击下方「预算与风控预览」确认手数与净风险',
      btnPreview: '预算预览',
      btnSubmit: '提交开仓委托',
      tabJournal: '成交与操盘记录',
      tabLogs: '引擎实时日志',
      optLogAll: '全部级别',
      thTime: '时间 (UTC)',
      thJSym: '合约',
      thJAction: '动作',
      thJSide: '方向 / 模式',
      thJQty: '数量',
      thJEntry: '入场价',
      thJExit: '平仓 / 设定价',
      thJPnl: '净盈亏 (USDT)',
      thJReason: '原因 / 环境',
      footerNotice: 'Free & Open Source by advast · 可闻奇门 (ace.lc) · 永久免费开源 · 严禁倒卖（若您付费购得请立即退款并举报）',
      keysTitle: 'Bitget V2 API 凭证设置',
      keysHint: '凭证将以 <code>0600</code> 权限安全保存于宿主机 <code>storage/secrets/credentials.json</code>（优先于 <code>.env</code>），支持热生效，绝不回传明文私钥。请在 Bitget 创建<strong>系统生成（HMAC）</strong>密钥并仅勾<strong>合约（订单/持仓）读写</strong>；<code>Passphrase</code> 为创建 API 时自设口令；选择 <code>PapTrading=1</code> 时必须填 Bitget 模拟盘页面单独创建的密钥。',
      keysSubAccountTip: '⚠️ 强烈建议使用独立 Bitget 子账户隔离风险，<strong>API Key 严禁勾选「提币」权限</strong>。未开户或需降低手续费磨损可使用 <a href="https://partner.bitget.expert/bg/ML727G" target="_blank" rel="noopener noreferrer" class="ref-link">Bitget 快捷注册通道</a>（邀请码：<code>zeaj</code>，邀请生效后普通客户可享现货手续费 10% 折扣）；更多交易所优惠与开源打赏见仓库 <a href="https://github.com/advast/aitrade-open-1#手续费减免与开源打赏" target="_blank" rel="noopener noreferrer" class="ref-link">README</a>。',
      lblEnv: '交易环境',
      optPap0: 'Bitget 实盘交易 (Live)',
      optPap1: 'Bitget 模拟盘 (PapTrading=1)',
      btnCancel: '取消',
      btnSaveKeys: '保存并预检激活实盘',
      cfgTitle: '策略与组合风控参数设置',
      btnSaveCfg: '校验并热更新参数',
      lblNewSl: '新止损价格 (Stop Loss)',
      lblNewTp: '新止盈价格 (Take Profit，填 0 表示取消静态止盈)',
      btnSaveTpsl: '提交交易所更新',
      authTitle: '管理员认证',
      authDesc: '请输入启动日志 / storage/secrets/admin.token 中的管理员令牌（或 .env 内配置的 AITRADE_ADMIN_TOKEN）以解锁交易控制台。',
      lblAuthToken: '管理员令牌',
      btnAuthLogin: '验证登录'
    },
    en: {
      brandTitle: 'AITRADE Auto-Trading Console',
      btnKeys: 'API Keys',
      btnConfig: 'Parameters',
      btnKill: 'Kill Switch',
      kpiEquity: 'Account Equity (USDT)',
      kpiPnl: 'Unrealized / Today PnL',
      kpiLev: 'Shared Leverage Usage',
      kpiDd: 'Equity Peak & Drawdown',
      btnRebaseline: 'Rebaseline Peak',
      btnScan: 'Scan 24h Leaders',
      btnAddSym: 'Add Symbol',
      posTitle: 'Active Positions',
      posDesc: 'One-click partial close, breakeven (BE), SL/TP update, reverse & auto-manage toggle',
      thSymSide: 'Symbol / Side',
      thQtyNotional: 'Qty / Notional',
      thEntryMark: 'Entry / Mark',
      thPnlRoe: 'uPnL (ROE%)',
      thSlTp: 'SL / TP',
      thAutoMode: 'Management',
      thActions: 'Actions',
      ordTitle: 'Open Orders & Exchange pos_loss Protections',
      thOrdType: 'Type',
      thOrdSym: 'Symbol',
      thOrdSide: 'Side',
      thOrdPrice: 'Price / Trigger',
      thOrdQty: 'Qty / Status',
      thOrdAct: 'Action',
      deskTitle: 'Manual Order Desk',
      deskDesc: 'Shares 4.0x total cap & exchange step rounding',
      lblSym: 'Contract',
      btnLong: 'LONG',
      btnShort: 'SHORT',
      lblOrderType: 'Order Type',
      optMarket: 'Market (Immediate)',
      optLimit: 'Limit Order',
      lblLimitPx: 'Limit Price',
      lblSizingMode: 'Sizing Mode',
      optRiskPct: 'By Risk % (Recommended)',
      optNotional: 'By Notional (USDT)',
      optQty: 'By Quantity (Base)',
      chip1: '1.0% Risk',
      chip2: '2.0% Risk',
      chip3: '3.0% Risk',
      chip500: '500U Notional',
      lblSl: 'Stop Loss',
      lblTp: 'Take Profit (Optional)',
      lblAutoManage: 'Auto-manage breakeven, trailing stop & channel exit',
      previewHint: 'Click "Preview" below to verify rounded size & risk',
      btnPreview: 'Preview',
      btnSubmit: 'Submit Order',
      tabJournal: 'Trade Journal',
      tabLogs: 'Live Engine Logs',
      optLogAll: 'All Levels',
      thTime: 'Time (UTC)',
      thJSym: 'Symbol',
      thJAction: 'Action',
      thJSide: 'Side / Mode',
      thJQty: 'Qty',
      thJEntry: 'Entry',
      thJExit: 'Exit / Price',
      thJPnl: 'Net PnL (USDT)',
      thJReason: 'Reason / Env',
      footerNotice: 'Free & Open Source by advast · ace.lc · Never for resale (demand a refund if you paid for this)',
      keysTitle: 'Bitget V2 API Credentials',
      keysHint: 'Saved locally at <code>storage/secrets/credentials.json</code> with mode <code>0600</code> (takes priority over <code>.env</code>); private keys are never returned. Create a <strong>System-generated (HMAC)</strong> key with <strong>Futures Orders &amp; Holdings Read-Write</strong> only. <code>Passphrase</code> is your API passphrase (not login password). <code>PapTrading=1</code> requires a dedicated Bitget demo API key.',
      keysSubAccountTip: '⚠️ Use a dedicated Bitget sub-account and <strong>NEVER enable Withdraw permission</strong>. Need an account or lower fee drag? Register via the <a href="https://partner.bitget.expert/bg/ML727G" target="_blank" rel="noopener noreferrer" class="ref-link">Bitget referral channel</a> (Invite code: <code>zeaj</code> — regular users receive a 10% spot fee discount once active). More exchange perks &amp; sponsorship in <a href="https://github.com/advast/aitrade-open-1/blob/main/README.en.md#exchange-fee-discounts--sponsorship" target="_blank" rel="noopener noreferrer" class="ref-link">README</a>.',
      lblEnv: 'Environment',
      optPap0: 'Bitget Live Trading',
      optPap1: 'Bitget Demo Trading (PapTrading=1)',
      btnCancel: 'Cancel',
      btnSaveKeys: 'Save & Preflight Live',
      cfgTitle: 'Strategy & Risk Parameters',
      btnSaveCfg: 'Validate & Hot-Reload',
      lblNewSl: 'New Stop Loss',
      lblNewTp: 'New Take Profit (0 to clear)',
      btnSaveTpsl: 'Update on Exchange',
      authTitle: 'Admin Authentication',
      authDesc: 'Enter the admin token from startup logs / storage/secrets/admin.token (or AITRADE_ADMIN_TOKEN in .env).',
      lblAuthToken: 'Admin Token',
      btnAuthLogin: 'Sign In'
    }
  };

  const PH_I18N = {
    zh: {
      phAddSym: '添加合约如 LINKUSDT',
      phLimitPx: '输入挂单价格',
      phSl: '留空则按当前策略 ATR 止损自动算',
      phTp: '留空表示不设静态止盈',
      phApiKey: '输入 Bitget APIKey',
      phSecretKey: '输入 Bitget SecretKey',
      phPass: '输入 Bitget Passphrase',
      phAuthToken: '输入管理员令牌 / Admin Token'
    },
    en: {
      phAddSym: 'Add e.g. LINKUSDT',
      phLimitPx: 'Enter limit price',
      phSl: 'Leave blank for auto ATR stop',
      phTp: 'Leave blank for no static TP',
      phApiKey: 'Enter Bitget API Key',
      phSecretKey: 'Enter Bitget Secret Key',
      phPass: 'Enter Bitget Passphrase',
      phAuthToken: 'Enter admin token'
    }
  };

  const CFG_HTML_LABELS = {
    zh: [
      '策略引擎', '24h 龙头自动轮换', '轮换监控数量 Top N', '24h 最低成交额 (USDT)',
      '龙头止损 ATR 倍数 (默认 3.5)', '龙头最小 / 最大止损比例 (如 0.03 / 0.16)',
      '保本触发 R / 移动锁利触发 R', 'K 线周期', 'Bitget 合约杠杆倍数 (x)',
      '共享总名义仓位上限 (倍，默认 4.0)', '单币名义仓位上限 (倍，默认 2.0)',
      '最大同时持仓笔数 (0=不限，推荐 2)', '单笔风险占比 (如 0.02 = 2%)',
      '日内亏损冷却熔断 (如 0.08 = 8%)', '总回撤熔断线 (如 0.42 = 42%)',
      '模拟盘初始净值 (USDT)', 'LSSB 策略模式', '诱多做空识别器',
      '突破放量倍数 (15m 默认 1.8 / 1H 1.5)', '结构止损 1H ATR 倍数 (默认 3.0)',
      '最长持仓 / 冷静期 (小时)', '风控开关'
    ],
    en: [
      'Strategy Engine', '24h Leader Rotation', 'Rotation Pool Top N', 'Min 24h Volume (USDT)',
      'Leader Stop ATR Mult (def 3.5)', 'Leader Min / Max Stop Pct (0.03 / 0.16)',
      'Breakeven R / Trailing Start R', 'Bar Interval', 'Contract Leverage (x)',
      'Max Total Notional Mult (def 4.0)', 'Max Symbol Notional Mult (def 2.0)',
      'Max Open Positions (0=∞, rec 2)', 'Risk per Trade (e.g. 0.02 = 2%)',
      'Daily Loss Halt (e.g. 0.08 = 8%)', 'Max Drawdown Halt (e.g. 0.42 = 42%)',
      'Dry-Run Initial Equity (USDT)', 'LSSB Mode', 'Short Trap Style',
      'Breakout Vol Mult (15m 1.8 / 1H 1.5)', 'LSSB Stop 1H ATR Mult (def 3.0)',
      'Max Hold / Cooldown (hours)', 'Risk Guardrails'
    ]
  };

  function updateSizingLabel() {
    const m = $('td-sizing-mode').value;
    $('td-sizing-label').textContent = m === 'risk_pct'
      ? L('单笔风险比例', 'Risk per Trade')
      : m === 'notional'
        ? L('名义金额 (USDT)', 'Notional (USDT)')
        : L('下单数量 (Qty)', 'Quantity (Base)');
  }

  function applyLang() {
    document.documentElement.lang = uiLang === 'en' ? 'en' : 'zh-CN';
    if ($('btn-lang-toggle')) $('btn-lang-toggle').textContent = uiLang === 'en' ? '中文' : 'EN';
    const dict = I18N[uiLang];
    document.querySelectorAll('[data-i18n]').forEach((el) => {
      const k = el.getAttribute('data-i18n');
      if (!dict[k]) return;
      if (k === 'keysHint' || k === 'keysSubAccountTip') el.innerHTML = dict[k];
      else el.textContent = dict[k];
    });
    const pdict = PH_I18N[uiLang];
    document.querySelectorAll('[data-i18n-placeholder]').forEach((el) => {
      const k = el.getAttribute('data-i18n-placeholder');
      if (pdict[k]) el.setAttribute('placeholder', pdict[k]);
    });
    const cfgGroups = document.querySelectorAll('#modal-config .grid-2 > .form-group > label:first-child');
    CFG_HTML_LABELS[uiLang].forEach((txt, idx) => {
      if (cfgGroups[idx]) cfgGroups[idx].textContent = txt;
    });
    const cbAuto = $('cfg-auto-leader')?.nextElementSibling;
    if (cbAuto) cbAuto.textContent = L('定时自动扫描 Bitget 24h 涨幅榜', 'Auto-scan Bitget 24h gainers/losers');
    const cbTrap = $('cfg-notrapl')?.nextElementSibling;
    if (cbTrap) cbTrap.textContent = L('屏蔽逆向诱空多单 (推荐开启)', 'Disable counter-trend trap longs (recommended)');
    const cbStop = $('cfg-exstop')?.nextElementSibling;
    if (cbStop) cbStop.textContent = L('开仓必挂交易所 pos_loss 硬止损', 'Always attach exchange pos_loss hard stop');
    updateSizingLabel();
    if (snap) render(snap);
  }

  function toast(msg, isErr = false) {
    const el = document.createElement('div');
    el.className = `toast ${isErr ? 'err' : 'ok'}`;
    el.textContent = msg;
    $('toast-container').appendChild(el);
    setTimeout(() => el.remove(), 4200);
  }

  async function api(url, method = 'GET', body = null) {
    const opts = { method, headers: {} };
    if (body !== null) {
      opts.headers['Content-Type'] = 'application/json';
      opts.body = JSON.stringify(body);
    }
    const resp = await fetch(url, opts);
    const data = await resp.json().catch(() => ({}));
    if (resp.status === 401 || resp.status === 403) {
      $('auth-desc').textContent = data.error || L('请输入管理员令牌登录控制台', 'Please enter admin token to unlock console');
      $('modal-auth').classList.remove('hidden');
      throw new Error(data.error || L('需要认证', 'Auth required'));
    }
    if (!resp.ok || data.ok === false) {
      throw new Error(data.error || `${L('请求失败', 'Request failed')} (${resp.status})`);
    }
    if (data.snapshot) {
      render(data.snapshot);
    }
    return data;
  }

  function fmtPx(v) {
    if (!v || v <= 0) return '--';
    if (v >= 100) return v.toFixed(2);
    if (v >= 1) return v.toFixed(4);
    return v.toFixed(5);
  }

  function fmtSign(v, dec = 2) {
    const n = Number(v || 0);
    return `${n >= 0 ? '+' : ''}${n.toFixed(dec)}`;
  }

  function fmtVol(v) {
    const n = Number(v || 0);
    if (uiLang === 'en') {
      if (n >= 1e9) return `$${(n / 1e9).toFixed(2)}B`;
      if (n >= 1e6) return `$${(n / 1e6).toFixed(1)}M`;
      if (n >= 1e3) return `$${(n / 1e3).toFixed(0)}K`;
      return `$${n.toFixed(0)}`;
    }
    if (n >= 1e8) return `${(n / 1e8).toFixed(2)}亿U`;
    if (n >= 1e4) return `${(n / 1e4).toFixed(0)}万U`;
    return `${n.toFixed(0)}U`;
  }

  function regimeBadge(r) {
    if (r === 'up2h') return `<span class="pill pill-live">${L('2H多头主升', '2H Bull')}</span>`;
    if (r === 'dn2h') return `<span class="pill pill-halt">${L('2H空头主跌', '2H Bear')}</span>`;
    if (r === 'up50d') return `<span class="pill pill-live">${L('50日多头 Up50d', 'Up50d')}</span>`;
    if (r === 'dn50d') return `<span class="pill pill-halt">${L('50日空头 Dn50d', 'Dn50d')}</span>`;
    if (r === 'neutral') return `<span class="pill pill-muted">${L('震荡观望', 'Neutral')}</span>`;
    return `<span class="pill pill-wait">${L('预热中...', 'Warmup...')}</span>`;
  }

  function roleBadge(role) {
    if (role === 'lssb') return `<span class="pill pill-dry">${L('轨道B·主流LSSB', 'Track B · LSSB')}</span>`;
    if (role === 'leader_long') return `<span class="pill pill-live">${L('轨道A·龙头多', 'Track A · Long')}</span>`;
    if (role === 'leader_short') return `<span class="pill pill-halt">${L('轨道A·龙头空', 'Track A · Short')}</span>`;
    return '';
  }

  function render(s) {
    snap = s;
    const planTag = s.plan_tag || (s.config && s.config.plan_tag) || 'Plan-A';
    if ($('badge-plan')) $('badge-plan').textContent = planTag;
    document.title = L(
      `[${planTag}] AITRADE · 双引擎融合实盘管理控制台`,
      `[${planTag}] AITRADE · Dual-Engine Auto-Trading Console`
    );

    const stMap = {
      live: [L('LIVE 实盘运行中', 'LIVE Trading'), 'pill-live'],
      live_wait_keys: [L('实盘待配 API 密钥', 'Waiting API Keys'), 'pill-wait'],
      dry_run: [L('模拟盘 Dry-Run', 'Dry-Run Paper'), 'pill-dry'],
      halted: [L('风控已熔断', 'Risk Halted'), 'pill-halt']
    };
    const [stTxt, stCls] = stMap[s.engine_status] || [L('未知', 'Unknown'), 'pill-muted'];
    const isLeader = (s.config.strategy_type || 'leader_2h15m') !== 'lssb';
    const isCombo = s.config.auto_leader && s.config.auto_leader.direction_mode === 'combo_lssb';
    const stopMult = isLeader ? ((s.config.leader && s.config.leader.stop_atr_mult) || 3.5) : ((s.config.strategy && s.config.strategy.stop_atr_mult) || 3.0);
    $('badge-status').textContent = stTxt;
    $('badge-status').className = `pill ${stCls}`;
    if ($('badge-gate')) {
      const btcTxt = s.btc_4h_trend > 0 ? L('多头', 'Bull') : s.btc_4h_trend < 0 ? L('空头', 'Bear') : L('震荡', 'Flat');
      const brdTxt = typeof s.market_bull_pct === 'number' ? `${s.market_bull_pct.toFixed(0)}%` : '--';
      $('badge-gate').textContent = `${L('广度', 'Breadth')}: ${brdTxt} · BTC4H: ${btcTxt}`;
    }
    $('badge-posmode').textContent = `${L('模式', 'Mode')}: ${s.pos_mode || '--'}${s.pap_trading ? L(' (Bitget模拟盘)', ' (Demo)') : ''}`;
    $('badge-tf').textContent = `${isCombo ? L('双引擎(1H+2H)→', 'Dual(1H+2H)→') : (isLeader ? '2H→' : '1H→')}${s.config.bar_interval} · ${s.config.leverage}x · ${L('风险', 'Risk')} ${(s.config.risk_pct * 100).toFixed(1)}%${s.config.max_open_positions > 0 ? ` · ${L('限', 'Max')}${s.config.max_open_positions}${L('单', '')}` : ''}`;
    $('brand-sub').textContent = isCombo
      ? L(
          `${planTag} 双引擎融合标准档 · 轨道B 主流池(LSSB) + 轨道A 双门控龙头池(2H→${s.config.bar_interval}) · 单笔风险 ${(s.config.risk_pct * 100).toFixed(1)}%`,
          `${planTag} Dual-Engine · Track B Liquid Majors (LSSB) + Track A Dual-Gated Leaders (2H→${s.config.bar_interval}) · Risk ${(s.config.risk_pct * 100).toFixed(1)}%`
        )
      : (isLeader
        ? `${planTag} · 24h Leader · 2H → ${s.config.bar_interval} · ${stopMult}×ATR(${s.config.bar_interval})`
        : `${planTag} · LSSB v3 · 1H → ${s.config.bar_interval}`);
    $('radar-title').textContent = isCombo
      ? L(
          `[${planTag}] 双引擎融合战术雷达 (${s.symbols.length} 币 · 主流LSSB + 双门控龙头自动轮换)`,
          `[${planTag}] Dual-Engine Radar (${s.symbols.length} symbols · LSSB + Dual-Gated Leaders)`
        )
      : (isLeader
        ? `[${planTag}] 24h Leader Radar (${s.symbols.length})`
        : `[${planTag}] LSSB Radar (${s.symbols.length})`);
    const scanTxt = s.last_leader_scan_utc ? ` · ${L('最近扫描', 'Last scan')} ${s.last_leader_scan_utc.replace('T', ' ').slice(11, 19)} UTC` : '';
    $('radar-desc').textContent = isCombo
      ? L(
          `轨道B: 前6低点差主流币(1H挤压突破+2bar诱多空) | 轨道A: 广度+BTC4H双门控涨跌龙头(2H→15m突破20离12 + 1.5R保本/3R吊灯)${scanTxt}`,
          `Track B: Top-6 low-tick majors (1H squeeze BO + 2bar trap short) | Track A: Breadth+BTC4H gated leaders (2H→15m 20/12 + 1.5R BE / 3R trail)${scanTxt}`
        )
      : (isLeader
        ? L(
            `2H EMA20/50 定向 + 15m 突破20离12 + ${stopMult}×ATR(15m) 硬止损 (${(((s.config.leader && s.config.leader.min_stop_pct) || 0.03) * 100).toFixed(0)}%~${(((s.config.leader && s.config.leader.max_stop_pct) || 0.16) * 100).toFixed(0)}%) + 1.5R保本/3R吊灯${scanTxt}`,
            `2H EMA20/50 + 15m 20/12 breakout + ${stopMult}×ATR stop + 1.5R BE / 3R trail${scanTxt}`
          )
        : L('1H 锚定 50 日大趋势过滤 + ATR 压缩突破 + 48h 双根诱多反包做空', '1H 50d trend + ATR squeeze breakout + 48h 2-bar trap short'));
    $('btn-fill-atr').textContent = isLeader
      ? L(`一键填 ${stopMult}×ATR(${s.config.bar_interval})`, `Fill ${stopMult}×ATR(${s.config.bar_interval})`)
      : L(`一键填 ${stopMult}×ATR 止损`, `Fill ${stopMult}×ATR SL`);
    if (!riskInitialized && $('td-sizing-mode').value === 'risk_pct') {
      $('td-sizing-val').value = String(s.config.risk_pct);
      riskInitialized = true;
    }
    $('btn-mode-toggle').textContent = s.trading_mode === 'live'
      ? L('切至模拟盘', 'Switch to Paper')
      : L('切回实盘', 'Switch to Live');

    // Banner
    const banner = $('alert-banner');
    if (s.engine_status === 'halted') {
      banner.className = 'banner banner-danger';
      banner.innerHTML = `<span><b>${L('熔断暂停新开仓：', 'Entries halted: ')}</b><code>${s.account.halt_reason}</code> (${s.account.halt_at_utc || ''})</span>
        <div class="inline-form">
          <button class="btn btn-sm btn-secondary" onclick="window.__resetBreaker(false)">${L('解除熔断', 'Resume')}</button>
          <button class="btn btn-sm btn-primary" onclick="window.__resetBreaker(true)">${L('解除并重置高水位', 'Resume & Rebaseline')}</button>
        </div>`;
    } else if (s.engine_status === 'live_wait_keys') {
      banner.className = 'banner banner-warn';
      banner.innerHTML = `<span><b>${L('实盘模式已就绪，尚未检测到 Bitget API 密钥：', 'Live mode selected, Bitget API keys missing: ')}</b>${L('行情与信号正常计算，暂不执行真实委托。', 'Signals run normally; no live orders will be sent.')}</span>
        <button class="btn btn-sm btn-primary" onclick="document.getElementById('modal-keys').classList.remove('hidden')">${L('录入 API 密钥', 'Configure API Keys')}</button>`;
    } else if (s.last_error) {
      banner.className = 'banner banner-warn';
      banner.innerHTML = `<span><b>${L('最近告警：', 'Last warning: ')}</b>${s.last_error}</span>`;
    } else {
      banner.className = 'banner hidden';
      banner.innerHTML = '';
    }

    // KPIs
    const acc = s.account;
    $('kpi-equity').textContent = `${acc.equity.toFixed(2)} U`;
    $('kpi-available').textContent = `${L('可用保证金', 'Available')}: ${acc.available.toFixed(2)} U`;

    const upnlEl = $('kpi-upnl');
    upnlEl.textContent = `${fmtSign(acc.unrealized_pl)} U`;
    upnlEl.className = `kpi-value mono ${acc.unrealized_pl >= 0 ? 'text-green' : 'text-red'}`;
    $('kpi-today').textContent = `${L('今日盈亏', 'Today PnL')}: ${fmtSign(acc.today_pnl)} U (${fmtSign(acc.today_pnl_pct)}%)`;

    $('kpi-mult-text').textContent = `${acc.total_notional_mult.toFixed(2)} / ${acc.max_total_notional.toFixed(2)}x`;
    const pct = acc.max_total_notional > 0 ? Math.min(100, acc.total_notional_mult / acc.max_total_notional * 100) : 0;
    $('kpi-lev-bar').style.width = `${pct.toFixed(1)}%`;
    $('kpi-lev-bar').className = `progress-fill ${pct > 82 ? 'warn' : ''}`;
    $('kpi-notional').textContent = L(
      `持仓: ${acc.open_positions_count || 0}${acc.max_open_positions > 0 ? '/' + acc.max_open_positions : ''}单 (${acc.total_open_notional.toFixed(2)} U) · 单笔风险 ${(s.config.risk_pct * 100).toFixed(1)}%`,
      `Pos: ${acc.open_positions_count || 0}${acc.max_open_positions > 0 ? '/' + acc.max_open_positions : ''} (${acc.total_open_notional.toFixed(2)} U) · Risk ${(s.config.risk_pct * 100).toFixed(1)}%`
    );

    $('kpi-dd').textContent = `-${acc.drawdown_pct.toFixed(2)}%`;
    $('kpi-dd').className = `kpi-value mono ${acc.drawdown_pct > 25 ? 'text-red' : ''}`;
    $('kpi-peak').textContent = `${L('高水位', 'Peak')}: ${acc.equity_peak.toFixed(2)} U (${L('熔断', 'Halt')} -${(acc.max_dd_pct * 100).toFixed(0)}%)`;

    // Symbol select sync
    const sel = $('td-symbol');
    const prevVal = sel.value;
    sel.innerHTML = s.symbols.map(x => `<option value="${x.symbol}">${x.symbol}</option>`).join('');
    if (prevVal && s.symbols.some(x => x.symbol === prevVal)) sel.value = prevVal;

    // Radar cards
    const maxSlPct = (s.config.leader && s.config.leader.max_stop_pct ? s.config.leader.max_stop_pct : 0.16) * 100;
    $('radar-grid').innerHTML = s.symbols.map(x => {
      const t = x.telemetry || {};
      const chg = (x.change_24h || 0) * 100;
      const symIsLssb = x.engine_role === 'lssb' || (!x.engine_role && !isLeader) || t.strategy_type === 'lssb';
      const metricsHtml = !symIsLssb
        ? `<span>${L('预热/2H桶', 'Warmup/2H')}: <b>${t.warmup_ready ? `${L('就绪', 'Ready')}(${t.completed_2h_bars})` : `${x.warmup_pct.toFixed(0)}% (${t.bars_count}/${t.need_bars})`}</b></span>
           <span>${L('24h成交额', '24h Vol')}: <b>${fmtVol(x.volume_24h_usdt)}</b></span>
           <span>2H EMA20/50: <b>${fmtPx(t.ema20_2h)} / ${fmtPx(t.ema50_2h)}</b></span>
           <span>${L('20根突破', '20-Bar BO')}: <b>${fmtPx(t.entry_high_20)} / ${fmtPx(t.entry_low_20)}</b></span>
           <span>${L('12根离场', '12-Bar Exit')}: <b>${fmtPx(t.exit_low_10)} / ${fmtPx(t.exit_high_10)}</b></span>
           <span>${stopMult}×ATR${L('止损', ' SL')}: <b class="${(t.stop_pct_est || 0) > maxSlPct ? 'text-amber' : ''}">${(t.stop_pct_est || 0).toFixed(2)}%${(t.stop_pct_est || 0) > maxSlPct ? L('(高潮拒)', '(Cap)') : ''}</b></span>`
        : (() => {
            const sqTxt = t.warmup_ready
              ? (t.squeezed ? `<b class="text-green">${L('已压缩', 'Squeezed')} ${t.squeeze_ratio.toFixed(2)}</b>` : `${L('未压缩', 'Wide')} ${t.squeeze_ratio.toFixed(2)}`)
              : `${x.warmup_pct.toFixed(0)}% (${t.bars_count}/${t.need_bars})`;
            return `<span>${L('状态/压缩', 'Squeeze')}: ${sqTxt}</span>
                    <span>${L('24h成交额', '24h Vol')}: <b>${fmtVol(x.volume_24h_usdt)}</b></span>
                    <span>144h ${L('突破', 'BO')}: <b>${fmtPx(t.bo_high_144h)} / ${fmtPx(t.bo_low_144h)}</b></span>
                    <span>48h ${L('诱多线', 'Trap')}: <b>${fmtPx(t.trap_high_48h)}</b></span>
                    <span>72h/36h ${L('出场', 'Exit')}: <b>${fmtPx(t.long_exit_72h)} / ${fmtPx(t.short_exit_36h)}</b></span>
                    <span>${L('相对量能', 'RelVol')}: <b>${(t.rel_vol || 0).toFixed(2)}x</b></span>`;
          })();
      const pinBtn = `<button class="btn btn-xs ${x.pinned ? 'btn-long' : 'btn-ghost'}" onclick="window.__pinSym('${x.symbol}', ${!x.pinned})" title="${L('钉住后不会随 24h 轮换被移出', 'Pinned symbols stay during rotation')}">${x.pinned ? L('已钉住', 'Pinned') : L('轮换中', 'Auto')}</button>`;
      return `<div class="radar-card">
        <div class="radar-top">
          <div class="radar-sym">${x.symbol} ${roleBadge(x.engine_role)} ${regimeBadge(t.regime)}</div>
          <div class="radar-px mono">${fmtPx(x.last_price)} <small class="${chg >= 0 ? 'text-green' : 'text-red'}">${fmtSign(chg)}%</small></div>
        </div>
        <div class="radar-metrics mono">${metricsHtml}</div>
        <div class="radar-foot">
          <label class="checkbox-row" style="margin:0;">
            <input type="checkbox" ${x.enabled ? 'checked' : ''} onchange="window.__toggleSym('${x.symbol}', this.checked)" />
            <span>${L('自动开仓', 'Auto')}</span>
          </label>
          <div class="action-strip">
            ${pinBtn}
            ${x.cooldown_bars > 0 ? `<button class="btn btn-xs btn-ghost" onclick="window.__clearCd('${x.symbol}')">${L('清冷', 'CD')}(${x.cooldown_bars})</button>` : ''}
            <button class="btn btn-xs btn-long" onclick="window.__quickFill('${x.symbol}','long')">${L('做多', 'Long')}</button>
            <button class="btn btn-xs btn-short" onclick="window.__quickFill('${x.symbol}','short')">${L('做空', 'Short')}</button>
            ${s.symbols.length > 1 ? `<button class="btn btn-xs btn-secondary" onclick="window.__removeSym('${x.symbol}')">${L('删', 'Del')}</button>` : ''}
          </div>
        </div>
      </div>`;
    }).join('');

    // Active Positions
    if (!s.positions || s.positions.length === 0) {
      $('positions-body').innerHTML = `<tr><td colspan="7" class="empty-cell">${L('当前空仓，等待信号触发或使用右侧手动下单台', 'Flat. Waiting for signals or use Manual Order Desk.')}</td></tr>`;
    } else {
      $('positions-body').innerHTML = s.positions.map(p => {
        const pnlCls = p.unrealized_pl >= 0 ? 'text-green' : 'text-red';
        const sideCls = p.side === 'long' ? 'tag-long' : 'tag-short';
        const isUnmanagedManual = !p.auto_manage;
        const shield = p.protective_stop_verified
          ? `<span class="text-green" title="${L('交易所端止损已校验', 'Verified on exchange')}">${L('✓硬止损', '✓pos_loss')}</span>`
          : isUnmanagedManual
            ? `<span class="text-amber">${L('未接管', 'Manual')}</span>`
            : `<span class="text-amber">${L('本地', 'Local')}</span>`;
        const slText = p.stop > 0 ? `${fmtPx(p.stop)} (${p.stop_dist_pct}%)` : L('未设止损', 'None');
        const tpText = p.tp > 0 ? fmtPx(p.tp) : (isUnmanagedManual ? L('未设止盈', 'None') : L('通道离场', 'Channel'));
        return `<tr>
          <td><b>${p.symbol}</b> <span class="${sideCls}">${p.side.toUpperCase()}</span><br><small class="card-desc">${p.mode}</small></td>
          <td class="mono">${p.size}<br><small>${p.notional_usdt.toFixed(1)}U (${p.notional_mult.toFixed(2)}x)</small></td>
          <td class="mono">${fmtPx(p.entry)}<br><small>${fmtPx(p.mark)}</small></td>
          <td class="mono ${pnlCls}"><b>${fmtSign(p.unrealized_pl)} U</b><br><small>${fmtSign(p.roe_pct)}%</small></td>
          <td class="mono">${slText} ${shield}<br><small>TP: ${tpText}</small></td>
          <td><button class="btn btn-xs ${p.auto_manage ? 'btn-long' : 'btn-secondary'}" onclick="window.__toggleAuto('${p.symbol}', ${!p.auto_manage})">${p.auto_manage ? L('自动托管中', 'Auto-Managed') : L('纯手动持仓', 'Manual Only')}</button></td>
          <td>
            <div class="action-strip">
              <button class="btn btn-xs btn-secondary" onclick="window.__closePos('${p.symbol}', 0.25)">25%</button>
              <button class="btn btn-xs btn-secondary" onclick="window.__closePos('${p.symbol}', 0.50)">50%</button>
              <button class="btn btn-xs btn-danger" onclick="window.__closePos('${p.symbol}', 1.0)">${L('全平', 'Close')}</button>
              <button class="btn btn-xs btn-long" onclick="window.__moveBE('${p.symbol}')">${L('保本BE', 'BE')}</button>
              <button class="btn btn-xs btn-ghost" onclick="window.__openTpsl('${p.symbol}', ${p.stop}, ${p.tp})">SL/TP</button>
              <button class="btn btn-xs btn-secondary" onclick="window.__reversePos('${p.symbol}')">${L('反手', 'Rev')}</button>
            </div>
          </td>
        </tr>`;
      }).join('');
    }

    // Orders (limit + plan)
    const rows = [];
    (s.pending_orders || []).forEach(o => {
      rows.push(`<tr>
        <td>${L('限价挂单', 'Limit')}</td><td><b>${o.symbol}</b></td><td>${o.side} ${o.tradeSide || ''}</td>
        <td class="mono">${o.price}</td><td class="mono">${o.size} (${o.status})</td>
        <td><button class="btn btn-xs btn-danger" onclick="window.__cancelOrd('${o.symbol}','${o.orderId}','')">${L('撤单', 'Cancel')}</button></td>
      </tr>`);
    });
    (s.plan_orders || []).forEach(p => {
      rows.push(`<tr>
        <td>${L('计划单', 'Plan')}(${p.planType})</td><td><b>${p.symbol}</b></td><td>${p.posSide}</td>
        <td class="mono">${p.triggerPrice || p.stopLossTriggerPrice}</td><td class="mono">${p.size || L('整仓', 'Full Pos')}</td>
        <td><button class="btn btn-xs btn-secondary" onclick="window.__cancelOrd('${p.symbol}','${p.orderId}','${p.planType}')">${L('撤计划单', 'Cancel')}</button></td>
      </tr>`);
    });
    $('orders-body').innerHTML = rows.length ? rows.join('') : `<tr><td colspan="6" class="empty-cell">${L('暂无活动限价挂单或条件单', 'No open orders or plan protections')}</td></tr>`;

    // Journal
    $('journal-body').innerHTML = (s.journal && s.journal.length)
      ? s.journal.map(j => `<tr>
          <td class="mono">${j.time_utc.replace('T', ' ').slice(0, 19)}</td>
          <td><b>${j.symbol}</b></td><td>${j.action}</td>
          <td class="${j.side === 'long' ? 'tag-long' : 'tag-short'}">${j.side} / ${j.mode}</td>
          <td class="mono">${j.qty}</td>
          <td class="mono">${fmtPx(j.entry_price)}</td>
          <td class="mono">${fmtPx(j.exit_price)}</td>
          <td class="mono ${j.pnl_usdt >= 0 ? 'text-green' : 'text-red'}">${fmtSign(j.pnl_usdt)}</td>
          <td>${j.reason} · ${j.dry_run ? L('模拟', 'Paper') : L('实盘', 'Live')} · <span class="mono">${j.plan_tag || planTag}</span></td>
        </tr>`).join('')
      : `<tr><td colspan="9" class="empty-cell">${L('暂无成交记录', 'No trade history yet')}</td></tr>`;

    // Logs
    const lvlFilter = $('log-level-filter').value;
    const filteredLogs = (s.logs || []).filter(l => lvlFilter === 'ALL' || l.level === lvlFilter);
    $('panel-logs').innerHTML = filteredLogs.map(l => {
      const cls = l.level === 'ERROR' ? 'text-red' : l.level === 'WARN' ? 'text-amber' : 'text-green';
      return `<div class="log-line">[${l.time_utc.slice(11, 19)}] <span class="${cls}">${l.level}</span> ${l.message}</div>`;
    }).join('');
  }

  function buildOrderPayload() {
    const type = $('td-type').value;
    const stopVal = parseFloat($('td-stop').value);
    const tpVal = parseFloat($('td-tp').value);
    const szVal = parseFloat($('td-sizing-val').value);
    return {
      symbol: $('td-symbol').value,
      side: deskSide,
      order_type: type,
      limit_price: type === 'limit' ? parseFloat($('td-limit-px').value) || null : null,
      sizing_mode: $('td-sizing-mode').value,
      sizing_value: isNaN(szVal) ? null : szVal,
      stop_loss: isNaN(stopVal) ? null : stopVal,
      take_profit: isNaN(tpVal) ? null : tpVal,
      auto_struct_stop: isNaN(stopVal) || stopVal <= 0,
      auto_manage: $('td-automanage').checked
    };
  }

  async function doPreview() {
    try {
      const p = await api('/api/trade/preview', 'POST', buildOrderPayload());
      $('td-preview-box').innerHTML = `
        <div><b>${p.symbol} ${p.side.toUpperCase()}</b> · ${L('预估入场', 'Est. Entry')} <b class="mono">${fmtPx(p.entry_price)}</b></div>
        <div>${L('下单手数', 'Qty')}: <b class="mono">${p.formatted_qty}</b> (${p.notional_usdt.toFixed(2)} USDT)</div>
        <div>${L('止损价', 'Stop')}: <b class="mono">${fmtPx(p.stop_loss)}</b> · ${L('潜在风险', 'Risk')}: <b class="mono">${p.risk_usdt.toFixed(2)} U (${p.risk_pct_of_equity}%)</b></div>
        <div>${L('组合占用', 'Exposure')}: <b class="mono">${p.current_total_mult.toFixed(2)}x -> ${p.after_total_mult.toFixed(2)}x</b> (${L('上限', 'Cap')} ${p.max_total_mult.toFixed(1)}x)</div>
        ${p.warning ? `<div class="text-amber">${p.warning}</div>` : ''}`;
    } catch (e) {
      $('td-preview-box').innerHTML = `<span class="text-red">${e.message}</span>`;
    }
  }

  // Expose action handlers
  window.__toggleSym = (sym, en) => api('/api/symbols/toggle', 'POST', { symbol: sym, enabled: en }).catch(e => toast(e.message, true));
  window.__pinSym = (sym, pinned) => api('/api/symbols/pin', 'POST', { symbol: sym, pinned }).then(() => toast(`${sym} ${pinned ? L('已钉住', 'pinned') : L('已切回自动轮换', 'unpinned')}`)).catch(e => toast(e.message, true));
  window.__clearCd = (sym) => api('/api/symbols/cooldown/clear', 'POST', { symbol: sym }).then(() => toast(`${sym} ${L('冷静期已清零', 'cooldown cleared')}`)).catch(e => toast(e.message, true));
  window.__removeSym = (sym) => api('/api/symbols/remove', 'POST', { symbol: sym }).then(() => toast(`${L('已移除', 'Removed')} ${sym}`)).catch(e => toast(e.message, true));
  window.__closePos = (sym, ratio) => api('/api/position/close', 'POST', { symbol: sym, ratio }).then(r => toast(r.message)).catch(e => toast(e.message, true));
  window.__moveBE = (sym) => api('/api/position/tpsl', 'POST', { symbol: sym, move_to_breakeven: true }).then(r => toast(r.message)).catch(e => toast(e.message, true));
  window.__reversePos = (sym) => api('/api/position/reverse', 'POST', { symbol: sym }).then(r => toast(r.message)).catch(e => toast(e.message, true));
  window.__toggleAuto = (sym, am) => api('/api/position/auto-manage', 'POST', { symbol: sym, auto_manage: am }).then(r => toast(r.message)).catch(e => toast(e.message, true));
  window.__cancelOrd = (sym, oid, pt) => api('/api/orders/cancel', 'POST', { symbol: sym, order_id: oid, plan_type: pt || null }).then(r => toast(r.message)).catch(e => toast(e.message, true));
  window.__resetBreaker = (rebaseline) => api('/api/risk/reset', 'POST', { rebaseline_peak: rebaseline }).then(r => toast(r.message)).catch(e => toast(e.message, true));

  window.__quickFill = (sym, side) => {
    $('td-symbol').value = sym;
    deskSide = side;
    $('td-side-long').className = `side-btn ${side === 'long' ? 'active-long' : ''}`;
    $('td-side-short').className = `side-btn ${side === 'short' ? 'active-short' : ''}`;
    $('btn-fill-atr').click();
  };

  window.__openTpsl = (sym, sl, tp) => {
    $('tpsl-title').textContent = L(`修改 ${sym} 止损止盈`, `Update ${sym} SL/TP`);
    $('tpsl-sym').value = sym;
    $('tpsl-sl').value = sl > 0 ? sl : '';
    $('tpsl-tp').value = tp > 0 ? tp : '';
    $('modal-tpsl').classList.remove('hidden');
  };

  // Wire UI Events
  if ($('btn-lang-toggle')) {
    $('btn-lang-toggle').onclick = () => {
      uiLang = uiLang === 'en' ? 'zh' : 'en';
      localStorage.setItem('aitrade_ui_lang', uiLang);
      applyLang();
    };
  }
  $('td-side-long').onclick = () => { deskSide = 'long'; $('td-side-long').className = 'side-btn active-long'; $('td-side-short').className = 'side-btn'; };
  $('td-side-short').onclick = () => { deskSide = 'short'; $('td-side-short').className = 'side-btn active-short'; $('td-side-long').className = 'side-btn'; };
  $('td-type').onchange = () => { $('td-limit-wrap').style.display = $('td-type').value === 'limit' ? '' : 'none'; };
  $('td-sizing-mode').onchange = updateSizingLabel;
  document.querySelectorAll('#td-chips .chip').forEach(ch => {
    ch.onclick = () => {
      $('td-sizing-mode').value = ch.dataset.mode;
      $('td-sizing-val').value = ch.dataset.val;
      updateSizingLabel();
    };
  });

  $('btn-fill-atr').onclick = () => {
    if (!snap) return;
    const item = snap.symbols.find(x => x.symbol === $('td-symbol').value);
    if (!item || !item.telemetry) return;
    const sug = deskSide === 'long' ? item.telemetry.suggested_long_sl : item.telemetry.suggested_short_sl;
    if (sug > 0) {
      $('td-stop').value = Number(sug.toPrecision(6));
      doPreview();
    } else {
      toast(L('行情预热中，提交时会自动按 2.5% 保底止损算', 'Warming up; default 2.5% floor stop applies on submit'), false);
    }
  };

  $('btn-preview').onclick = doPreview;
  $('btn-submit-order').onclick = async () => {
    try {
      const res = await api('/api/trade/open', 'POST', buildOrderPayload());
      toast(`${L('委托成功', 'Order placed')}: ${res.preview.symbol} ${res.preview.formatted_qty}`);
    } catch (e) { toast(e.message, true); }
  };

  $('btn-scan-leaders').onclick = async () => {
    try {
      const r = await api('/api/leaders/scan', 'POST', {});
      toast(r.message);
    } catch (e) { toast(e.message, true); }
  };

  $('btn-add-sym').onclick = async () => {
    const sym = $('input-add-sym').value.trim().toUpperCase();
    if (!sym) return;
    try {
      const r = await api('/api/symbols/add', 'POST', { symbol: sym });
      $('input-add-sym').value = '';
      toast(r.message);
    } catch (e) { toast(e.message, true); }
  };

  $('btn-mode-toggle').onclick = async () => {
    if (!snap) return;
    const next = snap.trading_mode === 'live' ? 'dry_run' : 'live';
    try {
      const r = await api('/api/mode', 'POST', { mode: next });
      toast(r.message);
    } catch (e) { toast(e.message, true); }
  };

  $('btn-kill-switch').onclick = async () => {
    if (!confirm(L('确认立即执行紧急全平并熔断暂停所有新开仓？', 'Close all positions immediately and halt all new entries?'))) return;
    try {
      const r = await api('/api/risk/kill-switch', 'POST', { close_all: true });
      toast(r.message);
    } catch (e) { toast(e.message, true); }
  };

  $('btn-rebaseline').onclick = () => {
    if (confirm(L('确认把当前账户净值设为新的回撤计算高水位？', 'Reset drawdown peak equity to current equity?'))) window.__resetBreaker(true);
  };

  $('btn-open-keys').onclick = () => {
    if (snap) $('key-pap').value = String(snap.pap_trading || 0);
    $('modal-keys').classList.remove('hidden');
  };

  $('btn-save-keys').onclick = async () => {
    try {
      const r = await api('/api/credentials', 'POST', {
        api_key: $('key-api').value,
        secret_key: $('key-secret').value,
        passphrase: $('key-pass').value,
        pap_trading: parseInt($('key-pap').value, 10) || 0,
        base_url: $('key-url').value,
        activate_live: true
      });
      $('modal-keys').classList.add('hidden');
      $('key-api').value = ''; $('key-secret').value = ''; $('key-pass').value = '';
      toast(r.message);
    } catch (e) { toast(e.message, true); }
  };

  $('btn-open-config').onclick = () => {
    if (!snap) return;
    const c = snap.config, st = c.strategy, lp = c.leader || {}, al = c.auto_leader || {};
    $('cfg-strat-type').value = c.strategy_type || 'leader_2h15m';
    $('cfg-auto-leader').checked = al.enabled !== false;
    $('cfg-top-n').value = al.top_n || 6;
    $('cfg-min-vol').value = al.min_volume_24h_usdt || 3000000;
    $('cfg-leader-atr').value = lp.stop_atr_mult || 3.5;
    $('cfg-leader-minsl').value = lp.min_stop_pct || 0.03;
    $('cfg-leader-maxsl').value = lp.max_stop_pct || 0.16;
    $('cfg-leader-be').value = lp.breakeven_r ?? 1.5;
    $('cfg-leader-trail').value = lp.trail_start_r ?? 3.0;
    $('cfg-tf').value = c.bar_interval;
    $('cfg-lev').value = c.leverage;
    $('cfg-tot-not').value = c.max_total_notional;
    $('cfg-sym-not').value = c.max_symbol_notional;
    $('cfg-max-pos').value = c.max_open_positions ?? 0;
    $('cfg-risk').value = c.risk_pct;
    $('cfg-dloss').value = c.daily_loss_pct;
    $('cfg-mdd').value = c.max_dd_pct;
    $('cfg-dryeq').value = c.dry_equity;
    $('cfg-mode').value = st.mode;
    $('cfg-trap-style').value = st.short_trap_style;
    $('cfg-bovol').value = st.bo_vol_mult;
    $('cfg-stopatr').value = st.stop_atr_mult;
    $('cfg-maxhold').value = st.max_hold_hours;
    $('cfg-cooldown').value = st.cooldown_hours;
    $('cfg-notrapl').checked = !!st.disable_trap_long;
    $('cfg-exstop').checked = !!c.exchange_stop_loss;
    $('modal-config').classList.remove('hidden');
  };

  $('btn-save-config').onclick = async () => {
    if (!snap) return;
    const patch = JSON.parse(JSON.stringify(snap.config));
    patch.strategy_type = $('cfg-strat-type').value;
    patch.auto_leader = patch.auto_leader || {};
    patch.auto_leader.enabled = $('cfg-auto-leader').checked;
    patch.auto_leader.top_n = parseInt($('cfg-top-n').value, 10) || 6;
    patch.auto_leader.min_volume_24h_usdt = parseFloat($('cfg-min-vol').value) || 3000000;
    patch.leader = patch.leader || {};
    patch.leader.stop_atr_mult = parseFloat($('cfg-leader-atr').value) || 3.5;
    patch.leader.min_stop_pct = parseFloat($('cfg-leader-minsl').value) || 0.03;
    patch.leader.max_stop_pct = parseFloat($('cfg-leader-maxsl').value) || 0.16;
    patch.leader.breakeven_r = parseFloat($('cfg-leader-be').value);
    patch.leader.trail_start_r = parseFloat($('cfg-leader-trail').value);
    patch.bar_interval = $('cfg-tf').value;
    patch.leverage = parseInt($('cfg-lev').value, 10);
    patch.max_total_notional = parseFloat($('cfg-tot-not').value);
    patch.max_symbol_notional = parseFloat($('cfg-sym-not').value);
    patch.max_open_positions = Math.max(0, parseInt($('cfg-max-pos').value, 10) || 0);
    patch.risk_pct = parseFloat($('cfg-risk').value);
    patch.daily_loss_pct = parseFloat($('cfg-dloss').value);
    patch.max_dd_pct = parseFloat($('cfg-mdd').value);
    patch.dry_equity = parseFloat($('cfg-dryeq').value);
    patch.exchange_stop_loss = $('cfg-exstop').checked;
    patch.strategy.mode = $('cfg-mode').value;
    patch.strategy.short_trap_style = $('cfg-trap-style').value;
    patch.strategy.bo_vol_mult = parseFloat($('cfg-bovol').value);
    patch.strategy.stop_atr_mult = parseFloat($('cfg-stopatr').value);
    patch.strategy.max_hold_hours = parseInt($('cfg-maxhold').value, 10);
    patch.strategy.cooldown_hours = parseInt($('cfg-cooldown').value, 10);
    patch.strategy.disable_trap_long = $('cfg-notrapl').checked;
    try {
      const r = await api('/api/config', 'POST', patch);
      $('modal-config').classList.add('hidden');
      toast(r.message);
    } catch (e) { toast(e.message, true); }
  };

  $('btn-save-tpsl').onclick = async () => {
    const sl = parseFloat($('tpsl-sl').value);
    const tp = parseFloat($('tpsl-tp').value);
    try {
      const r = await api('/api/position/tpsl', 'POST', {
        symbol: $('tpsl-sym').value,
        stop_loss: isNaN(sl) ? null : sl,
        take_profit: isNaN(tp) ? null : tp,
        move_to_breakeven: false
      });
      $('modal-tpsl').classList.add('hidden');
      toast(r.message);
    } catch (e) { toast(e.message, true); }
  };

  $('btn-auth-login').onclick = async () => {
    try {
      await api('/api/auth/login', 'POST', { token: $('auth-token-input').value });
      $('modal-auth').classList.add('hidden');
      connectStream();
      api('/api/status').then(render).catch(() => {});
    } catch (e) { toast(e.message, true); }
  };

  document.querySelectorAll('[data-close]').forEach(btn => {
    btn.onclick = () => $(btn.dataset.close).classList.add('hidden');
  });

  $('tab-journal').onclick = () => {
    activeTab = 'journal';
    $('tab-journal').classList.add('active'); $('tab-logs').classList.remove('active');
    $('panel-journal').classList.remove('hidden'); $('panel-logs').classList.add('hidden');
    $('log-filter-wrap').classList.add('hidden');
  };
  $('tab-logs').onclick = () => {
    activeTab = 'logs';
    $('tab-logs').classList.add('active'); $('tab-journal').classList.remove('active');
    $('panel-logs').classList.remove('hidden'); $('panel-journal').classList.add('hidden');
    $('log-filter-wrap').classList.remove('hidden');
  };
  $('log-level-filter').onchange = () => { if (snap) render(snap); };

  function connectStream() {
    if (sse) sse.close();
    sse = new EventSource('/api/stream');
    sse.addEventListener('snapshot', (ev) => {
      try { render(JSON.parse(ev.data)); } catch {}
    });
  }

  // Boot
  applyLang();
  api('/api/status').then(s => {
    render(s);
    connectStream();
  }).catch(() => {});
})();
