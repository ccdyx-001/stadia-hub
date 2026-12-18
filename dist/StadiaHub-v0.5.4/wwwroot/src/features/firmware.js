import { icon } from '../core/icons.js';
import { getState, subscribe, setFirmware, toast, pushCommandLog } from '../core/store.js';
import { api, isMissingCapability } from '../core/api.js';
import { escapeHtml, formatBytes } from '../core/utils.js';

const TRUSTED_HASHES = {
  dual: 'fa6e505ada18632d8a2c0a9bda8982bd20010bb62e6bb124ff17409f8ed2b5b0',
  // NOTE: archive README transposed two characters here. This is the actual
  // SHA-256 of both archived and live wired-only files, independently verified
  // with Get-FileHash; the backend also hashes the file at runtime.
  wired_only: '666023c3d3376be07bcfdb3e1acd5471fe383d0d6caadce1bc1b2b64445d3fcb',
  stock: '4545a7bcc889b911f19409ae363586806922c1423ca519ccdb44c595c1d9c261',
};

const WIZARD_STEPS = [
  { id: 'connect', title: '连接与验机', detail: '识别零售版 Stadia、读取序列号与当前模式', icon: 'usb' },
  { id: 'drivers', title: '准备驱动环境', detail: 'ViGEmBus / HidHide / VB-CABLE 与 WinUSB 绑定', icon: 'settings' },
  { id: 'backup', title: '校验与备份', detail: '确认镜像哈希；保留可恢复的原厂路径', icon: 'shield' },
  { id: 'unlock', title: '永久解锁', detail: '写入 FIELD_RETURN eFuse（不可逆，需二次确认）', icon: 'lock' },
  { id: 'write', title: '写入固件', detail: '通过 SDP / Flashloader 写入 Application B 并校验', icon: 'firmware' },
  { id: 'finish', title: '配网与验收', detail: 'BLE 写入 Wi-Fi、唤醒并跑一遍输入体检', icon: 'check' },
];

const TEMPLATE = `
<div class="page page-firmware">
  <div class="firmware-top-grid">
    <section class="panel device-summary-panel">
      <div class="section-head">
        <div><div class="panel-kicker"><span>DEVICE IDENTITY</span></div><h3>当前设备</h3></div>
        <span class="badge" id="fw-device-badge">等待检测</span>
      </div>
      <div class="device-summary-body">
        <div class="device-glyph">
          <div class="device-glyph-orbit"></div>
          <span>${icon('gamepad', 41, 1.2)}</span>
        </div>
        <div class="device-copy">
          <span class="eyebrow">GOOGLE STADIA CONTROLLER</span>
          <h2>Stadia Controller <small>Retail</small></h2>
          <p id="fw-device-line">连接 USB 数据线后读取设备身份与当前连接状态。</p>
          <div class="device-facts">
            <div><span>SERIAL</span><b class="mono" id="fw-serial">—</b></div>
            <div><span>LINK</span><b class="mono" id="fw-link">—</b></div>
            <div><span>FIRMWARE TARGET</span><b class="mono" id="fw-selected-target">—</b></div>
          </div>
        </div>
      </div>
    </section>
    <section class="panel firmware-safety-panel">
      <div class="section-head">
        <div><div class="panel-kicker"><span>FIRMWARE SAFETY</span></div><h3>动手前的底线</h3></div>
        <span class="safety-seal">${icon('lock', 15)} CONTROLLED</span>
      </div>
      <ul class="safety-list">
        <li><span class="safety-index mono">01</span><div><strong>永久解锁不可逆</strong><span>FIELD_RETURN eFuse 一旦烧写无法恢复；仅零售版适用，DVT 工程机（序列号 91–94 开头）禁止刷写。</span></div></li>
        <li><span class="safety-index mono">02</span><div><strong>先校验，再写入</strong><span>每张镜像在写入前都核对 SHA-256；双模与仅高刷镜像均从原厂 316382 可复现构建。</span></div></li>
        <li><span class="safety-index mono">03</span><div><strong>保留恢复路径</strong><span>原厂 316382 恢复镜像随 Hub 保留；写入过程中禁止断电、拔线或让电脑休眠。</span></div></li>
      </ul>
    </section>
  </div>

  <section class="panel firmware-library-panel">
    <div class="section-head">
      <div><div class="panel-kicker"><span>FIRMWARE LIBRARY</span></div><h3>本机固件库</h3><p class="section-sub">可用镜像会核对本地 SHA-256；标记“镜像文件缺失”的需把运行时（firmware_lab）放到程序目录的 runtime 后重新扫描。</p></div>
      <button class="btn btn-ghost btn-sm" data-fw-action="refresh">${icon('refresh', 14)} 重新扫描</button>
    </div>
    <div class="firmware-cards" id="fw-library-cards"></div>
    <div class="firmware-library-foot">
      <span>${icon('info', 13)} 固件来源：用户提供归档中的定制双模 / 仅高刷镜像，以及原厂 316382 OTA。</span>
      <button class="text-link" data-fw-action="verify">${icon('shield', 13)} 校验所选镜像 <span id="fw-verify-state">—</span></button>
    </div>
  </section>

  <div class="firmware-work-grid">
    <section class="panel wizard-panel">
      <div class="section-head">
        <div><div class="panel-kicker"><span>UNBOXING WIZARD</span></div><h3>开箱到开玩</h3><p class="section-sub">每一步都先检测，再执行；不可逆操作独立确认。</p></div>
        <span class="badge" id="fw-wizard-badge">PREFLIGHT</span>
      </div>
      <div class="wizard-steps">
        ${WIZARD_STEPS.map((step, index) => `
          <div class="wizard-step ${index === 0 ? 'is-current' : ''}" data-wizard-step="${step.id}">
            <div class="wizard-step-rail"><span class="wizard-step-dot">${icon(step.icon, 15, 1.8)}</span>${index < WIZARD_STEPS.length - 1 ? '<i></i>' : ''}</div>
            <div class="wizard-step-copy"><span class="wizard-step-index mono">PHASE ${String(index + 1).padStart(2, '0')}</span><strong>${step.title}</strong><span>${step.detail}</span></div>
            <span class="wizard-step-state mono" data-wizard-state="${step.id}">—</span>
          </div>`).join('')}
      </div>
      <div class="wizard-actions">
        <button class="btn btn-ghost" data-fw-action="preflight">${icon('crosshair', 15)} 运行开箱预检</button>
        <button class="btn btn-primary" data-fw-action="start-wizard">${icon('play', 14)} <span>开始开箱向导</span></button>
        <button class="btn btn-danger" data-fw-action="open-flash" id="fw-open-flash" disabled title="需要设备处于 SDP / Flashloader 并完成预检">${icon('firmware', 14)} <span>实验性写入…</span></button>
      </div>
      <p class="wizard-note">${icon('info', 13)} 开箱向导会需要你完成物理按键组合、Windows 管理员确认与驱动绑定；Hub 不会代你跳过这些安全步骤。</p>
    </section>

    <section class="panel flash-console-panel">
      <div class="section-head">
        <div><div class="panel-kicker"><span>FOUNDRY CONSOLE</span></div><h3>准备状态</h3></div>
        <span class="console-led" id="fw-console-led"><i></i> IDLE</span>
      </div>
      <div class="flash-console" id="fw-console">
        <div class="console-line console-muted">> 等待预检 / 选择固件目标…</div>
      </div>
      <div class="flash-actions">
        <button class="btn btn-ghost btn-sm" data-fw-action="open-help">${icon('info', 14)} 刷机前必读</button>
        <button class="btn btn-ghost btn-sm" data-fw-action="goto-link">${icon('link', 14)} 前往连接中心</button>
      </div>
    </section>
  </div>
</div>`;

let selectedId = 'dual';
let verifyState = '';
let consoleLines = [];
let wizardState = {};
let deviceObservation = null;
let lastPreflight = null;
let flashSession = null;
let flashBusy = false;
let flashPollTimer = null;
let flashLogCount = 0;

function currentFirmwareList() {
  return getState().firmware || [];
}

function targetFirmware() {
  return currentFirmwareList().find((f) => f.id === selectedId) || currentFirmwareList()[0] || null;
}

function isHashTrusted(firmware) {
  if (!firmware) return false;
  const expected = TRUSTED_HASHES[firmware.id];
  return Boolean(expected && String(firmware.sha256 || '').toLowerCase() === expected);
}

function renderLibrary() {
  const host = document.getElementById('fw-library-cards');
  if (!host) return;
  const list = currentFirmwareList();
  if (!list.length) {
    host.innerHTML = `<div class="event-empty"><span class="event-empty-orb"></span><span>没有读到固件镜像。请检查归档目录是否存在，然后点击“重新扫描”。</span></div>`;
    return;
  }
  host.innerHTML = list
    .map((f) => {
      const selected = f.id === selectedId;
      const trusted = isHashTrusted(f);
      const available = f.available !== false && Number(f.size) > 0 && Boolean(f.sha256);
      return `<button class="firmware-card ${selected ? 'is-selected' : ''} ${f.recommended ? 'is-recommended' : ''} ${available ? '' : 'is-unavailable'}" data-firmware-select="${escapeHtml(f.id)}" type="button">
        <span class="firmware-card-glow"></span>
        <div class="firmware-card-head">
          <span class="firmware-radio"><i></i></span>
          <span class="firmware-tag">${f.recommended ? 'RECOMMENDED' : f.id === 'stock' ? 'RECOVERY' : 'ALTERNATE'}</span>
        </div>
        <div class="firmware-card-icon">${icon(f.id === 'stock' ? 'rotate' : 'firmware', 26, 1.4)}</div>
        <h4>${escapeHtml(f.name)}</h4>
        <p>${escapeHtml(f.description || '')}</p>
        <div class="firmware-card-meta">
          <span class="mono">${escapeHtml(f.fileName || '—')}</span>
          <span>${formatBytes(f.size)}</span>
        </div>
        <div class="firmware-card-foot">
          <span class="hash-state ${trusted ? 'is-ok' : 'is-warn'}">${available ? (trusted ? '✓ SHA-256 匹配归档' : '需核验哈希') : '镜像文件缺失'}</span>
          <span class="mono">${available ? String(f.sha256 || '').slice(0, 10) + '…' : '需 runtime'}</span>
        </div>
      </button>`;
    })
    .join('');
  const targetEl = document.getElementById('fw-selected-target');
  const target = targetFirmware();
  if (targetEl) targetEl.textContent = target ? (target.id === 'dual' ? 'DUAL / 316382' : target.id === 'wired_only' ? 'WIRED-ONLY' : 'STOCK 316382') : '—';
  const verifyEl = document.getElementById('fw-verify-state');
  if (verifyEl) verifyEl.textContent = verifyState || (target ? (!target.available ? '镜像缺失' : (isHashTrusted(target) ? '校验通过' : '待校验')) : '—');
}

function renderDevice() {
  const status = getState().status;
  const controller = status.controller || {};
  const connected = Boolean(controller.connected);
  const observed = deviceObservation || {};
  const stage = observed.stage || 'none';
  const present = Boolean(observed.present);
  const badge = document.getElementById('fw-device-badge');
  if (badge) {
    badge.textContent = status.demo
      ? '演示信号'
      : stage === 'sdp'
        ? 'SDP 模式'
        : stage === 'flashloader'
          ? 'Flashloader'
          : present
            ? 'USB 已连接'
            : connected
              ? '设备在线'
              : '未连接';
    badge.className = `badge ${present || connected ? 'badge-good' : ''}`;
  }
  const line = document.getElementById('fw-device-line');
  if (line) {
    if (status.demo) {
      line.textContent = '当前为演示信号，并非实体设备；固件操作保持锁定。';
    } else if (stage === 'sdp') {
      line.textContent = '已通过 USB 检测到 SDP 模式。若还没记录序列号：先拔线正常重插回普通 USB，运行预检记录序列号，再进入 SDP。预检通过前不会执行任何写入。';
    } else if (stage === 'flashloader') {
      line.textContent = '已通过 USB 检测到 Flashloader 模式。请保持稳定供电与数据线连接。';
    } else if (present || connected) {
      line.textContent = observed.serial
        ? '已通过 USB 识别到真实 Stadia（普通 USB 模式）。刷写前仍需进入 SDP 模式并完成完整预检。'
        : '已检测到控制器输入。刷写前仍需进入 SDP 模式并完成完整预检。';
    } else {
      line.textContent = '连接 USB 数据线后读取设备身份与当前连接状态。';
    }
  }
  const set = (id, text) => {
    const n = document.getElementById(id);
    if (n) n.textContent = text;
  };
  set('fw-serial', observed.serial || controller.serial || (connected && !status.demo ? '读取中…' : '—'));
  set('fw-link', present
    ? (stage === 'normal' ? 'USB / NORMAL' : stage.toUpperCase())
    : connected ? (status.link?.mode || controller.source || '—').toUpperCase() : '—');
}

function renderWizard() {
  for (const node of document.querySelectorAll('[data-wizard-step]')) {
    const id = node.dataset.wizardStep;
    const state = wizardState[id] || 'idle';
    node.classList.toggle('is-current', state === 'current');
    node.classList.toggle('is-done', state === 'done');
    node.classList.toggle('is-blocked', state === 'blocked');
    const stateEl = node.querySelector('[data-wizard-state]');
    if (stateEl) {
      stateEl.textContent = state === 'done' ? 'DONE' : state === 'current' ? 'NOW' : state === 'blocked' ? 'WAIT' : '—';
    }
  }
  const badge = document.getElementById('fw-wizard-badge');
  if (badge) {
    const hasProgress = Object.keys(wizardState).length > 0;
    badge.textContent = hasProgress ? 'PREFLIGHT' : 'IDLE';
  }
  const flashBtn = document.getElementById('fw-open-flash');
  if (flashBtn) {
    flashBtn.disabled = flashBusy || !lastPreflight?.writeEligible;
    flashBtn.title = flashBusy
      ? '固件写入进行中'
      : lastPreflight?.writeEligible
        ? '技术前置通过；仍需要显式风险确认'
        : '需要设备处于 SDP / Flashloader 并完成预检';
  }
}

function renderConsole() {
  const el = document.getElementById('fw-console');
  if (!el) return;
  if (!consoleLines.length) {
    el.innerHTML = `<div class="console-line console-muted">> 等待预检 / 选择固件目标…</div>`;
    return;
  }
  el.innerHTML = consoleLines
    .map((line) => `<div class="console-line ${line.tone ? `console-${line.tone}` : ''}"><span class="console-ts mono">${line.time}</span><span>${escapeHtml(line.text)}</span></div>`)
    .join('');
  el.scrollTop = el.scrollHeight;
}

function pushConsole(text, tone = '') {
  const time = new Date().toLocaleTimeString('zh-CN', { hour12: false });
  consoleLines = [...consoleLines.slice(-30), { time, text, tone }];
  renderConsole();
}

function setLed(state, text) {
  const led = document.getElementById('fw-console-led');
  if (!led) return;
  led.className = `console-led console-led-${state}`;
  led.innerHTML = `<i></i> ${text}`;
}

function openWizardHelp(ctx) {
  ctx.openModal({
    eyebrow: 'READ BEFORE FLASHING',
    title: '刷机前必读',
    tone: 'warn',
    body: `<p>Stadia Hub 会把固件写入、解锁与恢复集中到一个受控向导中，但硬件风险不会因为界面漂亮而消失。</p>
      <ul>
        <li><b>仅零售版：</b>机身序列号以 91–94 开头的 DVT 工程机不能使用这套定制镜像。</li>
        <li><b>eFuse 不可逆：</b>全新零售手柄首次刷入需要永久解锁 FIELD_RETURN；完成之后不能恢复为“未解锁”状态。</li>
        <li><b>备份仍有缺口：</b>现有归档没有完整原始 Flash 备份，原厂恢复只完成了理论路径与镜像校验，尚未做真机回滚。</li>
        <li><b>供电与数据线：</b>使用能传数据的 USB-C 线并保持电脑供电稳定，刷写期间不能拔出或让电脑休眠。</li>
        <li><b>手动步骤不能跳过：</b>进入 SDP 的按键组合、Zadig/WinUSB 绑定与 UAC 提示需要你本人确认。</li>
      </ul>
      <p><b>正确顺序（重要）：</b></p>
      <ol>
        <li>先在<b>普通 USB 模式</b>（18D1:9400）连接，点「运行开箱预检」记录零售版序列号。</li>
        <li>拔掉 USB 线、等手柄断电；<b>按住「…（Options）」不放，插上 USB</b>。</li>
        <li>松开「…」，再同时按住 <b>「… + Assistant + A + Y」约 1 秒</b>，直到出现 SDP 模式（1FC9:0135）。</li>
        <li>若 SDP 没有 WinUSB 驱动：用随包 Zadig → Options → List All Devices → 选择 <b>SE/FR Blank RT Family (1FC9:0135)</b> → 目标驱动 WinUSB → Replace/Install Driver。</li>
        <li>点击「运行开箱预检」；镜像、工具链、序列号通过后，「实验性写入…」才会可用。</li>
        <li>要从 SDP 回到普通模式：拔掉 USB，等 2 秒后直接重新插上（不要按 Options 组合）；不行则长按电源键关机再插。</li>
      </ol>
      <p class="modal-callout">“运行开箱预检 / 开始开箱向导”仍只执行只读预检。只有设备已进入 SDP / Flashloader、预检通过并显式确认风险后，「实验性写入…」才会执行；完整回滚验收尚未完成，请自行评估风险。</p>`,
    actions: `<button class="btn btn-primary" data-modal-close>我已了解</button>`,
  });
}

async function runPreflight(ctx, { announce = true } = {}) {
  lastPreflight = null;
  renderWizard();
  wizardState = { connect: 'current' };
  renderWizard();
  setLed('busy', 'CHECKING');
  pushConsole('开始只读预检：读取 PnP 阶段、序列号、驱动与固件库…', 'info');
  const firmware = targetFirmware();
  if (!firmware) {
    wizardState = { ...wizardState, connect: 'blocked' };
    pushConsole('未找到目标固件镜像，预检停止。', 'error');
    renderWizard();
    setLed('idle', 'BLOCKED');
    return;
  }
  try {
    const result = await api.flashPreflight(firmware.id);
    deviceObservation = result.device || deviceObservation;
    renderDevice();
    pushConsole(`目标：${result.firmwareName} · ${result.fileName} · ${formatBytes(result.size)}`, '');
    pushConsole(`SHA-256 ${result.trustedHash ? '白名单匹配' : '不匹配'} · ${String(result.sha256 || '').slice(0, 20)}…`, result.trustedHash ? 'ok' : 'error');
    for (const check of result.checks || []) {
      const mark = check.status === 'pass' ? '✓' : check.status === 'warn' ? '!' : '✕';
      const tone = check.status === 'pass' ? 'ok' : check.status === 'warn' ? 'warn' : 'error';
      pushConsole(`${mark} ${check.label}：${check.detail}`, tone);
    }
    const byId = Object.fromEntries((result.checks || []).map((c) => [c.id, c]));
    const deviceReady = Boolean(result.device?.present);
    lastPreflight = result;
    wizardState = {
      connect: deviceReady ? 'done' : 'current',
      drivers: byId.drivers?.status === 'pass' ? 'done' : 'current',
      backup: byId.backup?.status === 'pass' ? 'done' : 'blocked',
      unlock: result.writeEligible ? 'current' : 'blocked',
      write: result.writeEligible ? 'current' : 'blocked',
      finish: 'blocked',
    };
    renderWizard();
    setLed('idle', result.writeEligible ? 'WRITE READY' : 'READ-ONLY');
    pushConsole(result.message, result.writeEligible ? 'ok' : 'warn');
    if (result.writeEligible) {
      pushConsole('✓ 技术前置满足：镜像哈希、SDP/Flashloader 阶段、零售序列号、驱动与工具链均通过。', 'ok');
      pushConsole('可点击「实验性写入…」；写入仍需确认无完整备份风险与 eFuse 不可逆事项，且真机全量回滚验收尚未完成。', 'warn');
    } else if (Array.isArray(result.writeBlockReasons) && result.writeBlockReasons.length) {
      pushConsole('写入不可用：' + result.writeBlockReasons.join('；'), 'warn');
      if (!result.trustedHash) {
        pushConsole('镜像缺失或哈希不匹配：先确认 runtime\\firmware_lab 的 out 与 stadiatool_win\\data 已就位，再点“重新扫描”。', 'warn');
      }
      if (result.device?.stage === 'normal') {
        pushConsole('下一步：序列号已在普通 USB 模式记录。拔线 → 按住「…（Options）」插上 → 松开后同时按住「… + Assistant + A + Y」约 1 秒进入 SDP，再运行预检。', 'info');
      } else if (result.device?.stage === 'sdp' || result.device?.stage === 'flashloader') {
        if (!result.knownSerial) {
          pushConsole('当前在 ' + String(result.device.stage).toUpperCase() + ' 模式，读不到零售序列号：先拔掉 USB 重新正常插回普通 USB（不要按 Options），运行一次预检记录序列号，再重新进入 SDP。', 'warn');
        }
        const missingTools = byId.tools?.status !== 'pass';
        if (missingTools) {
          pushConsole('刷机工具链未就绪：把运行时压缩包解压到程序目录\\runtime（需要 firmware_lab 与 Python），然后重新扫描 / 预检。', 'warn');
        }
      }
    }
    if (announce) {
      toast(result.writeEligible ? '预检通过：可进入实验性写入' : '只读预检完成', {
        tone: result.writeEligible ? 'info' : 'warn',
        detail: result.writeEligible ? '技术前置已满足；请阅读写入确认并自担未验证回滚的风险。' : result.message,
      });
    }
    logAction('运行只读预检', 'success', result.message);
  } catch (error) {
    lastPreflight = null;
    renderWizard();
    pushConsole(`预检失败：${error?.message || error}`, 'error');
    setLed('idle', 'ERROR');
    if (announce) toast('预检失败', { tone: 'error', detail: error?.message });
    logAction('运行预检失败', 'error', error?.message || '');
  }
}

function flashLineTone(line) {
  if (line.includes('[stderr]') || line.includes('Traceback') || line.includes('Error') || line.includes('失败')) return 'error';
  if (line.includes('[hub]')) return 'info';
  if (line.includes('成功') || line.includes('complete') || line.includes('done')) return 'ok';
  return '';
}

function applyFlashSession(session) {
  flashSession = session || null;
  flashBusy = Boolean(session && session.state === 'running');
  if (!session) return;
  const steps = Object.fromEntries((session.steps || []).map((step) => [step.id, step]));
  const stepState = (step) => {
    if (!step) return 'blocked';
    if (step.status === 'done' || step.status === 'skipped') return 'done';
    if (step.status === 'failed') return 'blocked';
    if (step.status === 'running') return 'current';
    return 'current';
  };
  wizardState = {
    connect: 'done',
    drivers: 'done',
    backup: 'blocked',
    unlock: stepState(steps.unlock),
    write: stepState(steps.write),
    finish: session.state === 'success' ? 'current' : 'blocked',
  };
  renderWizard();
}

function appendFlashLogs(session) {
  const logs = session?.logs || [];
  if (logs.length < flashLogCount) {
    consoleLines = [];
    flashLogCount = 0;
  }
  for (let i = flashLogCount; i < logs.length; i++) pushConsole(logs[i], flashLineTone(logs[i]));
  flashLogCount = logs.length;
}

function stopFlashPolling() {
  if (flashPollTimer) {
    clearInterval(flashPollTimer);
    flashPollTimer = null;
  }
}

async function refreshFlashStatus(ctx) {
  try {
    const session = await api.flashStatus();
    if (!session) return;
    const wasBusy = flashBusy;
    appendFlashLogs(session);
    applyFlashSession(session);
    if (session.state === 'running') {
      setLed('busy', session.phase ? `FLASH · ${String(session.phase).toUpperCase()}` : 'FLASHING');
      return;
    }
    stopFlashPolling();
    setLed(session.ok ? 'ready' : 'idle', session.ok ? 'COMPLETE' : 'FAILED');
    if (wasBusy) {
      pushConsole(session.message || (session.ok ? '写入完成' : '写入失败'), session.ok ? 'ok' : 'error');
      toast(session.ok ? '固件写入流程完成' : '固件写入失败', {
        tone: session.ok ? 'success' : 'error',
        detail: session.message || '',
      });
      logAction(session.ok ? '固件写入流程完成' : '固件写入失败', session.ok ? 'success' : 'error', session.message || '');
      try {
        deviceObservation = await api.firmwareDevice();
        renderDevice();
      } catch {
        /* device panel refresh is best effort */
      }
    }
  } catch {
    /* transient poll error; next tick retries */
  }
}

function startFlashPolling(ctx) {
  stopFlashPolling();
  flashPollTimer = setInterval(() => refreshFlashStatus(ctx), 1100);
  refreshFlashStatus(ctx);
}

async function restoreFlashSession(ctx) {
  try {
    const session = await api.flashStatus();
    if (!session) return;
    flashLogCount = 0;
    consoleLines = [];
    flashSession = session;
    flashBusy = session.state === 'running';
    appendFlashLogs(session);
    applyFlashSession(session);
    if (session.state === 'running') {
      setLed('busy', 'FLASHING');
      startFlashPolling(ctx);
    } else {
      setLed(session.ok ? 'ready' : 'idle', session.ok ? 'COMPLETE' : 'FAILED');
    }
    renderWizard();
  } catch {
    /* no session or older backend */
  }
}

function openFlashModal(ctx) {
  if (flashBusy) return;
  if (!lastPreflight?.writeEligible) {
    toast('写入尚未就绪', { tone: 'warn', detail: '请先将手柄进入 SDP / Flashloader，并运行预检。' });
    return;
  }
  const fw = targetFirmware();
  if (!fw) return;
  const stage = String(lastPreflight.device?.stage || '').toUpperCase();
  const serial = lastPreflight.knownSerial || lastPreflight.device?.serial || '';
  const modal = ctx.openModal({
    eyebrow: 'EXPERIMENTAL · UNVERIFIED ROLLBACK',
    title: '实验性固件写入',
    tone: 'warn',
    body: `<p>目标：<b>${escapeHtml(fw.name)}</b> · <span class="mono">${escapeHtml(fw.fileName)}</span></p>
      <p>设备：<b>${escapeHtml(stage)}</b> · 待确认序列号：<b class="mono">${escapeHtml(serial)}</b></p>
      <ul>
        <li><b>没有完整 Flash 备份</b>，原厂恢复仅验证了镜像哈希与理论路径；写入失败可能无法恢复到当前状态。</li>
        <li>首次刷入全新零售机需要永久烧写 <b>FIELD_RETURN eFuse</b>；烧写不可逆（可刷回原厂，但不能恢复为“未解锁”）。</li>
        <li>写入期间<b>不得</b>拔线、断电、关闭 Hub 或让电脑休眠；Hub 会拒绝在写入中退出。</li>
        <li>本写入引擎<b>尚未完成真机端到端验收</b>；仅当你理解并接受风险时继续。</li>
      </ul>
      <label class="flash-ack"><input type="checkbox" data-fw-ack="nobackup"> 我已阅读并接受：没有完整备份、回滚未验证，写入可能失败且无法恢复。</label>
      <label class="flash-ack"><input type="checkbox" data-fw-ack="permanent"> 这是首次刷入的全新零售版：执行<b>永久解锁</b>（烧写 FIELD_RETURN eFuse）。<span>已解锁过或只恢复原厂请不要勾选。</span></label>
      <label class="flash-ack"><input type="checkbox" data-fw-ack="irreversible"> 我理解永久解锁会烧写 eFuse，<b>不可逆</b>（仅在勾选上一项时需要）。</label>
      <label class="flash-serial-label">输入上面的序列号确认（区分大小写不敏感）：
        <input type="text" id="fw-serial-confirm" class="flash-confirm-input mono" autocomplete="off" spellcheck="false" placeholder="${escapeHtml(serial)}">
      </label>
      <p class="modal-callout">检查顺序：SDP overrun → Flashloader → 写入 Application B → 等待自动重启。任何一步失败都会停止并保留日志，不会自动重试。</p>`,
    actions: `<button class="btn btn-ghost" data-modal-close>取消</button>
      <button class="btn btn-danger" data-fw-flash-start>${icon('firmware', 14)} 开始实验性写入</button>`,
  });
  const startBtn = modal.querySelector('[data-fw-flash-start]');
  startBtn?.addEventListener('click', async () => {
    const ackNoBackup = Boolean(modal.querySelector('[data-fw-ack="nobackup"]')?.checked);
    const permanent = Boolean(modal.querySelector('[data-fw-ack="permanent"]')?.checked);
    const ackIrreversible = Boolean(modal.querySelector('[data-fw-ack="irreversible"]')?.checked);
    const typed = (modal.querySelector('#fw-serial-confirm')?.value || '').trim();
    if (!ackNoBackup) { toast('尚未确认风险', { tone: 'warn', detail: '请勾选“没有完整备份”确认项。' }); return; }
    if (permanent && !ackIrreversible) { toast('缺少 eFuse 确认', { tone: 'warn', detail: '永久解锁必须显式勾选不可逆确认。' }); return; }
    if (!typed || typed.toLowerCase() !== serial.toLowerCase()) { toast('序列号不匹配', { tone: 'warn', detail: `请输入 ${serial}` }); return; }
    startBtn.disabled = true;
    const label = startBtn.querySelector('span') || startBtn;
    label.textContent = '正在发起…';
    try {
      const result = await api.flashStart({
        firmwareId: fw.id,
        serial: typed,
        permanent,
        acknowledgeNoBackup: true,
        acknowledgeIrreversible: ackIrreversible,
      });
      ctx.closeModal();
      consoleLines = [];
      flashLogCount = 0;
      flashBusy = true;
      if (result?.session) applyFlashSession(result.session);
      setLed('busy', 'FLASHING');
      pushConsole('固件写入会话已启动；请保持数据线与供电稳定，不要关闭 Hub。', 'warn');
      startFlashPolling(ctx);
      toast('固件写入已开始', { tone: 'warn', detail: '请勿拔线、断电或关闭窗口；保持此页面打开以观察日志。' });
      logAction('启动实验性固件写入', 'warn', `${fw.name} / permanent=${permanent}`);
    } catch (error) {
      startBtn.disabled = false;
      label.textContent = '开始实验性写入';
      toast('无法启动固件写入', { tone: 'error', detail: error?.message || '请检查当前设备阶段与确认项。' });
    }
  });
}

function logAction(text, tone = 'info', detail = '') {
  pushCommandLog({ text: `固件工坊：${text}`, tone, detail });
}

export function mountFirmware(root, ctx) {
  root.innerHTML = TEMPLATE;
  let disposed = false;
  const unsubs = [];
  lastPreflight = null;

  renderDevice();
  renderLibrary();
  renderWizard();
  renderConsole();
  setLed('idle', 'IDLE');

  unsubs.push(subscribe(() => renderDevice()));

  async function refreshDevice() {
    if (disposed) return;
    try {
      deviceObservation = await api.firmwareDevice();
      if (!disposed) renderDevice();
    } catch {
      /* device probe is optional; keep XInput-derived identity */
    }
  }
  refreshDevice();
  const deviceTimer = setInterval(refreshDevice, 4500);

  async function refreshLibrary() {
    setLed('busy', 'SCANNING');
    try {
      const result = await api.firmwareLibrary();
      const list = Array.isArray(result) ? result : result?.items || [];
      setFirmware(list);
      if (!list.some((f) => f.id === selectedId)) selectedId = list[0]?.id || 'dual';
      const available = list.filter((f) => f.available !== false && Number(f.size) > 0 && f.sha256).length;
      const target = targetFirmware();
      verifyState = target
        ? (!target.available || !Number(target.size) || !target.sha256 ? '镜像缺失' : (isHashTrusted(target) ? '校验通过' : '哈希不匹配'))
        : '';
      renderLibrary();
      pushConsole(`固件库已刷新：${available} / ${list.length} 个镜像可用`, available ? 'ok' : 'warn');
      if (!available) {
        pushConsole('镜像文件缺失：请把运行时压缩包解压到程序目录的 runtime 文件夹（需要 firmware_lab / out、stadiatool_win / data、sdp_win、tools、Python），然后点“重新扫描”。', 'warn');
      }
      setLed('idle', available ? 'READY' : 'BLOCKED');
    } catch (error) {
      pushConsole(`固件库读取失败：${error?.message || error}`, 'error');
      setLed('idle', 'ERROR');
      toast('读取固件库失败', { tone: 'error', detail: error?.message });
    }
  }

  function selectFirmware(id) {
    if (flashBusy) {
      toast('固件写入进行中', { tone: 'warn', detail: '写入期间不能切换目标固件。' });
      return;
    }
    if (!currentFirmwareList().some((f) => f.id === id)) return;
    selectedId = id;
    const picked = targetFirmware();
    verifyState = picked ? (!picked.available || !Number(picked.size) || !picked.sha256 ? '镜像缺失' : (isHashTrusted(picked) ? '校验通过' : '哈希不匹配')) : '';
    lastPreflight = null;
    renderLibrary();
    renderWizard();
    const target = targetFirmware();
    pushConsole(`选择固件目标：${target?.name || id}`, 'info');
    setLed('idle', 'TARGET SET');
  }

  function verifySelected() {
    const target = targetFirmware();
    if (!target) return;
    if (!target.available || !Number(target.size) || !target.sha256) {
      verifyState = '镜像缺失';
      renderLibrary();
      pushConsole(`无法校验：镜像文件不存在 · ${target.fileName || target.id}（请补齐 runtime\\firmware_lab 后重新扫描）`, 'error');
      toast('镜像文件缺失', { tone: 'error', detail: '不是哈希不匹配：当前运行时没有找到这个固件文件。' });
      return;
    }
    const trusted = isHashTrusted(target);
    verifyState = trusted ? '校验通过' : '哈希不匹配';
    renderLibrary();
    if (trusted) {
      pushConsole(`SHA-256 校验通过 · ${target.fileName}`, 'ok');
      pushConsole(String(target.sha256 || ''), '');
      toast('镜像校验通过', { tone: 'success', detail: `${target.name} 与归档 SHA-256 白名单一致。` });
    } else {
      pushConsole(`SHA-256 不匹配 · ${target.fileName}`, 'error');
      toast('镜像校验失败', { tone: 'error', detail: '该镜像与归档白名单不一致，请勿写入。' });
    }
  }

  async function onClick(event) {
    const select = event.target.closest('[data-firmware-select]');
    if (select) {
      selectFirmware(select.dataset.firmwareSelect);
      return;
    }
    const btn = event.target.closest('[data-fw-action]');
    if (!btn) return;
    const action = btn.dataset.fwAction;
    if (action === 'refresh') await refreshLibrary();
    else if (action === 'verify') verifySelected();
    else if (action === 'open-help') openWizardHelp(ctx);
    else if (action === 'goto-link') ctx.navigate('link');
    else if (action === 'preflight') await runPreflight(ctx);
    else if (action === 'open-flash') openFlashModal(ctx);
    else if (action === 'start-wizard') {
      // This button always stays read-only. Writing only starts from the
      // separate danger button after SDP/Flashloader preflight + confirmations.
      await runPreflight(ctx);
    }
  }
  root.addEventListener('click', onClick);
  unsubs.push(() => root.removeEventListener('click', onClick));

  if (!getState().firmware.length) {
    refreshLibrary();
  } else {
    pushConsole('已载入本机固件库。', 'info');
    setLed('idle', 'READY');
  }
  restoreFlashSession(ctx);

  return {
    cleanup() {
      disposed = true;
      clearInterval(deviceTimer);
      stopFlashPolling();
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
