import { icon } from '../core/icons.js';
import { api } from '../core/api.js';
import { subscribe, getState, setUi, toast, pushCommandLog } from '../core/store.js';
import {
  subscribeTelemetry,
  getFrame,
  getHistory,
  getSession,
  getTelemetryMetrics,
  getArrivalSeries,
  getSourceSeries,
  getAgeSeries,
  resetLabSession,
  buildReport,
  getActiveButtons,
  recordRawButtonObservations,
} from '../core/telemetry.js';
import { BUTTON_IDS, BUTTON_LABELS, describeConnection } from '../core/model.js';
import { sparklineMarkup, updateSparkline } from '../components/charts.js';
import { escapeHtml, formatDuration, formatNumber, round } from '../core/utils.js';

const TABS = [
  { id: 'buttons', label: '按键矩阵', icon: 'crosshair' },
  { id: 'analog', label: '摇杆与扳机', icon: 'activity' },
  { id: 'rate', label: '回报率与响应', icon: 'gauge' },
  { id: 'report', label: '测试报告', icon: 'terminal' },
];

const FACE_KEYS = ['y', 'x', 'b', 'a'];
const DPAD_KEYS = ['up', 'left', 'down', 'right'];
const SYSTEM_KEYS = ['back', 'guide', 'start', 'capture', 'assistant'];
const SHOULDER_KEYS = ['lb', 'rb', 'ls', 'rs'];
const ALL_LAB_KEYS = ['a', 'b', 'x', 'y', 'up', 'down', 'left', 'right', 'lb', 'rb', 'back', 'start', 'ls', 'rs', 'guide', 'capture', 'assistant'];
let rawHidLatest = null;
let rawHidBusy = false;
let rawButtonResult = null;
let rawButtonBusy = false;

function keyButton(id, extraClass = '') {
  const label = BUTTON_LABELS[id] || id;
  return `<button class="pad-key pad-key-${id} ${extraClass}" data-pad-button="${id}" type="button" aria-label="${escapeHtml(label)} 测试指示">
    <span class="pad-key-cap">${escapeHtml(label)}</span>
    <span class="pad-key-count mono" data-key-count="${id}">0</span>
  </button>`;
}

function buildKeyMap() {
  return `
    <div class="keymap">
      <div class="keymap-group keymap-group-shoulders">
        <span class="keymap-label">SHOULDERS <i>/</i> STICKS CLICK</span>
        <div class="keymap-row">${SHOULDER_KEYS.map((id) => keyButton(id)).join('')}</div>
      </div>
      <div class="keymap-core">
        <div class="keymap-group keymap-group-dpad">
          <span class="keymap-label">D-PAD</span>
          <div class="key-diamond key-diamond-dpad">
            ${keyButton('up', 'at-up')}
            ${keyButton('left', 'at-left')}
            ${keyButton('down', 'at-down')}
            ${keyButton('right', 'at-right')}
            <span class="diamond-core">${icon('crosshair', 18, 1.4)}</span>
          </div>
        </div>
        <div class="keymap-group keymap-group-face">
          <span class="keymap-label">FACE BUTTONS</span>
          <div class="key-diamond key-diamond-face">
            ${keyButton('y', 'at-up')}
            ${keyButton('x', 'at-left')}
            ${keyButton('b', 'at-right')}
            ${keyButton('a', 'at-down')}
            <span class="diamond-core">${icon('zap', 17, 1.4)}</span>
          </div>
        </div>
      </div>
      <div class="keymap-group keymap-group-system">
        <span class="keymap-label">SYSTEM <i>/</i> CAPTURE</span>
        <div class="keymap-row keymap-row-system">${SYSTEM_KEYS.map((id) => keyButton(id)).join('')}</div>
      </div>
    </div>`;
}

const TEMPLATE = `
<div class="page page-lab">
  <div class="lab-toolbar">
    <div class="lab-tabs" role="tablist" aria-label="输入实验室视图">
      ${TABS.map((t) => `<button class="lab-tab" role="tab" data-lab-tab="${t.id}">${icon(t.icon, 15, 1.7)}<span>${t.label}</span></button>`).join('')}
    </div>
    <div class="lab-toolbar-actions">
      <div class="lab-signal-chip" id="lab-signal-chip"><span class="status-dot tone-idle"></span><span>等待信号</span></div>
      <button class="btn btn-ghost btn-sm" data-lab-action="reset">${icon('refresh', 14)} 重置本轮</button>
      <button class="btn btn-soft btn-sm" data-lab-action="export">${icon('download', 14)} 导出报告</button>
    </div>
  </div>

  <div class="lab-context-strip">
    <div class="lab-context-item"><span class="eyebrow">TELEMETRY SOURCE</span><strong id="lab-source-name">—</strong></div>
    <div class="lab-context-divider"></div>
    <div class="lab-context-item"><span class="eyebrow">SESSION AGE</span><strong id="lab-session-age" class="mono">00:00</strong></div>
    <div class="lab-context-divider"></div>
    <div class="lab-context-item"><span class="eyebrow">SAMPLES</span><strong id="lab-sample-count" class="mono">0</strong></div>
    <div class="lab-context-divider"></div>
    <div class="lab-context-item"><span class="eyebrow">INPUT STATE</span><strong id="lab-input-state">待机</strong></div>
    <p class="lab-context-note">${icon('info', 13)} 输入经过本机遥测链路；数值为界面观测口径，详细定义见「回报率与响应」。</p>
  </div>

  <!-- 01 · BUTTONS -->
  <section class="lab-pane" data-lab-pane="buttons" role="tabpanel" aria-label="按键矩阵">
    <div class="lab-two-column">
      <section class="panel keymap-panel">
        <div class="section-head">
          <div><div class="panel-kicker"><span>KEY MATRIX</span></div><h3>17 通道按键矩阵</h3></div>
          <div class="keymap-summary"><strong id="lab-active-key-count">0</strong><span>当前按下</span></div>
        </div>
        ${buildKeyMap()}
        <div class="keymap-trigger-note">
          <span>${icon('info', 14)}</span>
          <p>LT / RT 为 0–255 模拟扳机，在「摇杆与扳机」中观察连续行程；此处展示 17 个数字通道的按下与回弹。</p>
        </div>
      </section>
      <section class="panel keycheck-panel">
        <div class="section-head">
          <div><div class="panel-kicker"><span>KEY CHECKLIST</span></div><h3>逐键验收</h3></div>
          <div class="keycheck-progress"><strong id="lab-covered-count">0</strong><span>/ 17</span></div>
        </div>
        <div class="keycheck-bar"><span id="lab-covered-bar"></span></div>
        <div class="keycheck-list" id="lab-keycheck-list">
          ${ALL_LAB_KEYS.map((id) => `
            <div class="keycheck-row" data-keycheck="${id}">
              <span class="keycheck-led"></span>
              <span class="keycheck-name">${escapeHtml(BUTTON_LABELS[id])}</span>
              <span class="keycheck-meta mono" data-keyhold="${id}">—</span>
              <span class="keycheck-count mono" data-keycheck-count="${id}">0×</span>
            </div>`).join('')}
        </div>
        <div class="keycheck-foot">
          <span>${icon('check', 13)} 每个按键至少触发一次</span>
          <button class="text-link" data-lab-action="reset">重新开始 ${icon('refresh', 12)}</button>
        </div>
      </section>
    </div>
    <section class="panel rawkey-panel" id="lab-rawkey-panel">
      <div class="rawkey-copy">
        <div class="panel-kicker"><span>RAW HID · XINPUT-INVISIBLE CHANNELS</span></div>
        <h3>Guide / Capture / Assistant 补测</h3>
        <p>XInput 只能暴露 14 个通道；Guide、Capture、Assistant 只存在于 USB 原始 HID 报告中。暂停有线虚拟手柄约 15 秒，在 Raw 读取期间依次按下这 3 个键，观察到的次数会并入本轮逐键验收。</p>
        <div class="rawkey-result" id="lab-rawkey-result">尚未进行 Raw 17 键补测</div>
      </div>
      <button class="btn btn-ghost btn-sm" data-lab-action="raw-button-test" id="lab-rawkey-button">${icon('activity', 14)} <span>Raw 17 键补测 15 秒</span></button>
    </section>
    <section class="panel lab-event-panel">
      <div class="section-head">
        <div><div class="panel-kicker"><span>EVENT TRACE</span></div><h3>触发记录</h3></div>
        <span class="live-label"><i></i> LIVE</span>
      </div>
      <div class="lab-event-list" id="lab-event-list"></div>
    </section>
  </section>

  <!-- 02 · ANALOG -->
  <section class="lab-pane" data-lab-pane="analog" role="tabpanel" aria-label="摇杆与扳机">
    <div class="analog-grid">
      ${['left', 'right'].map((side) => `
        <section class="panel stick-panel">
          <div class="section-head">
            <div><div class="panel-kicker"><span>${side === 'left' ? 'LEFT' : 'RIGHT'} ANALOG STICK</span></div><h3>${side === 'left' ? '左摇杆' : '右摇杆'}</h3></div>
            <span class="analog-live-tag mono"><i></i> LIVE</span>
          </div>
          <div class="stick-panel-body">
            <div class="stick-radar-wrap">
              <svg class="stick-radar" viewBox="0 0 220 220" aria-label="${side === 'left' ? '左' : '右'}摇杆轨迹">
                <defs>
                  <radialGradient id="stickGlow-${side}" cx="50%" cy="50%" r="50%">
                    <stop offset="0%" stop-color="#62e7ff" stop-opacity=".15"/>
                    <stop offset="100%" stop-color="#62e7ff" stop-opacity="0"/>
                  </radialGradient>
                </defs>
                <circle cx="110" cy="110" r="94" fill="url(#stickGlow-${side})" stroke="rgba(130,173,220,.17)" stroke-width="1"/>
                <circle cx="110" cy="110" r="72" fill="none" stroke="rgba(125,166,214,.15)" stroke-width="1" stroke-dasharray="2 5"/>
                <circle cx="110" cy="110" r="27" fill="none" stroke="rgba(255,184,97,.19)" stroke-width="1" stroke-dasharray="3 4"/>
                <line x1="16" y1="110" x2="204" y2="110" stroke="rgba(125,166,214,.12)" stroke-width="1"/>
                <line x1="110" y1="16" x2="110" y2="204" stroke="rgba(125,166,214,.12)" stroke-width="1"/>
                <polyline class="stick-trail" data-stick-trail="${side}" fill="none" stroke="#5feaff" stroke-opacity=".42" stroke-width="1.4" stroke-linejoin="round" stroke-linecap="round" points=""/>
                <line data-stick-vector="${side}" x1="110" y1="110" x2="110" y2="110" stroke="#5feaff" stroke-opacity=".55" stroke-width="1.2"/>
                <circle data-stick-dot="${side}" cx="110" cy="110" r="5.2" fill="#7ff3ff" stroke="#0a1723" stroke-width="2"/>
                <circle cx="110" cy="110" r="2" fill="rgba(160,202,230,.5)"/>
                <text x="110" y="208" text-anchor="middle" class="stick-axis-caption">X −1.00 · +1.00</text>
              </svg>
              <div class="stick-ring-label">RANGE <span class="mono" data-stick-radius="${side}">0.00</span></div>
            </div>
            <div class="stick-values">
              <div class="stick-value-row"><span>X 轴</span><strong class="mono" data-stick-x="${side}">+0.000</strong></div>
              <div class="stick-value-row"><span>Y 轴</span><strong class="mono" data-stick-y="${side}">+0.000</strong></div>
              <div class="stick-value-row"><span>合成半径</span><strong class="mono" data-stick-mag="${side}">0.000</strong></div>
              <div class="stick-value-row"><span>最大半径</span><strong class="mono" data-stick-max="${side}">0.000</strong></div>
              <div class="stick-zone-legend">
                <span><i class="zone-dot zone-inner"></i>中心死区参考</span>
                <span><i class="zone-dot zone-outer"></i>外圈极限</span>
              </div>
            </div>
          </div>
        </section>`).join('')}
    </div>
    <div class="trigger-grid">
      ${['left', 'right'].map((side) => `
        <section class="panel trigger-panel">
          <div class="section-head">
            <div><div class="panel-kicker"><span>${side === 'left' ? 'LEFT' : 'RIGHT'} TRIGGER</span></div><h3>${side === 'left' ? '左扳机 L2' : '右扳机 R2'}</h3></div>
            <div class="trigger-number"><strong class="mono" data-trigger-number="${side}">0</strong><span>/ 255</span></div>
          </div>
          <div class="trigger-body">
            <div class="trigger-meter">
              <div class="trigger-meter-labels"><span>0</span><span>64</span><span>128</span><span>192</span><span>255</span></div>
              <div class="trigger-track"><span class="trigger-fill" data-trigger-fill="${side}"></span><i class="trigger-thumb" data-trigger-thumb="${side}"></i></div>
            </div>
            <div class="trigger-chart-wrap">
              <span class="eyebrow">LIVE CURVE</span>
              <div class="trigger-spark" data-trigger-chart="${side}">
                ${sparklineMarkup([], { width: 360, height: 66, color: side === 'left' ? 'var(--cyan)' : 'var(--violet)' })}
              </div>
            </div>
            <div class="trigger-stats">
              <div><span>最小值</span><strong class="mono" data-trigger-min="${side}">—</strong></div>
              <div><span>最大值</span><strong class="mono" data-trigger-max="${side}">—</strong></div>
              <div><span>不同取值</span><strong class="mono" data-trigger-distinct="${side}">0</strong></div>
              <div><span>覆盖区间</span><strong class="mono" data-trigger-range="${side}">0%</strong></div>
            </div>
          </div>
        </section>`).join('')}
    </div>
    <div class="lab-note panel">
      ${icon('info', 15)}
      <p><strong>如何理解模拟量：</strong>摇杆报告 −1…1 的归一化轴值，扳机报告 0…255。灵敏度与死区属于这些模拟通道；数字按键没有“力度”。请缓慢画圆并完整压放扳机，让曲线覆盖整个行程。</p>
    </div>
  </section>

  <!-- 03 · RATE -->
  <section class="lab-pane" data-lab-pane="rate" role="tabpanel" aria-label="回报率与响应">
    <div class="panel rawhid-panel" id="lab-rawhid-panel">
      <div class="rawhid-title">
        <div class="panel-kicker"><span>REAL USB HID</span> <span class="badge" id="lab-rawhid-badge">未测量</span></div>
        <h3>原始 HID 报告实测</h3>
        <p>独占读取 USB 原始输入报告，不经过 XInput / 250Hz 遥测节拍。测量会暂停 wired bridge，虚拟手柄短暂离线，随后自动恢复。</p>
      </div>
      <div class="rawhid-stats">
        <div><span>REPORT RATE</span><strong id="lab-rawhid-hz">—</strong><small>Hz</small></div>
        <div><span>MEDIAN</span><strong id="lab-rawhid-median">—</strong><small>ms</small></div>
        <div><span>P95</span><strong id="lab-rawhid-p95">—</strong><small>ms</small></div>
        <div><span>REPORTS</span><strong id="lab-rawhid-samples">—</strong><small id="lab-rawhid-duration">—</small></div>
      </div>
      <button class="btn btn-ghost btn-sm" data-lab-action="measure-rawhid" id="lab-rawhid-button">${icon('activity', 14)} <span>实测 Raw HID 4 秒</span></button>
      <div class="rawhid-note">
        <span id="lab-rawhid-note">需要先启动 USB 有线桥接；测量时请松开摇杆与扳机，避免改变报告节奏。</span>
        <span class="mono" id="lab-rawhid-time"></span>
      </div>
    </div>
    <div class="rate-kpi-grid">
      <article class="panel rate-kpi">
        <div class="panel-kicker"><span>XINPUT SAMPLE RATE · HUB</span></div>
        <div class="rate-kpi-value"><strong id="lab-rate-hz">—</strong><span>Hz</span></div>
        <p>Hub 对 XInput 虚拟手柄的采样率（上限 250Hz，不是硬件回报率）· 中位周期 <b id="lab-rate-median" class="mono">— ms</b></p>
      </article>
      <article class="panel rate-kpi">
        <div class="panel-kicker"><span>JITTER / P95</span></div>
        <div class="rate-kpi-value"><strong id="lab-rate-jitter">—</strong><span>ms</span></div>
        <p>周期标准差 · P95 周期 <b id="lab-rate-p95" class="mono">— ms</b></p>
      </article>
      <article class="panel rate-kpi">
        <div class="panel-kicker"><span>TELEMETRY AGE</span></div>
        <div class="rate-kpi-value"><strong id="lab-age-mean">—</strong><span>ms</span></div>
        <p>输入帧进入 Hub → 界面收到 · P95 <b id="lab-age-p95" class="mono">— ms</b></p>
      </article>
      <article class="panel rate-kpi">
        <div class="panel-kicker"><span>SSE ARRIVAL RATE</span></div>
        <div class="rate-kpi-value"><strong id="lab-source-rate">—</strong><span>Hz</span></div>
        <p>本机界面到达节拍 · 中位 <b id="lab-source-period" class="mono">— ms</b></p>
      </article>
    </div>
    <div class="rate-graphs">
      <section class="panel rate-graph-panel">
        <div class="section-head">
          <div><div class="panel-kicker"><span>SAMPLE PERIOD</span></div><h3>Hub 采样周期 · 最近样本</h3></div>
          <span class="micro-label" id="lab-rate-sample-note">WAITING</span>
        </div>
        <div class="big-spark" id="lab-rate-big-chart">${sparklineMarkup([], { width: 760, height: 148, color: 'var(--cyan)' })}</div>
        <div class="graph-axis"><span>较早</span><span>时间 →</span><span>现在</span></div>
      </section>
      <section class="panel rate-graph-panel">
        <div class="section-head">
          <div><div class="panel-kicker"><span>FRAME AGE</span></div><h3>遥测年龄 · 最近样本</h3></div>
          <span class="micro-label">PIPELINE</span>
        </div>
        <div class="big-spark" id="lab-age-big-chart">${sparklineMarkup([], { width: 760, height: 148, color: 'var(--violet)' })}</div>
        <div class="graph-axis"><span>较早</span><span>时间 →</span><span>现在</span></div>
      </section>
    </div>
    <div class="rate-explainer">
      <div class="rate-flow panel">
        <div class="rate-flow-step"><span class="rate-flow-icon">${icon('gamepad', 19)}</span><strong>手柄输入</strong><small>硬件驱动采样</small></div>
        <span class="rate-flow-arrow">${icon('arrowRight', 15)}</span>
        <div class="rate-flow-step"><span class="rate-flow-icon">${icon('radio', 19)}</span><strong>接收端 / XInput</strong><small>本机虚拟手柄</small></div>
        <span class="rate-flow-arrow">${icon('arrowRight', 15)}</span>
        <div class="rate-flow-step"><span class="rate-flow-icon">${icon('activity', 19)}</span><strong>Hub 遥测服务</strong><small>时间戳 + 250Hz 采样</small></div>
        <span class="rate-flow-arrow">${icon('arrowRight', 15)}</span>
        <div class="rate-flow-step"><span class="rate-flow-icon">${icon('monitor', 19)}</span><strong>界面</strong><small>本页实时图表</small></div>
      </div>
      <div class="panel measurement-scope">
        <div class="scope-title">${icon('info', 15)} 测量口径与边界</div>
        <ul>
          <li><b>Hub 采样率</b>是 Hub 对虚拟 XInput 手柄的采样率（设置上限 250Hz），按遥测帧时间戳的平均周期换算；<b>不是 USB 手柄的硬件回报率</b>。上方「REAL USB HID」是暂停 bridge 后的<b>独占直读</b>（约 976–981Hz）；概览的有线实时主数字是 <b>wired_bridge 实收</b> Raw HID 窗口均值（会低于直读，受 Python 循环/负载影响；约 800–900Hz）。两者都是实测，口径不同。<b>SSE 到达率</b>单列，反映本机界面收到的节拍。</li>
          <li><b>遥测年龄</b>是帧采样时间与界面收到时间之差，包含本机调度与 SSE 传输；它不等同于“按键→屏幕像素”的硬件端到端延迟。</li>
          <li>真实端到端延迟需要外部高速相机、光电传感器或微控制器触发；本工具不会把观测值冒充硬件级指标。</li>
          <li>Demo 信号由后端按 250Hz 生成，用于验证界面与流程图；请留意顶部的“演示信号”标识。</li>
        </ul>
      </div>
    </div>
  </section>

  <!-- 04 · REPORT -->
  <section class="lab-pane" data-lab-pane="report" role="tabpanel" aria-label="测试报告">
    <div id="lab-report" class="report-body"></div>
  </section>
</div>`;

function updateSignalChip(frame) {
  const chip = document.getElementById('lab-signal-chip');
  if (!chip) return;
  const connected = frame.connected;
  const conn = describeConnection(getState().status, frame);
  chip.className = `lab-signal-chip tone-${connected ? conn.tone : 'muted'}`;
  chip.innerHTML = `<span class="status-dot tone-${connected ? (conn.tone === 'amber' ? 'warn' : 'good') : 'idle'}"></span><span>${connected ? conn.label : '等待信号'}</span>`;
}

function updateButtonsDom(frame) {
  const session = getSession();
  const active = new Set(getActiveButtons(frame));
  for (const node of document.querySelectorAll('[data-pad-button]')) {
    node.classList.toggle('is-on', active.has(node.dataset.padButton));
  }
  for (const node of document.querySelectorAll('[data-key-count]')) {
    const id = node.dataset.keyCount;
    node.textContent = String(session.pressCounts[id] || 0);
  }
  for (const node of document.querySelectorAll('[data-keycheck]')) {
    const id = node.dataset.keycheck;
    const count = session.pressCounts[id] || 0;
    node.classList.toggle('is-covered', count > 0);
    node.classList.toggle('is-down', active.has(id));
  }
  for (const node of document.querySelectorAll('[data-keycheck-count]')) {
    const id = node.dataset.keycheckCount;
    node.textContent = `${session.pressCounts[id] || 0}×`;
  }
  for (const node of document.querySelectorAll('[data-keyhold]')) {
    const id = node.dataset.keyhold;
    const ms = session.maxHoldMs[id] || 0;
    node.textContent = ms > 0 ? `${Math.round(ms)}ms` : '—';
  }
  const covered = ALL_LAB_KEYS.filter((id) => session.pressCounts[id] > 0).length;
  const countEl = document.getElementById('lab-covered-count');
  const barEl = document.getElementById('lab-covered-bar');
  const activeCount = document.getElementById('lab-active-key-count');
  if (countEl) countEl.textContent = String(covered);
  if (barEl) barEl.style.width = `${(covered / ALL_LAB_KEYS.length) * 100}%`;
  if (activeCount) activeCount.textContent = String(active.size);
  renderEventList();
}

function renderEventList() {
  const list = document.getElementById('lab-event-list');
  if (!list) return;
  const events = getSession().events.slice(0, 14);
  if (!events.length) {
    list.innerHTML = `<div class="event-empty"><span class="event-empty-orb"></span><span>还没有按键事件。逐个按一遍 17 个按键，开始建立你的验收记录。</span></div>`;
    return;
  }
  list.innerHTML = events
    .map(
      (e) => `<div class="lab-event-row ${e.kind === 'press' ? 'is-down' : 'is-up'}">
        <span class="event-time mono">${new Date(e.at).toLocaleTimeString('zh-CN', { hour12: false })}</span>
        <span class="status-dot tone-${e.kind === 'press' ? 'good' : 'idle'}"></span>
        <span class="event-name">${escapeHtml(BUTTON_LABELS[e.button] || e.button)}</span>
        <span class="event-kind mono">${e.kind === 'press' ? 'PRESS' : 'RELEASE'}</span>
        <span class="event-bar"></span>
      </div>`
    )
    .join('');
}

function updateAnalogDom(frame) {
  const history = getHistory();
  const session = getSession();
  for (const side of ['left', 'right']) {
    const x = side === 'left' ? frame.axes.leftX : frame.axes.rightX;
    const y = side === 'left' ? frame.axes.leftY : frame.axes.rightY;
    const mag = Math.hypot(x, y);
    const set = (sel, text) => {
      const node = document.querySelector(sel);
      if (node) node.textContent = text;
    };
    set(`[data-stick-x="${side}"]`, signed3(x));
    set(`[data-stick-y="${side}"]`, signed3(y));
    set(`[data-stick-mag="${side}"]`, mag.toFixed(3));
    set(`[data-stick-max="${side}"]`, (side === 'left' ? session.leftMaxRadius : session.rightMaxRadius).toFixed(3));
    set(`[data-stick-radius="${side}"]`, mag.toFixed(2));
    const cx = 110 + Math.max(-1, Math.min(1, x)) * 86;
    const cy = 110 - Math.max(-1, Math.min(1, y)) * 86;
    const dot = document.querySelector(`[data-stick-dot="${side}"]`);
    if (dot) {
      dot.setAttribute('cx', cx.toFixed(1));
      dot.setAttribute('cy', cy.toFixed(1));
    }
    const vector = document.querySelector(`[data-stick-vector="${side}"]`);
    if (vector) {
      vector.setAttribute('x2', cx.toFixed(1));
      vector.setAttribute('y2', cy.toFixed(1));
    }
    const trail = document.querySelector(`[data-stick-trail="${side}"]`);
    if (trail) {
      const recent = history.filter((h) => h.frame.connected).slice(-70);
      const pts = recent.map((h) => {
        const fx = side === 'left' ? h.frame.axes.leftX : h.frame.axes.rightX;
        const fy = side === 'left' ? h.frame.axes.leftY : h.frame.axes.rightY;
        return `${(110 + Math.max(-1, Math.min(1, fx)) * 86).toFixed(1)},${(110 - Math.max(-1, Math.min(1, fy)) * 86).toFixed(1)}`;
      });
      trail.setAttribute('points', pts.join(' '));
    }
  }
  for (const side of ['left', 'right']) {
    const value = side === 'left' ? frame.triggers.left : frame.triggers.right;
    const stats = side === 'left' ? session.triggerLeft : session.triggerRight;
    const pct = (value / 255) * 100;
    const set = (sel, text) => {
      const node = document.querySelector(sel);
      if (node) node.textContent = text;
    };
    set(`[data-trigger-number="${side}"]`, String(value));
    set(`[data-trigger-min="${side}"]`, stats.samples ? String(stats.min) : '—');
    set(`[data-trigger-max="${side}"]`, stats.samples ? String(stats.max) : '—');
    set(`[data-trigger-distinct="${side}"]`, String(stats.values.size));
    set(`[data-trigger-range="${side}"]`, stats.samples ? `${Math.round(((stats.max - stats.min) / 255) * 100)}%` : '0%');
    const fill = document.querySelector(`[data-trigger-fill="${side}"]`);
    if (fill) fill.style.width = `${pct}%`;
    const thumb = document.querySelector(`[data-trigger-thumb="${side}"]`);
    if (thumb) thumb.style.left = `${pct}%`;
    const chartSvg = document.querySelector(`[data-trigger-chart="${side}"] svg`);
    if (chartSvg) {
      const series = history.filter((h) => h.frame.connected).slice(-160).map((h) => (side === 'left' ? h.frame.triggers.left : h.frame.triggers.right));
      updateSparkline(chartSvg, series.length ? series : [0], { width: 360, height: 66, domain: { min: 0, max: 255 } });
    }
  }
}

function signed3(value) {
  const n = Number(value) || 0;
  return `${n >= 0 ? '+' : ''}${n.toFixed(3)}`;
}

function updateRateDom() {
  const metrics = getTelemetryMetrics();
  const frame = getFrame();
  const connected = frame.connected;
  const rate = connected ? metrics.source : null;
  const arrival = connected ? metrics.arrival : null;
  const age = metrics.age;
  const set = (id, text) => {
    const node = document.getElementById(id);
    if (node) node.textContent = text;
  };
  set('lab-rate-hz', rate?.rate ? formatNumber(rate.rate, 1) : '—');
  set('lab-rate-median', rate?.median != null ? formatNumber(rate.median, 1) : '— ms');
  set('lab-rate-jitter', rate?.jitter != null ? formatNumber(rate.jitter, 2) : '—');
  set('lab-rate-p95', rate?.p95 != null ? formatNumber(rate.p95, 1) : '— ms');
  set('lab-age-mean', connected && age.mean != null ? formatNumber(age.mean, 1) : '—');
  set('lab-age-p95', connected && age.p95 != null ? formatNumber(age.p95, 1) : '— ms');
  set('lab-source-rate', arrival?.rate ? formatNumber(arrival.rate, 1) : '—');
  set('lab-source-period', arrival?.median != null ? formatNumber(arrival.median, 1) : '— ms');
  const note = document.getElementById('lab-rate-sample-note');
  if (note) note.textContent = rate?.count ? `${rate.count} ROLLING INTERVALS · MEDIAN ${formatNumber(rate.median, 1)} MS` : 'WAITING';
  const rateSvg = document.querySelector('#lab-rate-big-chart svg');
  if (rateSvg) updateSparkline(rateSvg, getSourceSeries().slice(-200), { width: 760, height: 148, domain: { min: 0, max: 12 } });
  const ageSvg = document.querySelector('#lab-age-big-chart svg');
  if (ageSvg) updateSparkline(ageSvg, getAgeSeries().slice(-200), { width: 760, height: 148, domain: { min: 0, max: 40 } });
}

function updateRawHidDom() {
  const r = rawHidLatest;
  const set = (id, text) => {
    const node = document.getElementById(id);
    if (node) node.textContent = text;
  };
  const wired = Boolean(getState().status?.link?.wiredBridge?.running);
  const demo = Boolean(getState().status?.demo);
  const badge = document.getElementById('lab-rawhid-badge');
  if (badge) {
    badge.textContent = rawHidBusy ? '测量中' : r?.ok ? '实测完成' : '未测量';
    badge.className = `badge ${rawHidBusy ? 'badge-warn' : r?.ok ? 'badge-good' : ''}`;
  }
  set('lab-rawhid-hz', r?.ok ? formatNumber(r.observedHz, 1) : '—');
  set('lab-rawhid-median', r?.ok ? formatNumber(r.medianMs, 3) : '—');
  set('lab-rawhid-p95', r?.ok ? formatNumber(r.p95Ms, 3) : '—');
  set('lab-rawhid-samples', r?.ok ? formatNumber(r.reports) : '—');
  set('lab-rawhid-duration', r?.ok ? `${formatNumber(r.durationS, 2)} s` : '—');
  set('lab-rawhid-time', r?.measuredAt ? new Date(r.measuredAt).toLocaleTimeString('zh-CN', { hour12: false }) : '');
  const button = document.getElementById('lab-rawhid-button');
  if (button) {
    const label = button.querySelector('span');
    button.disabled = rawHidBusy || !wired || demo;
    if (label) label.textContent = rawHidBusy ? '测量中… 虚拟手柄暂停' : wired ? (r?.ok ? '重新实测 Raw HID 4 秒' : '实测 Raw HID 4 秒') : '需先启动有线桥接';
  }
  const note = document.getElementById('lab-rawhid-note');
  if (note) {
    if (r?.ok) {
      const extra = r.bridgeWasRunning && r.bridgeRestarted === false ? ' 若虚拟手柄未恢复，请到连接中心确认。' : '';
      note.textContent = `实测 ${r.reports} 份报告 / ${formatNumber(r.durationS, 2)} s：中位 ${formatNumber(r.medianMs, 3)} ms，P95 ${formatNumber(r.p95Ms, 3)} ms，P99 ${formatNumber(r.p99Ms, 3)} ms，>5ms ${r.over5Ms} 次。${extra}`;
    } else if (rawHidBusy) {
      note.textContent = '正在暂停 wired bridge 并独占读取 Raw HID；虚拟手柄会短暂离线，完成后自动恢复。';
    } else if (demo) {
      note.textContent = '当前是演示信号；Raw HID 只对真实 USB 手柄可用，请关闭演示模式后再测。';
    } else if (!wired) {
      note.textContent = '请先在连接中心启动 USB 有线桥接；Raw HID 测量会独占该设备，不能用无线接收端替代。';
    } else {
      note.textContent = '点击按钮：暂停 wired bridge（约 5 秒）→ 独占读取 USB 原始报告 → 自动重启虚拟手柄。测的是报告到达周期，不是按键→像素延迟。';
    }
  }
}

async function measureRawHid() {
  if (rawHidBusy) return;
  rawHidBusy = true;
  updateRawHidDom();
  toast('开始实测 Raw HID', { tone: 'info', detail: '虚拟手柄会短暂离线，约 5 秒后自动恢复。' });
  try {
    const result = await api.measureRawHid();
    rawHidBusy = false;
    if (result?.ok) {
      rawHidLatest = result;
      updateRawHidDom();
      await window.StadiaHubDebug?.refreshStatus?.();
      toast(`Raw HID 实测 ${formatNumber(result.observedHz, 1)} Hz`, {
        tone: result.bridgeRestarted === false ? 'warn' : 'success',
        detail: result.bridgeRestarted === false
          ? `测量完成，但虚拟手柄未确认恢复：${result.bridgeRestartError || '请检查连接中心。'}`
          : `中位 ${formatNumber(result.medianMs, 3)} ms · P95 ${formatNumber(result.p95Ms, 3)} ms · ${result.reports} 份报告`,
      });
      pushCommandLog({ text: 'Raw HID 实测', tone: 'success', detail: `${formatNumber(result.observedHz, 1)} Hz / 中位 ${formatNumber(result.medianMs, 3)} ms` });
    } else {
      updateRawHidDom();
      toast('Raw HID 测量未完成', { tone: 'warn', detail: result?.message || '请确认已启动有线桥接并连接手柄。' });
      pushCommandLog({ text: 'Raw HID 测量未完成', tone: 'warn', detail: result?.message || '' });
    }
  } catch (error) {
    rawHidBusy = false;
    updateRawHidDom();
    toast('Raw HID 测量失败', { tone: 'error', detail: error?.message || '本地服务未响应。' });
  }
}

async function loadRawHidLatest() {
  try {
    const result = await api.rawHidLatest();
    if (result?.latest) rawHidLatest = result.latest;
  } catch {
    /* older backend without raw HID cache */
  }
  updateRawHidDom();
}

function updateRawKeyDom() {
  const wired = Boolean(getState().status?.link?.wiredBridge?.running);
  const demo = Boolean(getState().status?.demo);
  const button = document.getElementById('lab-rawkey-button');
  if (button) {
    const label = button.querySelector('span');
    button.disabled = rawButtonBusy || !wired || demo;
    if (label) label.textContent = rawButtonBusy ? 'Raw 读取中… 虚拟手柄暂停' : 'Raw 17 键补测 15 秒';
  }
  const result = document.getElementById('lab-rawkey-result');
  if (!result) return;
  if (rawButtonBusy) {
    result.textContent = '正在独占读取 Raw HID… 请现在按下 Guide / Capture / Assistant；约 15 秒后恢复虚拟手柄。';
  } else if (rawButtonResult?.ok) {
    const missing = rawButtonResult.missing || [];
    const rawOnly = Object.entries(rawButtonResult.rawOnlyObserved || {}).map(([k, v]) => `${BUTTON_LABELS[k] || k}×${v}`).join(' / ') || '未观察到 raw-only 键';
    result.textContent = `Raw 观察到 ${rawButtonResult.observedChannels}/17 个通道（${rawOnly}）。${missing.length ? `未覆盖：${missing.map((k) => BUTTON_LABELS[k] || k).join('、')}` : '全部 17 个通道均已覆盖。'}`;
  } else if (!wired) {
    result.textContent = '需要先启动 USB 有线桥接；Raw 17 键补测不能用无线接收端或演示信号替代。';
  } else if (demo) {
    result.textContent = '当前是演示信号；Raw 17 键补测只对真实 USB 手柄可用，请关闭演示模式。';
  } else {
    result.textContent = '尚未进行 Raw 17 键补测。测量会暂停虚拟手柄约 15 秒，期间仍可通过 USB 原始报告读取按键。';
  }
}

function openRawButtonTest(ctx) {
  if (rawButtonBusy) return;
  const wired = Boolean(getState().status?.link?.wiredBridge?.running);
  const demo = Boolean(getState().status?.demo);
  if (!wired || demo) {
    toast('暂时无法补测', { tone: 'warn', detail: demo ? '请先关闭演示信号。' : '请先启动 USB 有线桥接。' });
    return;
  }
  const modal = ctx.openModal({
    eyebrow: 'RAW HID SUPPLEMENT',
    title: 'Raw 17 键补测',
    tone: 'warn',
    body: `<p>XInput 无法看到 <b>Guide</b>、<b>Capture</b>、<b>Assistant</b>；这项补测会短暂暂停有线虚拟手柄，独占读取 USB 原始 HID 报告。</p>
      <div class="rawtest-modal-status">
        <div class="rawtest-count" id="rawtest-count">15</div>
        <div><strong>约 15 秒 Raw 读取</strong><span>期间虚拟手柄会离线；结束后自动恢复。请依次按下三个 raw-only 键，其他键也会被计入。</span></div>
      </div>
      <ul>
        <li><b>Guide（Stadia 键）</b>：中间带 Stadia 标志的圆键</li>
        <li><b>Capture（截图键）</b>：左上小方键</li>
        <li><b>Assistant（助手键）</b>：右下三点键</li>
      </ul>
      <p class="modal-callout">只读取，不发送输入、不改设置，也不涉及管理员权限。无论成功、失败或取消，结束都会自动重启 wired bridge。</p>`,
    actions: `<button class="btn btn-ghost" data-modal-close>取消</button>
      <button class="btn btn-primary" data-rawtest-start>${icon('activity', 14)} 开始 15 秒 Raw 读取</button>`,
  });
  modal.querySelector('[data-rawtest-start]')?.addEventListener('click', () => runRawButtonTest(ctx, modal));
}

async function runRawButtonTest(ctx, modal) {
  if (rawButtonBusy) return;
  rawButtonBusy = true;
  updateRawKeyDom();
  const connected = () => modal && modal.isConnected;
  const body = connected() ? modal.querySelector('.modal-body') : null;
  const actions = connected() ? modal.querySelector('.modal-actions') : null;
  if (body) {
    body.innerHTML = `<div class="rawtest-running">
        <div class="rawtest-count" id="rawtest-count">15</div>
        <strong>正在独占读取 Raw HID…</strong>
        <p>请现在依次按下 <b>Guide（Stadia 键）</b>、<b>Capture（截图键）</b>、<b>Assistant（助手键）</b>。虚拟手柄已暂停，结束后会自动恢复。</p>
      </div>`;
  }
  if (actions) actions.innerHTML = '';
  let remaining = 15;
  const timer = setInterval(() => {
    remaining = Math.max(0, remaining - 1);
    const count = document.getElementById('rawtest-count');
    if (count) count.textContent = String(remaining);
  }, 1000);
  try {
    const result = await api.measureRawHid('buttons', 15);
    clearInterval(timer);
    rawButtonBusy = false;
    const liveBody = connected() ? modal.querySelector('.modal-body') : null;
    const liveActions = connected() ? modal.querySelector('.modal-actions') : null;
    if (result?.ok) {
      rawButtonResult = result;
      const added = recordRawButtonObservations(result.counts || {});
      updateButtonsDom(getFrame());
      updateContext(getFrame());
      updateRawKeyDom();
      const rawOnly = Object.entries(result.rawOnlyObserved || {}).map(([k, v]) => `${BUTTON_LABELS[k] || k} ×${v}`).join(' · ') || '未观察到 Guide / Capture / Assistant';
      toast(`Raw 补测完成：${result.observedChannels}/17 通道`, {
        tone: result.all17 ? 'success' : 'warn',
        detail: `${rawOnly} · 已并入本轮逐键验收`,
      });
      pushCommandLog({ text: 'Raw 17 键补测', tone: result.all17 ? 'success' : 'warn', detail: `观察到 ${result.observedChannels}/17；${rawOnly}` });
      if (liveBody) {
        const chips = (result.observed || []).map((k) => `<span class="rawtest-chip">${escapeHtml(BUTTON_LABELS[k] || k)}${result.counts?.[k] ? ` ×${result.counts[k]}` : ''}</span>`).join('');
        liveBody.innerHTML = `<div class="rawtest-result">
            <div class="rawtest-result-head"><strong>${result.observedChannels}<small>/17</small></strong><span>Raw 通道已观察到</span></div>
            <p>${escapeHtml(rawOnly)}</p>
            <p class="rawtest-result-note">${added > 0 ? `已把 ${added} 个新通道并入本轮逐键验收。` : '没有新增未覆盖通道（可能这次未按到 raw-only 键）。'} 虚拟手柄已恢复${result.bridgeRestarted === false ? '失败，请检查连接中心' : ''}。</p>
            <div class="rawtest-chips">${chips}</div>
          </div>`;
      }
      if (liveActions) liveActions.innerHTML = '<button class="btn btn-primary" data-modal-close>完成</button>';
    } else {
      updateRawKeyDom();
      const message = result?.message || 'Raw 17 键补测未完成';
      toast('Raw 17 键补测未完成', { tone: 'warn', detail: message });
      if (liveBody) {
        liveBody.innerHTML = `<p>${escapeHtml(message)}</p><p class="rawtest-result-note">虚拟手柄应已自动恢复；如未恢复请在连接中心检查有线桥接。</p>`;
      }
      if (liveActions) liveActions.innerHTML = '<button class="btn btn-primary" data-modal-close>关闭</button>';
    }
  } catch (error) {
    clearInterval(timer);
    rawButtonBusy = false;
    updateRawKeyDom();
    toast('Raw 17 键补测失败', { tone: 'error', detail: error?.message || '本地服务未响应。' });
    const liveBody = connected() ? modal.querySelector('.modal-body') : null;
    const liveActions = connected() ? modal.querySelector('.modal-actions') : null;
    if (liveBody) liveBody.innerHTML = `<p>${escapeHtml(error?.message || '本地服务未响应。')}</p>`;
    if (liveActions) liveActions.innerHTML = '<button class="btn btn-primary" data-modal-close>关闭</button>';
  }
}

function updateContext(frame) {
  const session = getSession();
  const set = (id, text) => {
    const node = document.getElementById(id);
    if (node) node.textContent = text;
  };
  const sourceLabels = { demo: '演示信号生成器', xinput: 'XInput / 虚拟手柄', none: '无信号' };
  set('lab-source-name', sourceLabels[frame.source] || frame.source || '—');
  set('lab-session-age', formatDuration(Math.max(0, performance.now() - session.startedAt)).replace(' ms', '').replace(' s', 's'));
  set('lab-sample-count', formatNumber(session.samples));
  set('lab-input-state', frame.connected ? `${getActiveButtons(frame).length} 键按下` : '待机');
}

function renderReport() {
  const host = document.getElementById('lab-report');
  if (!host) return;
  const report = buildReport();
  const covered = report.buttons.filter((b) => b.tested).length;
  const missing = report.buttons.filter((b) => !b.tested);
  const date = new Date(report.generatedAt).toLocaleString('zh-CN', { hour12: false });
  host.innerHTML = `
    <div class="report-head panel">
      <div>
        <div class="panel-kicker"><span>SESSION REPORT</span></div>
        <h3>输入体检报告</h3>
        <p>生成于 ${escapeHtml(date)} · 信号源 ${escapeHtml(report.source || 'unknown')} · 本轮 ${formatDuration(report.elapsedMs)} · 样本 ${formatNumber(report.frames)}</p>
      </div>
      <div class="report-actions">
        <button class="btn btn-ghost btn-sm" data-lab-action="copy">${icon('copy', 14)} 复制 JSON</button>
        <button class="btn btn-primary btn-sm" data-lab-action="export">${icon('download', 14)} 下载报告</button>
      </div>
    </div>
    <div class="report-summary">
      <article class="panel report-stat"><span class="eyebrow">BUTTON COVERAGE</span><strong>${covered}<small>/17</small></strong><p>${missing.length ? `仍未触发：${missing.map((b) => b.label).join('、')}` : '全部数字按键均已触发'}</p></article>
      <article class="panel report-stat"><span class="eyebrow">OBSERVED RATE</span><strong>${report.reportRate.rate ? formatNumber(report.reportRate.rate, 1) : '—'}<small>Hz</small></strong><p>中位 ${report.reportRate.median ?? '—'} ms · 抖动 ${report.reportRate.jitter ?? '—'} ms</p></article>
      <article class="panel report-stat"><span class="eyebrow">STICK RANGE</span><strong>${report.sticks.left.maxRadius.toFixed(2)}<small>R</small></strong><p>L X ${report.sticks.left.x.min.toFixed(2)}…${report.sticks.left.x.max.toFixed(2)} · Y ${report.sticks.left.y.min.toFixed(2)}…${report.sticks.left.y.max.toFixed(2)}</p></article>
      <article class="panel report-stat"><span class="eyebrow">TRIGGER COVERAGE</span><strong>${Math.max(report.triggers.left.distinctValues, report.triggers.right.distinctValues)}<small>值</small></strong><p>L ${report.triggers.left.min ?? '—'}–${report.triggers.left.max ?? '—'} · R ${report.triggers.right.min ?? '—'}–${report.triggers.right.max ?? '—'}</p></article>
    </div>
    <div class="report-grid">
      <section class="panel report-table-panel">
        <div class="section-head"><div><div class="panel-kicker"><span>DIGITAL MATRIX</span></div><h3>按键明细</h3></div><span class="micro-label">${covered} COVERED</span></div>
        <div class="report-table">
          <div class="report-row report-row-head"><span>通道</span><span>次数</span><span>最长保持</span><span>状态</span></div>
          ${report.buttons.map((b) => `<div class="report-row ${b.tested ? 'is-tested' : ''}"><span class="report-key">${escapeHtml(b.label)}</span><span class="mono">${b.presses}</span><span class="mono">${b.maxHoldMs ? `${b.maxHoldMs} ms` : '—'}</span><span class="report-status">${b.tested ? '已触发' : '待测试'}</span></div>`).join('')}
        </div>
      </section>
      <section class="panel report-analog-panel">
        <div class="section-head"><div><div class="panel-kicker"><span>ANALOG SNAPSHOT</span></div><h3>模拟通道摘要</h3></div><span class="micro-label">0–255 / ±1</span></div>
        <div class="report-analog">
          ${['left', 'right'].map((side) => `<div class="report-analog-block"><h4>${side === 'left' ? '左摇杆' : '右摇杆'}</h4>
            <div class="report-kv"><span>X 范围</span><b class="mono">${report.sticks[side].x.min.toFixed(3)} … ${report.sticks[side].x.max.toFixed(3)}</b></div>
            <div class="report-kv"><span>Y 范围</span><b class="mono">${report.sticks[side].y.min.toFixed(3)} … ${report.sticks[side].y.max.toFixed(3)}</b></div>
            <div class="report-kv"><span>最大半径</span><b class="mono">${report.sticks[side].maxRadius.toFixed(3)}</b></div></div>`).join('')}
          ${['left', 'right'].map((side) => `<div class="report-analog-block"><h4>${side === 'left' ? '左扳机' : '右扳机'}</h4>
            <div class="report-kv"><span>数值范围</span><b class="mono">${report.triggers[side].min ?? '—'} … ${report.triggers[side].max ?? '—'}</b></div>
            <div class="report-kv"><span>不同取值</span><b class="mono">${report.triggers[side].distinctValues}</b></div>
            <div class="report-kv"><span>当前值</span><b class="mono">${report.triggers[side].current}</b></div></div>`).join('')}
        </div>
        <div class="report-scope">${icon('info', 14)} 该报告描述本轮遥测观测；未包含真实硬件级端到端延迟。测量边界见「回报率与响应」。</div>
      </section>
    </div>`;
}

function downloadReport() {
  const report = buildReport();
  const blob = new Blob([JSON.stringify(report, null, 2)], { type: 'application/json' });
  const url = URL.createObjectURL(blob);
  const a = document.createElement('a');
  a.href = url;
  a.download = `stadia-hub-report-${new Date().toISOString().replaceAll(':', '-').slice(0, 19)}.json`;
  document.body.appendChild(a);
  a.click();
  a.remove();
  URL.revokeObjectURL(url);
  toast('测试报告已导出', { tone: 'success', detail: '包含按键覆盖、摇杆范围、扳机取值与遥测节奏。' });
  pushCommandLog({ kind: 'report', text: '导出测试报告' });
}

async function copyReport() {
  try {
    await navigator.clipboard.writeText(JSON.stringify(buildReport(), null, 2));
    toast('报告 JSON 已复制', { tone: 'success' });
  } catch {
    toast('复制失败', { tone: 'warn', detail: '当前环境不允许访问剪贴板，请使用下载报告。' });
  }
}

export function mountLab(root, ctx) {
  root.innerHTML = TEMPLATE;
  let disposed = false;
  let activeTab = getState().ui.labTab && TABS.some((t) => t.id === getState().ui.labTab) ? getState().ui.labTab : 'buttons';
  let lastDom = 0;
  const unsubs = [];

  function activateTab(tab) {
    activeTab = TABS.some((t) => t.id === tab) ? tab : 'buttons';
    for (const btn of root.querySelectorAll('[data-lab-tab]')) {
      const on = btn.dataset.labTab === activeTab;
      btn.classList.toggle('is-active', on);
      btn.setAttribute('aria-selected', String(on));
    }
    for (const pane of root.querySelectorAll('[data-lab-pane]')) {
      pane.classList.toggle('is-active', pane.dataset.labPane === activeTab);
    }
    setUi({ labTab: activeTab });
    if (activeTab === 'report') renderReport();
    if (activeTab === 'rate') {
      updateRateDom();
      updateRawHidDom();
    }
    if (activeTab === 'analog') updateAnalogDom(getFrame());
    if (activeTab === 'buttons') {
      updateButtonsDom(getFrame());
      updateRawKeyDom();
    }
  }

  function onClick(event) {
    const tab = event.target.closest('[data-lab-tab]');
    if (tab) {
      activateTab(tab.dataset.labTab);
      return;
    }
    const action = event.target.closest('[data-lab-action]')?.dataset.labAction;
    if (!action) return;
    if (action === 'reset') {
      resetLabSession();
      rawButtonResult = null;
      updateButtonsDom(getFrame());
      updateAnalogDom(getFrame());
      updateRateDom();
      updateRawKeyDom();
      if (activeTab === 'report') renderReport();
      toast('本轮测试已重置', { tone: 'success', detail: '按键计数、轨迹和遥测样本重新开始。' });
    } else if (action === 'raw-button-test') {
      openRawButtonTest(ctx);
    } else if (action === 'measure-rawhid') {
      measureRawHid();
    } else if (action === 'export' || action === 'download') {
      downloadReport();
    } else if (action === 'copy') {
      copyReport();
    }
  }
  root.addEventListener('click', onClick);
  unsubs.push(() => root.removeEventListener('click', onClick));

  unsubs.push(
    subscribeTelemetry((frame) => {
      if (disposed) return;
      const now = performance.now();
      if (now - lastDom < 62) return;
      lastDom = now;
      updateContext(frame);
      updateSignalChip(frame);
      if (activeTab === 'buttons') updateButtonsDom(frame);
      else if (activeTab === 'analog') updateAnalogDom(frame);
      else if (activeTab === 'rate') updateRateDom();
    })
  );

  unsubs.push(
    subscribe(() => {
      updateSignalChip(getFrame());
      updateRawHidDom();
      updateRawKeyDom();
    })
  );

  activateTab(activeTab);
  updateContext(getFrame());
  updateSignalChip(getFrame());
  updateButtonsDom(getFrame());
  updateAnalogDom(getFrame());
  updateRateDom();
  updateRawHidDom();
  updateRawKeyDom();
  loadRawHidLatest();

  return {
    cleanup() {
      disposed = true;
      unsubs.forEach((fn) => {
        try {
          fn();
        } catch {
          /* noop */
        }
      });
    },
  };
}
