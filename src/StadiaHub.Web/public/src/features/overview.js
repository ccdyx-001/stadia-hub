import { icon } from '../core/icons.js';
import { subscribe, getState } from '../core/store.js';
import { api } from '../core/api.js';
import {
  subscribeTelemetry,
  getFrame,
  getTelemetryMetrics,
  getSourceSeries,
  getAgeSeries,
  getSession,
  getActiveButtons,
} from '../core/telemetry.js';
import { BUTTON_LABELS, describeConnection } from '../core/model.js';
import { sparklineMarkup, updateSparkline } from '../components/charts.js';
import { createControllerStage } from '../components/three-stage.js';
import { escapeHtml, formatNumber, formatSigned, round } from '../core/utils.js';

const TEMPLATE = `
<div class="page page-overview">
  <div class="overview-layout">
    <section class="panel hero-panel" aria-label="Stadia 手柄实时视图">
      <div class="hero-top">
        <div class="connection-badge tone-muted" id="ov-conn">
          <span class="conn-dot"></span>
          <span class="conn-copy"><strong id="ov-conn-label">等待手柄</strong><span id="ov-conn-code">NO SIGNAL</span></span>
        </div>
        <div class="hero-ident">
          <span>STADIA CONTROLLER</span>
          <i></i>
          <span class="dim">RETAIL UNIT</span>
        </div>
      </div>
      <div class="hero-stage" id="hero-stage">
        <div class="stage-aura"></div>
        <div class="stage-rings" aria-hidden="true"><i></i><i></i><i></i></div>
        <div class="stage-floor" aria-hidden="true"></div>
        <div class="stage-canvas" data-stage></div>
        <div class="stage-loading" data-stage-loading>
          <span class="loader-orbit"></span>
          <span>正在装载几何体</span>
        </div>
        <span class="stage-tag stage-tag-left">SCULTA <span>/</span> LIVE MESH</span>
        <span class="stage-tag stage-tag-right" data-stage-state>LIVE FEED</span>
        <div class="stage-tools">
          <button class="icon-btn stage-tool" data-stage-reset title="重置视角" aria-label="重置视角">${icon('rotate', 16, 1.7)}</button>
        </div>
        <div class="stage-hud">
          <div class="hud-item">
            <span class="hud-k">L / STICK</span>
            <strong class="hud-v mono" data-hud-left>+0.00 <i>·</i> +0.00</strong>
          </div>
          <div class="hud-divider"></div>
          <div class="hud-item">
            <span class="hud-k">R / STICK</span>
            <strong class="hud-v mono" data-hud-right>+0.00 <i>·</i> +0.00</strong>
          </div>
          <div class="hud-divider"></div>
          <div class="hud-item hud-item-trigger">
            <span class="hud-k">TRIGGERS</span>
            <div class="hud-trigger-row">
              <span class="mono" data-hud-lt>L 000</span>
              <span class="hud-trigger-track"><i data-hud-lt-bar></i></span>
              <span class="mono" data-hud-rt>R 000</span>
              <span class="hud-trigger-track"><i data-hud-rt-bar></i></span>
            </div>
          </div>
        </div>
        <div class="stage-hint"><span class="hint-mouse"></span>拖动旋转 <span>·</span> 滚轮缩放</div>
      </div>
      <div class="hero-footer">
        <div class="hero-action-copy">
          <span class="eyebrow">CONTROL SURFACE</span>
          <strong id="hero-action-title">让无线自由与代理共存</strong>
        </div>
        <div class="hero-actions">
          <button class="btn btn-ghost" data-goto="lab">${icon('lab', 16)} 打开输入实验室</button>
          <button class="btn btn-primary" data-goto="link" id="hero-primary">${icon('link', 16)} <span>进入连接中心</span>${icon('arrowRight', 15)}</button>
        </div>
      </div>
    </section>

    <aside class="overview-side">
      <section class="panel guard-panel" id="ov-guard">
        <div class="panel-kicker"><span>COEXISTENCE GUARD</span><span class="badge" id="ov-guard-badge">检测中</span></div>
        <div class="guard-main">
          <div class="guard-radar"><i></i><i></i><span>${icon('shield', 23, 1.7)}</span></div>
          <div class="guard-copy">
            <h3 id="ov-guard-title">代理共存保护</h3>
            <p id="ov-guard-desc">正在读取本机代理与网络状态…</p>
          </div>
        </div>
        <div class="guard-matrix">
          <div class="guard-cell">
            <span class="guard-k">SYSTEM PROXY</span>
            <b id="ov-guard-system" class="mono">—</b>
          </div>
          <div class="guard-cell">
            <span class="guard-k">TUN / HOTSPOT</span>
            <b id="ov-guard-tun" class="mono">—</b>
          </div>
        </div>
        <button class="text-link" data-goto="link">查看共存策略 ${icon('arrowUpRight', 14)}</button>
      </section>

      <section class="panel ready-panel">
        <div class="ready-head">
          <div>
            <div class="panel-kicker"><span>LINK READINESS</span></div>
            <h3>链路就绪度</h3>
          </div>
          <div class="ready-count"><strong id="ov-ready-count">0</strong><span>/ 4</span></div>
        </div>
        <div class="ready-list" id="ov-ready-list"></div>
      </section>

      <section class="panel battery-panel">
        <div class="panel-kicker"><span>POWER CELL</span><span class="micro-label" id="ov-battery-source">NO FEED</span></div>
        <div class="battery-main">
          <div class="battery-value-wrap"><span class="battery-value" id="ov-battery-value">—</span><span class="battery-unit">%</span></div>
          <span class="battery-glyph">${icon('battery', 34, 1.3)}</span>
        </div>
        <div class="battery-bars" id="ov-battery-bars"></div>
        <p class="battery-note" id="ov-battery-note">连接手柄后读取电量与充电状态</p>
      </section>
    </aside>
  </div>

  <div class="kpi-grid" aria-label="实时遥测">
    <article class="panel kpi-card" id="ov-rate-card" title="USB 有线时显示 wired_bridge 实测的硬件 Raw HID 回报率；无线/无实时 HID 统计时显示 Hub 的 XInput 采样率（上限 250Hz，不是硬件回报率）。">
      <div class="kpi-head"><span class="panel-kicker"><span id="ov-rate-kicker">HUB XINPUT SAMPLE RATE · AVG</span></span><span class="kpi-tag" id="ov-rate-target">AVG · 设置 250 Hz</span></div>
      <div class="kpi-body">
        <div class="kpi-value-wrap"><span class="kpi-value" id="ov-rate-value">—</span><span class="kpi-unit">Hz</span></div>
        <div class="kpi-chart" id="ov-rate-chart">${sparklineMarkup([], { width: 138, height: 42, color: 'var(--cyan)' })}</div>
      </div>
      <div class="kpi-foot"><span id="ov-rate-sub">等待遥测信号</span><span class="mono" id="ov-rate-jitter">JITTER —</span></div>
    </article>
    <article class="panel kpi-card" title="采样时间戳 → 浏览器收到帧的 Date.now() 之差（同一台机，单向观测）；不含手柄/驱动与游戏渲染延迟。">
      <div class="kpi-head"><span class="panel-kicker"><span>PIPELINE LATENCY</span></span><span class="kpi-tag">HUB OBSERVED</span></div>
      <div class="kpi-body">
        <div class="kpi-value-wrap"><span class="kpi-value" id="ov-latency-value">—</span><span class="kpi-unit">ms</span></div>
        <div class="kpi-chart" id="ov-latency-chart">${sparklineMarkup([], { width: 138, height: 42, color: 'var(--violet)' })}</div>
      </div>
      <div class="kpi-foot"><span id="ov-latency-sub">采样时间戳 → 本机界面（单向）</span><span class="mono" id="ov-latency-p95">P95 —</span></div>
    </article>
    <article class="panel kpi-card">
      <div class="kpi-head"><span class="panel-kicker"><span>ACTIVE INPUTS</span></span><span class="kpi-tag" id="ov-input-tag">0 / 17</span></div>
      <div class="kpi-body kpi-body-buttons">
        <div class="button-cluster" id="ov-button-cluster" aria-hidden="true">
          ${['a', 'b', 'x', 'y', 'lb', 'rb', 'up', 'down', 'left', 'right'].map((id) => `<span class="mini-btn" data-mini-btn="${id}">${id.toUpperCase()}</span>`).join('')}
        </div>
      </div>
      <div class="kpi-foot"><span id="ov-input-sub">等待按键事件</span><span class="mono">DIGITAL</span></div>
    </article>
    <article class="panel kpi-card">
      <div class="kpi-head"><span class="panel-kicker"><span>STICK VECTOR</span></span><span class="kpi-tag">ANALOG</span></div>
      <div class="kpi-body">
        <div class="kpi-value-wrap"><span class="kpi-value" id="ov-stick-value">—</span><span class="kpi-unit">R</span></div>
        <div class="vector-orbit" aria-hidden="true"><i class="vector-dot" id="ov-vector-dot"></i><span></span></div>
      </div>
      <div class="kpi-foot"><span id="ov-stick-sub">左摇杆合成矢量</span><span class="mono" id="ov-stick-peak">PEAK —</span></div>
    </article>
  </div>

  <div class="kpi-hw-line" id="ov-hw-line">
    <span class="kpi-hw-label">硬件 Raw HID 回报率（USB 有线）</span>
    <span class="kpi-hw-text" id="ov-hw-text">读取上次独占实测…</span>
    <button type="button" class="kpi-hw-link" data-goto="lab">去输入实验室实测 →</button>
  </div>

  <p class="kpi-provenance" id="ov-kpi-provenance">实测口径：本卡片是 Hub 对 XInput 虚拟手柄的采样率，最高 250Hz，不是手柄硬件回报率；硬件 Raw HID 约 980Hz，见上方独占实测（测量时虚拟手柄会暂停数秒）。</p>

  <div class="overview-lower">
    <section class="panel activity-panel">
      <div class="section-head">
        <div><div class="panel-kicker"><span>INPUT EVENT TAPE</span></div><h3>最近输入事件</h3></div>
        <span class="live-label" id="ov-event-live"><i></i> <span>LIVE</span></span>
      </div>
      <div class="event-tape" id="ov-event-list"></div>
    </section>
    <section class="panel workflow-panel">
      <div class="section-head">
        <div><div class="panel-kicker"><span>SHORTCUTS</span></div><h3>出发航线</h3></div>
        <span class="micro-label">3 STEPS</span>
      </div>
      <div class="workflow-list">
        <button class="workflow-row" data-goto="link">
          <span class="workflow-index mono">01</span>
          <span class="workflow-copy"><strong>安全接入无线链路</strong><span>共存保护 · 5GHz 热点 · BLE 配网</span></span>
          ${icon('arrowUpRight', 16)}
        </button>
        <button class="workflow-row" data-goto="lab">
          <span class="workflow-index mono">02</span>
          <span class="workflow-copy"><strong>逐键体检与摇杆标定</strong><span>17 键 · 双摇杆 · 线性扳机 · 回报周期</span></span>
          ${icon('arrowUpRight', 16)}
        </button>
        <button class="workflow-row" data-goto="firmware">
          <span class="workflow-index mono">03</span>
          <span class="workflow-copy"><strong>固件工坊与开箱向导</strong><span>校验 · 解锁 · 刷写 · 恢复</span></span>
          ${icon('arrowUpRight', 16)}
        </button>
      </div>
    </section>
  </div>
</div>`;

function readyItems(status, frame) {
  const receiver = status.link?.receiver || {};
  const hotspot = status.link?.hotspot || {};
  const proxy = status.proxy || {};
  const controllerOnline = frame.connected || status.controller?.connected;
  const hotspotOn = String(hotspot.state).toLowerCase() === 'on';
  const receiverOn = Boolean(receiver.running && receiver.healthy);
  const proxyOk = Boolean(proxy.endpointReachable && proxy.systemProxyEnabled && !proxy.tunEnabled);
  return [
    {
      id: 'controller',
      icon: 'gamepad',
      label: '控制器',
      detail: controllerOnline ? (frame.demo || status.demo ? '演示信号' : status.link?.mode === 'wireless' ? '无线在线' : '有线在线') : '等待连接',
      state: controllerOnline ? (frame.demo || status.demo ? 'warn' : 'good') : 'idle',
    },
    {
      id: 'receiver',
      icon: 'radio',
      label: '接收端',
      detail: receiverOn ? 'stadiacast 在线' : receiver.running ? '正在探测…' : receiver.installed ? '待机' : '未安装',
      state: receiverOn ? 'good' : receiver.running ? 'warn' : 'idle',
    },
    {
      id: 'hotspot',
      icon: 'wifi',
      label: '5GHz 热点',
      detail: hotspotOn ? `${hotspot.ssid || '热点'} · ${hotspot.clientCount ?? 0} 设备` : hotspot.supported === false ? '硬件不支持' : '未开启',
      state: hotspotOn ? 'good' : 'idle',
    },
    {
      id: 'proxy',
      icon: proxyOk ? 'shield' : 'shieldOff',
      label: '代理共存',
      detail: proxyOk ? `系统代理 :${proxy.mixedPort || 7897}` : proxy.tunEnabled ? 'TUN 需隔离' : proxy.detected ? '需检查' : '未检测',
      state: proxyOk ? 'good' : proxy.endpointReachable ? 'warn' : 'idle',
    },
  ];
}

function renderReadiness(status, frame) {
  const items = readyItems(status, frame);
  const count = items.filter((i) => i.state === 'good').length;
  const list = document.getElementById('ov-ready-list');
  if (list) {
    list.innerHTML = items
      .map(
        (item) => `
        <div class="ready-row ready-${item.id}">
          <span class="ready-icon">${icon(item.icon, 16, 1.7)}</span>
          <span class="ready-copy"><strong>${item.label}</strong><span>${escapeHtml(item.detail)}</span></span>
          <span class="status-dot tone-${item.state}"></span>
        </div>`
      )
      .join('');
  }
  const counter = document.getElementById('ov-ready-count');
  if (counter) counter.textContent = String(count);
}

function renderGuard(status) {
  const proxy = status.proxy || {};
  const guard = proxy.guard || {};
  const ok = Boolean(proxy.endpointReachable && proxy.systemProxyEnabled && !proxy.tunEnabled);
  const card = document.getElementById('ov-guard');
  if (!card) return;
  card.classList.toggle('is-ok', ok);
  card.classList.toggle('is-warn', !ok && Boolean(proxy.detected));
  const badge = document.getElementById('ov-guard-badge');
  if (badge) {
    badge.textContent = ok ? '已保护' : proxy.tunEnabled ? '需隔离' : proxy.detected ? '待确认' : '未检测';
    badge.className = `badge ${ok ? 'badge-good' : proxy.detected ? 'badge-warn' : ''}`;
  }
  const title = document.getElementById('ov-guard-title');
  const desc = document.getElementById('ov-guard-desc');
  if (title) title.textContent = ok ? '代理共存保护中' : proxy.tunEnabled ? 'TUN 需要隔离' : '代理共存保护';
  if (desc) {
    desc.textContent = ok
      ? `${proxy.product || '本地代理'} 正在使用系统代理 :${proxy.mixedPort || 7897}；TUN 已隔离，无线链路不会阻断代理。`
      : proxy.tunEnabled
        ? '检测到 TUN 与热点叠加风险。进入无线模式前，连接中心会暂停 TUN 并切换到系统代理。'
        : proxy.detected
          ? '已检测到代理软件，但系统代理或 7897 端口尚不可用，请先到连接中心检查。'
          : '未检测到 Clash Verge 等本地代理。你仍可单独使用无线手柄。';
  }
  const sys = document.getElementById('ov-guard-system');
  const tun = document.getElementById('ov-guard-tun');
  if (sys) {
    sys.textContent = proxy.systemProxyEnabled ? `ON :${proxy.mixedPort || 7897}` : 'OFF';
    sys.className = `mono ${proxy.systemProxyEnabled ? 'text-good' : 'text-dim'}`;
  }
  if (tun) {
    const hot = String(status.link?.hotspot?.state || '').toLowerCase() === 'on';
    tun.textContent = `${proxy.tunEnabled ? 'TUN ON' : 'TUN OFF'} · ${hot ? 'HOTSPOT ON' : 'HOTSPOT OFF'}`;
    tun.className = `mono ${proxy.tunEnabled ? 'text-warn' : 'text-good'}`;
  }
}

function renderBattery(status) {
  const { batteryPercent, charging } = status.controller || {};
  const val = document.getElementById('ov-battery-value');
  const bars = document.getElementById('ov-battery-bars');
  const note = document.getElementById('ov-battery-note');
  const source = document.getElementById('ov-battery-source');
  const known = Number.isFinite(Number(batteryPercent)) && batteryPercent !== null;
  const wireless = String(status.link?.mode || '').toLowerCase() === 'wireless';
  if (val) val.textContent = known ? String(Math.round(Number(batteryPercent))) : '—';
  if (bars) {
    const lit = known ? Math.round((Number(batteryPercent) / 100) * 12) : 0;
    bars.innerHTML = Array.from({ length: 12 }, (_, i) => `<i class="${i < lit ? (lit <= 3 ? 'is-low' : 'is-lit') : ''}"></i>`).join('');
  }
  if (note) note.textContent = known
    ? (charging ? '正在充电 · USB 供电中' : wireless ? '无线会话 · 电量来自接收端' : '电量来自手柄 HID 状态')
    : (wireless ? '等待无线会话电量…' : '连接 USB 后读取 HID 电量');
  if (source) source.textContent = known ? (charging ? 'CHARGING' : wireless ? 'WIRELESS LINK' : 'HID BATTERY') : 'NO FEED';
}

function renderEventList() {
  const list = document.getElementById('ov-event-list');
  if (!list) return;
  const live = Boolean(getFrame().connected);
  const liveLabel = document.getElementById('ov-event-live');
  if (liveLabel) {
    liveLabel.classList.toggle('is-offline', !live);
    const text = liveLabel.querySelector('span');
    if (text) text.textContent = live ? 'LIVE' : 'NO SIGNAL';
  }
  const events = getSession().events.slice(0, 5);
  if (!live || !events.length) {
    list.innerHTML = live
      ? `<div class="event-empty"><span class="event-empty-orb"></span><span>等待输入事件… 按下任意按键，事件会出现在这里</span></div>`
      : `<div class="event-empty"><span class="event-empty-orb"></span><span>手柄未连接 · 无实时输入事件（旧会话数据已清空）</span></div>`;
    return;
  }
  list.innerHTML = events
    .map((event) => {
      const label = BUTTON_LABELS[event.button] || event.button.toUpperCase();
      const isDown = event.kind === 'press';
      const time = new Date(event.at).toLocaleTimeString('zh-CN', { hour12: false });
      return `<div class="event-row ${isDown ? 'is-down' : 'is-up'}">
        <span class="event-time mono">${time}</span>
        <span class="event-dot"></span>
        <span class="event-name">${escapeHtml(label)}</span>
        <span class="event-kind">${isDown ? 'PRESS' : 'RELEASE'}</span>
      </div>`;
    })
    .join('');
}

let wiredHidRate = null;
const hidRateHistory = [];

function updateKpis(frame) {
  const metrics = getTelemetryMetrics();
  const rateCard = document.getElementById('ov-rate-card');
  const rateKicker = document.getElementById('ov-rate-kicker');
  const rateEl = document.getElementById('ov-rate-value');
  const rateSub = document.getElementById('ov-rate-sub');
  const jitterEl = document.getElementById('ov-rate-jitter');
  const rateTarget = document.getElementById('ov-rate-target');
  const provenance = document.getElementById('ov-kpi-provenance');
  const rateSvg = document.querySelector('#ov-rate-chart svg');
  const rateMetric = metrics.source.count > 2 ? metrics.source : metrics.arrival;
  const active = frame.connected && rateMetric.count > 2;
  const targetHz = getState().settings?.telemetryRateHz;
  const hid = wiredHidRate;
  if (hid) {
    if (rateCard) rateCard.title = '实时 Raw HID 回报率：wired_bridge.py 当前实际接收到的 USB 原始 HID 报告窗口计数（bridge 实收，受 Python 循环与系统调度影响）。这不是 Hub 的 XInput 采样率；控制器原始独占直读约 979.5Hz（输入实验室可复核）。';
    if (rateKicker) rateKicker.textContent = 'RAW HID · REPORT RATE';
    if (rateTarget) rateTarget.textContent = 'LIVE';
    if (rateEl) rateEl.textContent = formatNumber(hid.observedHz, 1);
    if (rateSub) rateSub.textContent = `原始 HID 窗口 ${hid.windowReports ?? '—'} 份 / ${formatNumber((hid.windowMs || 0) / 1000, 2)} s`;
    if (jitterEl) jitterEl.textContent = `中位 ${formatNumber(hid.medianMs, 3)} ms · P95 ${formatNumber(hid.p95Ms, 3)} ms`;
    if (provenance) {
      const hubRateText = active && rateMetric.rate ? `${formatNumber(rateMetric.rate, 1)} Hz` : '—';
      provenance.textContent = `实测口径：主数字来自 wired_bridge.py 对 USB 原始 HID 报告的实时窗口计数（${hid.windowReports} 份 / ${formatNumber((hid.windowMs || 0) / 1000, 2)} s → ${formatNumber(hid.observedHz, 1)} Hz；中位 ${formatNumber(hid.medianMs, 3)} ms，P95 ${formatNumber(hid.p95Ms, 3)} ms，范围 ${formatNumber(hid.minMs, 3)}–${formatNumber(hid.maxMs, 3)} ms）。这是 wired_bridge 当前实际收到的 Raw HID 回报率（bridge 实收，会随循环/系统负载变化），不是 XInput 采样率；控制器原始独占直读实测约 979.5Hz（输入实验室可复核）。Hub 的 XInput 遥测采样率 ${hubRateText}（设置 ${targetHz ?? '—'}Hz，上限 250Hz，仅用于画面/3D 更新）；PIPELINE LATENCY = 采样时间戳 → 页面收到（单向）。`;
    }
    const vals = hidRateHistory.length ? hidRateHistory : [Number(hid.observedHz)];
    const lo = Math.min(...vals);
    const hi = Math.max(...vals);
    const pad = Math.max(2, (hi - lo) * 0.25);
    updateSparkline(rateSvg, vals.slice(-90), { width: 138, height: 42, domain: { min: Math.max(0, lo - pad), max: hi + pad } });
  } else {
    if (rateCard) rateCard.title = '这是 Hub 对 XInput 虚拟手柄的采样率（上限 250Hz），不是 USB 手柄的硬件回报率。平均采样率 = 窗口内间隔数 ÷ 时间跨度；中位周期与抖动另列；滚动窗口上限 420 间隔。连接 USB 有线后主数字会自动切换为 wired_bridge 实时 Raw HID 回报率。';
    if (rateKicker) rateKicker.textContent = 'HUB XINPUT SAMPLE RATE · AVG';
    if (rateTarget) rateTarget.textContent = 'AVG · 上限 250 Hz';
    if (rateEl) rateEl.textContent = active && rateMetric.rate ? formatNumber(rateMetric.rate, 1) : '—';
    if (rateSub) rateSub.textContent = active
      ? `滚动窗口 ${rateMetric.count} 间隔 · 会话 ${getSession().samples} 帧`
      : frame.connected ? '正在校准周期…' : '等待遥测信号';
    if (jitterEl) jitterEl.textContent = active
      ? `中位 ${formatNumber(rateMetric.median, 1)} ms · JITTER ${formatNumber(rateMetric.jitter, 2)} ms`
      : 'JITTER —';
    if (provenance) {
      provenance.textContent = active
        ? `当前无实时 Raw HID 统计（USB 未连接或 wired_bridge 未运行）→ 主数字为 Hub 的 XInput 采样率：${rateMetric.count} 个时间间隔 ÷ ${formatNumber(rateMetric.windowMs / 1000, 2)} s（中位 ${formatNumber(rateMetric.median, 1)} ms，σ ${formatNumber(rateMetric.jitter, 2)} ms；上限 250Hz），不是手柄硬件回报率。连接 USB 有线后主数字自动切换为 wired_bridge 实测的 Raw HID 回报率（约 1000Hz）。延迟 = 采样时间戳 → 本页面收到（单向）。当前来源：${frame.source}${frame.demo ? '（DEMO 演示信号）' : '（真实输入）'}。`
        : '当前无实时 Raw HID 统计；卡片显示 Hub 对 XInput 的采样率（上限 250Hz），不是手柄硬件回报率。连接 USB 有线后主数字自动切换为 wired_bridge 实测的 Raw HID 回报率（约 1000Hz）。硬件独占实测值见下方；当前无实时样本，旧会话数据已清空。';
    }
    updateSparkline(rateSvg, getSourceSeries().slice(-90), { width: 138, height: 42, domain: active ? { min: 0, max: Math.max(8, rateMetric.p95 ?? 8) } : { min: 0, max: 8 } });
  }

  const latencyEl = document.getElementById('ov-latency-value');
  const latencySub = document.getElementById('ov-latency-sub');
  const latencyP95 = document.getElementById('ov-latency-p95');
  const latencySvg = document.querySelector('#ov-latency-chart svg');
  const latencyKnown = frame.connected && metrics.age.mean != null;
  if (latencyEl) latencyEl.textContent = latencyKnown ? formatNumber(metrics.age.mean, 1) : '—';
  if (latencySub) latencySub.textContent = '采样时间戳 → 本机界面（单向）';
  if (latencyP95) latencyP95.textContent = latencyKnown && metrics.age.p95 != null ? `P95 ${formatNumber(metrics.age.p95, 1)} ms` : 'P95 —';
  updateSparkline(latencySvg, getAgeSeries().slice(-90), { width: 138, height: 42, domain: { min: 0, max: 40 } });

  const activeButtons = getActiveButtons(frame);
  const inputTag = document.getElementById('ov-input-tag');
  const inputSub = document.getElementById('ov-input-sub');
  if (inputTag) inputTag.textContent = `${activeButtons.length} / 17`;
  if (inputSub) inputSub.textContent = activeButtons.length ? activeButtons.map((id) => BUTTON_LABELS[id]).join(' + ') : frame.connected ? '等待按键事件' : '等待手柄连接';
  for (const node of document.querySelectorAll('[data-mini-btn]')) {
    node.classList.toggle('is-on', Boolean(frame.buttons[node.dataset.miniBtn]));
  }

  const leftR = Math.hypot(frame.axes.leftX, frame.axes.leftY);
  const rightR = Math.hypot(frame.axes.rightX, frame.axes.rightY);
  const stickEl = document.getElementById('ov-stick-value');
  const stickSub = document.getElementById('ov-stick-sub');
  const stickPeak = document.getElementById('ov-stick-peak');
  const dot = document.getElementById('ov-vector-dot');
  if (stickEl) stickEl.textContent = frame.connected ? leftR.toFixed(2) : '—';
  if (stickSub) stickSub.textContent = frame.connected ? `左摇杆合成矢量 · R ${round(rightR, 2)}` : '左摇杆合成矢量';
  if (stickPeak) stickPeak.textContent = frame.connected ? `L ${getSession().leftMaxRadius.toFixed(2)} · R ${getSession().rightMaxRadius.toFixed(2)}` : 'PEAK —';
  if (dot) {
    const x = 50 + Math.max(-1, Math.min(1, frame.axes.leftX)) * 26;
    const y = 50 - Math.max(-1, Math.min(1, frame.axes.leftY)) * 26;
    dot.style.left = `${x}%`;
    dot.style.top = `${y}%`;
    dot.classList.toggle('is-on', frame.connected);
  }
}

function updateHud(frame) {
  const set = (sel, text) => {
    const node = document.querySelector(sel);
    if (node) node.textContent = text;
  };
  set('[data-hud-left]', `${formatSigned(frame.axes.leftX)} · ${formatSigned(frame.axes.leftY)}`);
  set('[data-hud-right]', `${formatSigned(frame.axes.rightX)} · ${formatSigned(frame.axes.rightY)}`);
  set('[data-hud-lt]', `L ${String(frame.triggers.left).padStart(3, '0')}`);
  set('[data-hud-rt]', `R ${String(frame.triggers.right).padStart(3, '0')}`);
  const ltBar = document.querySelector('[data-hud-lt-bar]');
  const rtBar = document.querySelector('[data-hud-rt-bar]');
  if (ltBar) ltBar.style.width = `${(frame.triggers.left / 255) * 100}%`;
  if (rtBar) rtBar.style.width = `${(frame.triggers.right / 255) * 100}%`;
}

export function mountOverview(root, ctx) {
  root.innerHTML = TEMPLATE;
  let disposed = false;
  let stage = null;
  let lastDom = 0;
  let lastStatus = null;
  const unsubs = [];
  const rAF = { id: 0 };

  const stageHost = root.querySelector('[data-stage]');
  const stageLoading = root.querySelector('[data-stage-loading]');
  const stageStatus = root.querySelector('[data-stage-state]');
  let stagePromise = createControllerStage(stageHost, {
    modelUrl: '/models/stadia-controller.glb',
    accent: '#5cecff',
  })
    .then((instance) => {
      if (disposed) {
        instance.dispose();
        return null;
      }
      stage = instance;
      stageLoading?.classList.add('is-hidden');
      stage.setInput(getFrame());
      return instance;
    })
    .catch((error) => {
      console.error('[overview] 3D stage failed', error);
      stageLoading?.classList.add('is-error');
      if (stageLoading) stageLoading.innerHTML = `<span>3D 场景未能加载</span><small>${escapeHtml(error?.message || 'WebGL 不可用')}</small>`;
      if (stageStatus) stageStatus.textContent = 'STAGE OFFLINE';
      return null;
    });

  let rawHidLatest = null;
  let rawHidLoaded = false;

  function renderRawHidRate() {
    const el = document.getElementById('ov-hw-text');
    if (!el) return;
    if (wiredHidRate?.observedHz != null) {
      const at = wiredHidRate.updatedAt
        ? new Date(wiredHidRate.updatedAt).toLocaleTimeString('zh-CN', { hour12: false })
        : '';
      const exclusive = rawHidLatest?.ok ? ` · 独占直读 ${formatNumber(rawHidLatest.observedHz, 1)} Hz` : '';
      el.innerHTML = `实时 <b>${formatNumber(wiredHidRate.observedHz, 1)} Hz</b>（bridge 实收） · 中位 ${formatNumber(wiredHidRate.medianMs, 3)} ms · P95 ${formatNumber(wiredHidRate.p95Ms, 3)} ms · 窗口 ${wiredHidRate.windowReports ?? '—'} 份 / ${formatNumber((wiredHidRate.windowMs || 0) / 1000, 2)} s · ${escapeHtml(at)}${exclusive}`;
    } else if (rawHidLatest?.ok) {
      const at = rawHidLatest.measuredAt
        ? new Date(rawHidLatest.measuredAt).toLocaleString('zh-CN', { month: '2-digit', day: '2-digit', hour: '2-digit', minute: '2-digit', hour12: false })
        : '';
      el.innerHTML = `上次独占实测 <b>${formatNumber(rawHidLatest.observedHz, 1)} Hz</b> · 中位 ${formatNumber(rawHidLatest.medianMs, 3)} ms · P95 ${formatNumber(rawHidLatest.p95Ms, 3)} ms · ${escapeHtml(at)}（${formatNumber(rawHidLatest.reports)} 份 / ${formatNumber(rawHidLatest.durationS, 2)} s）`;
    } else if (!rawHidLoaded) {
      el.textContent = '读取上次独占实测…';
    } else {
      el.textContent = '尚未实测：连接 USB 后到输入实验室点「实测 Raw HID 4 秒」（会暂停虚拟手柄约 5 秒）。';
    }
  }

  async function loadRawHidRate() {
    try {
      const result = await api.rawHidLatest();
      rawHidLatest = result?.latest || null;
    } catch {
      rawHidLatest = null;
    }
    rawHidLoaded = true;
    if (!disposed) renderRawHidRate();
  }

  function refreshStatus(state) {
    if (disposed) return;
    lastStatus = state.status;
    const hid = state.status?.link?.wiredBridge?.hidRate;
    wiredHidRate = hid?.live ? hid : null;
    if (wiredHidRate?.observedHz != null) {
      hidRateHistory.push(Number(wiredHidRate.observedHz));
      if (hidRateHistory.length > 90) hidRateHistory.shift();
    }
    renderRawHidRate();
    const frame = getFrame();
    if (stageStatus) {
      stageStatus.textContent = frame.connected ? (frame.demo || state.status.demo ? 'DEMO FEED' : 'LIVE FEED') : 'NO SIGNAL';
      stageStatus.classList.toggle('is-offline', !frame.connected);
    }
    const conn = describeConnection(state.status, frame);
    const badge = document.getElementById('ov-conn');
    if (badge) {
      badge.className = `connection-badge tone-${conn.tone}`;
      badge.querySelector('.conn-dot')?.classList.add('pulse');
    }
    const connLabel = document.getElementById('ov-conn-label');
    const connCode = document.getElementById('ov-conn-code');
    if (connLabel) connLabel.textContent = conn.label;
    if (connCode) connCode.textContent = conn.code;
    renderGuard(state.status);
    renderReadiness(state.status, frame);
    renderBattery(state.status);
    const battery = state.status.controller?.batteryPercent;
    const heroTitle = document.getElementById('hero-action-title');
    if (heroTitle) {
      heroTitle.textContent = conn.tone === 'amber'
        ? '正在预览演示信号'
        : conn.tone === 'green'
          ? '手柄已上线，开始全面体检'
          : '让无线自由与代理共存';
    }
    const primary = document.getElementById('hero-primary');
    if (primary) {
      const label = primary.querySelector('span');
      if (label) label.textContent = conn.tone === 'green' ? '在线状态与链路' : '进入连接中心';
    }
  }

  unsubs.push(subscribe((state) => refreshStatus(state)));
  // frame-level updates: 3D gets every sample, DOM is intentionally lighter.
  unsubs.push(
    subscribeTelemetry((frame) => {
      if (disposed) return;
      stage?.setInput(frame);
      if (stageStatus) {
        stageStatus.textContent = frame.connected ? (frame.demo ? 'DEMO FEED' : 'LIVE FEED') : 'NO SIGNAL';
        stageStatus.classList.toggle('is-offline', !frame.connected);
      }
      const now = performance.now();
      if (now - lastDom >= 62) {
        lastDom = now;
        updateHud(frame);
        updateKpis(frame);
        renderEventList();
        // connection badge depends on frame too
        const conn = describeConnection(lastStatus || getState().status, frame);
        const badge = document.getElementById('ov-conn');
        if (badge) {
          badge.className = `connection-badge tone-${conn.tone}`;
          const label = document.getElementById('ov-conn-label');
          const code = document.getElementById('ov-conn-code');
          if (label) label.textContent = conn.label;
          if (code) code.textContent = conn.code;
        }
      }
    })
  );

  const go = (event) => {
    const target = event.target.closest('[data-goto]');
    if (target) ctx.navigate(target.dataset.goto);
    const reset = event.target.closest('[data-stage-reset]');
    if (reset) stage?.resetView();
  };
  root.addEventListener('click', go);
  unsubs.push(() => root.removeEventListener('click', go));

  refreshStatus(getState());
  updateHud(getFrame());
  updateKpis(getFrame());
  renderEventList();
  renderRawHidRate();
  loadRawHidRate();

  return {
    cleanup() {
      disposed = true;
      for (const unsub of unsubs) {
        try {
          unsub();
        } catch {
          /* noop */
        }
      }
      cancelAnimationFrame(rAF.id);
      stage?.dispose();
      stage = null;
      stagePromise = null;
    },
  };
}
