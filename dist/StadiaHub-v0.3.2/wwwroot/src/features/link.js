import { icon } from '../core/icons.js';
import { getState, subscribe, setStatus, toast, pushCommandLog } from '../core/store.js';
import { subscribeTelemetry, getFrame } from '../core/telemetry.js';
import { api, isMissingCapability } from '../core/api.js';
import { escapeHtml, formatDuration, localTime } from '../core/utils.js';

const TEMPLATE = `
<div class="page page-link">
  <div class="link-overview-grid">
    <section class="panel pipeline-panel">
      <div class="section-head">
        <div>
          <div class="panel-kicker"><span>WIRELESS PIPELINE</span></div>
          <h3>无线链路编排</h3>
        </div>
        <div class="pipeline-header-actions">
          <span class="live-label" id="link-live-label"><i></i> ORCHESTRATOR READY</span>
          <button class="btn btn-ghost btn-sm" data-link-action="refresh">${icon('refresh', 14)} 刷新</button>
        </div>
      </div>
      <div class="pipeline">
        <div class="pipeline-track" aria-hidden="true"><span></span></div>
        <div class="pipeline-node node-guard" data-node="guard">
          <div class="node-head"><span class="node-index mono">01</span><span class="node-icon">${icon('shield', 20, 1.7)}</span></div>
          <div class="node-copy"><strong>代理共存保护</strong><span data-node-detail="guard">等待检测</span></div>
          <div class="node-state"><i class="status-dot tone-idle"></i><span data-node-state="guard">待机</span></div>
        </div>
        <div class="pipeline-node node-receiver" data-node="receiver">
          <div class="node-head"><span class="node-index mono">02</span><span class="node-icon">${icon('radio', 20, 1.7)}</span></div>
          <div class="node-copy"><strong>Stadiacast 接收端</strong><span data-node-detail="receiver">等待启动</span></div>
          <div class="node-state"><i class="status-dot tone-idle"></i><span data-node-state="receiver">待机</span></div>
        </div>
        <div class="pipeline-node node-hotspot" data-node="hotspot">
          <div class="node-head"><span class="node-index mono">03</span><span class="node-icon">${icon('wifi', 20, 1.7)}</span></div>
          <div class="node-copy"><strong>5GHz 移动热点</strong><span data-node-detail="hotspot">等待开启</span></div>
          <div class="node-state"><i class="status-dot tone-idle"></i><span data-node-state="hotspot">待机</span></div>
        </div>
        <div class="pipeline-node node-controller" data-node="controller">
          <div class="node-head"><span class="node-index mono">04</span><span class="node-icon">${icon('gamepad', 20, 1.7)}</span></div>
          <div class="node-copy"><strong>Stadia 手柄</strong><span data-node-detail="controller">等待唤醒</span></div>
          <div class="node-state"><i class="status-dot tone-idle"></i><span data-node-state="controller">离线</span></div>
        </div>
      </div>
      <div class="pipeline-steps" id="link-pipeline-steps">
        <div class="pipeline-step" data-step="guard"><span class="step-dot"></span><span>隔离 TUN，确认系统代理</span></div>
        <div class="pipeline-step" data-step="receiver"><span class="step-dot"></span><span>启动接收端并验证 8008</span></div>
        <div class="pipeline-step" data-step="hotspot"><span class="step-dot"></span><span>开启 / 重绑 5GHz 热点</span></div>
        <div class="pipeline-step" data-step="wake"><span class="step-dot"></span><span>唤醒 / 配网手柄</span></div>
      </div>
      <div class="pipeline-cta-row">
        <div class="pipeline-cta-copy">
          <strong>让无线自由与代理同时在线</strong>
          <span>Hub 会按受保护顺序执行；如果某一步失败，会停在当前步骤，不会继续叠加风险。</span>
        </div>
        <div class="pipeline-cta-actions">
          <button class="btn btn-primary" data-link-action="start-wireless" id="link-start-btn">${icon('play', 14)} <span>启动无线链路</span></button>
          <button class="btn btn-ghost" data-link-action="stop-wireless" id="link-stop-btn">${icon('power', 15)} 停止</button>
        </div>
      </div>
    </section>

    <section class="panel coexist-panel" id="link-coexist-panel">
      <div class="section-head">
        <div>
          <div class="panel-kicker"><span>COEXISTENCE GUARD</span></div>
          <h3>代理共存保护</h3>
        </div>
        <span class="badge" id="link-guard-badge">检测中</span>
      </div>
      <div class="coexist-main">
        <div class="coexist-shield">${icon('shield', 28, 1.55)}<i></i></div>
        <div class="coexist-copy">
          <strong id="link-guard-title">正在读取代理状态</strong>
          <p id="link-guard-desc">正在检查系统代理、混合端口与 TUN 虚拟网卡…</p>
        </div>
      </div>
      <div class="coexist-facts">
        <div><span>CLASH / PROXY</span><b id="link-guard-product">—</b></div>
        <div><span>SYSTEM PROXY</span><b id="link-guard-system" class="mono">—</b></div>
        <div><span>TUN ADAPTER</span><b id="link-guard-tun" class="mono">—</b></div>
        <div><span>GUARD STATE</span><b id="link-guard-state" class="mono">—</b></div>
      </div>
      <div class="coexist-note">
        ${icon('info', 14)}
        <p>Windows 热点与 Clash TUN 叠加会触发多宿主网络异常。保护流程会先暂停 TUN、保留系统代理，让浏览器与尊重系统代理的应用在无线手柄在线时继续可用。</p>
      </div>
      <div class="coexist-actions">
        <button class="btn btn-soft btn-sm" data-link-action="guard-enable">${icon('shield', 14)} 启用保护</button>
        <button class="btn btn-ghost btn-sm" data-link-action="guard-disable">${icon('rotate', 14)} 恢复原代理模式</button>
      </div>
    </section>
  </div>

  <div class="link-config-grid">
    <section class="panel hotspot-panel">
      <div class="section-head">
        <div>
          <div class="panel-kicker"><span>WINDOWS MOBILE HOTSPOT</span></div>
          <h3>5GHz 热点</h3>
        </div>
        <div class="hotspot-state-chip" id="link-hotspot-chip"><span class="status-dot tone-idle"></span><span>—</span></div>
      </div>
      <div class="hotspot-visual">
        <div class="hotspot-beacon"><span class="beacon-ring"></span><span class="beacon-ring r2"></span><span class="beacon-core">${icon('wifi', 22, 1.7)}</span></div>
        <div class="hotspot-readout">
          <span class="eyebrow">BROADCASTING AS</span>
          <strong id="link-hotspot-ssid">—</strong>
          <span><span id="link-hotspot-band">5GHz</span> <i>·</i> WPA2 <i>·</i> <span id="link-hotspot-clients">0 客户端</span></span>
        </div>
      </div>
      <form class="hotspot-form" id="link-hotspot-form" autocomplete="off">
        <label class="field">
          <span>热点名称 <i>SSID</i></span>
          <div class="input-wrap">${icon('wifi', 15)}<input name="ssid" id="link-ssid-input" type="text" maxlength="32" placeholder="Stadia Link" spellcheck="false" /></div>
        </label>
        <label class="field">
          <span>热点密码 <i>WPA2 · 8–63 位</i></span>
          <div class="input-wrap">${icon('lock', 15)}<input name="password" id="link-password-input" type="password" minlength="8" maxlength="63" placeholder="留空则保持 Windows 当前密码" autocomplete="new-password" spellcheck="false" /><button type="button" class="input-action" data-link-action="toggle-password" aria-label="显示或隐藏密码">${icon('eye', 15)}</button></div>
        </label>
        <div class="form-actions">
          <button class="btn btn-ghost btn-sm" type="submit">${icon('check', 14)} 应用热点配置</button>
          <button class="btn btn-primary btn-sm" type="button" data-link-action="hotspot-toggle" id="link-hotspot-toggle">${icon('power', 14)} <span>开启热点</span></button>
          <button class="btn btn-ghost btn-sm" type="button" data-link-action="repair-wireless" id="link-hotspot-repair" title="重置 Windows 热点服务（icssvc）并重开热点以刷新客户端 DNS 路径；需要 UAC 授权，接收端保持在线">${icon('refresh', 14)} 修复无线 DNS（UAC）</button>
        </div>
      </form>
      <p class="field-hint">${icon('info', 13)} 密码只交给 Windows 热点配置与 BLE 配网进程，不写入日志或明文设置文件。</p>
    </section>

    <section class="panel receiver-panel">
      <div class="section-head">
        <div>
          <div class="panel-kicker"><span>RECEIVER ENGINE</span></div>
          <h3>Stadiacast 接收端</h3>
        </div>
        <div class="hotspot-state-chip" id="link-receiver-chip"><span class="status-dot tone-idle"></span><span>—</span></div>
      </div>
      <div class="receiver-hero">
        <div class="receiver-orb">${icon('radio', 30, 1.5)}<i></i></div>
        <div class="receiver-copy">
          <strong id="link-receiver-state">等待启动</strong>
          <span id="link-receiver-detail">本地 DNS + HTTPS + WebRTC → ViGEm 虚拟 Xbox</span>
        </div>
      </div>
      <div class="receiver-facts">
        <div><span>VERSION</span><b class="mono" id="link-receiver-version">—</b></div>
        <div><span>LOCAL PORT</span><b class="mono">8008</b></div>
        <div><span>DNS SINK</span><b class="mono">53 / UDP</b></div>
            <div><span>WIRELESS / PAD</span><b class="mono" id="link-receiver-slot">—</b></div>
      </div>
      <div class="receiver-actions">
        <button class="btn btn-primary btn-sm" data-link-action="receiver-toggle" id="link-receiver-toggle">${icon('play', 13)} <span>启动接收端</span></button>
        <button class="btn btn-ghost btn-sm" data-link-action="refresh">${icon('refresh', 14)} 状态刷新</button>
        <button class="btn btn-ghost btn-sm" data-link-action="handshake-check" id="link-handshake-check">${icon('activity', 14)} 握手自检</button>
      </div>
      <div class="handshake-hint" id="link-handshake-hint" hidden>
        <span class="handshake-icon">${icon('wifi', 17)}</span>
        <div><strong>Wi-Fi 已关联，但接收端还没有收到无线手柄</strong><span id="link-handshake-text">请做一次完整断电重启：长按 Stadia 约 4 秒到灯灭 → 等 3–5 秒 → 短按 1–2 秒到第一次震动 → 等 20–30 秒。成功后显示 N CTRL ≥ 1。（短按唤醒可能只触发 Clearcut 重试，不会进入发现流程。）</span></div>
      </div>
      <p class="field-hint">${icon('info', 13)} 由 Hub 直接管理接收端进程，不再依赖 VBS/启动脚本。接收端会占用控制器要求的 443 端口。</p>
    </section>
  </div>

  <section class="panel wired-panel" id="link-wired-panel">
    <div class="wired-icon">${icon('usb', 25, 1.5)}</div>
    <div class="wired-copy">
      <div class="panel-kicker"><span>USB WIRED BRIDGE</span></div>
      <h3>USB 有线桥接</h3>
      <p>无需热点、接收端或代理切换。由 Hub 启动已实测的 <span class="mono">wired_bridge.py</span>，插入 USB 数据线后把 Stadia HID 转成虚拟 Xbox / PS4 手柄。</p>
    </div>
    <div class="wired-status">
      <span class="hotspot-state-chip" id="link-wired-chip"><span class="status-dot tone-idle"></span><span>已停止</span></span>
      <span class="wired-mode mono" id="link-wired-mode">MODE / XBOX</span>
    </div>
    <div class="wired-actions">
      <button class="btn btn-ghost btn-sm" data-link-action="wired-toggle" id="link-wired-toggle">${icon('power', 14)} <span>启动有线桥接</span></button>
      <span class="wired-hint">${icon('info', 12)} 不占 443，可与代理共存</span>
    </div>
  </section>

  <section class="panel provision-panel">
    <div class="provision-layout">
      <div class="provision-copy">
        <div class="panel-kicker"><span>BLE WI-FI PROVISIONING</span></div>
        <h3>把手柄带入这条热点</h3>
        <p>新拆封、重置过或换了热点的 Stadia 手柄需要先通过 BLE 写入 Wi-Fi 凭据。配网成功后，手柄会记住这条热点；以后只需按 Stadia 键唤醒。</p>
        <ol class="provision-steps">
          <li><span class="provision-num">01</span><div><strong>打开手柄的 BLE 设置模式</strong><span>手柄开机后，同时长按 <kbd>Assistant</kbd> + <kbd>Capture</kbd> 约 6 秒，直到出现震动与橙色闪烁灯。</span></div></li>
          <li><span class="provision-num">02</span><div><strong>保持电脑蓝牙开启，靠近手柄</strong><span>Hub 将扫描处于橙灯模式的手柄；不需要在 Windows 设置里手动配对。</span></div></li>
          <li><span class="provision-num">03</span><div><strong>写入当前热点的 SSID 与密码</strong><span>配网完成后长按 Stadia 约 4 秒关机，再短按约 1 秒开机，等待两次短震动与稳定灯。</span></div></li>
        </ol>
      </div>
      <div class="provision-card">
        <div class="provision-target">
          <span class="eyebrow">TARGET NETWORK</span>
          <strong id="link-provision-ssid">—</strong>
          <span id="link-provision-note">先设置并开启上方热点，再开始 BLE 配网。</span>
        </div>
        <button class="btn btn-primary" data-link-action="provision-start" id="link-provision-btn">${icon('bluetooth', 16)} <span>扫描并配网</span></button>
        <div class="provision-progress" id="link-provision-progress" hidden>
          <span class="loader-orbit"></span><span id="link-provision-status">正在扫描橙灯模式的手柄…</span>
        </div>
        <pre class="provision-log" id="link-provision-log" hidden></pre>
        <p class="field-hint">${icon('info', 13)} 配网过程不写入日志；请确保热点已开启且手柄电量充足。首次扫描最长等待约 10 秒。</p>
      </div>
    </div>
  </section>

  <section class="panel link-log-panel">
    <div class="section-head">
      <div><div class="panel-kicker"><span>CONTROL TRACE</span></div><h3>最近操作</h3></div>
      <span class="micro-label">SANITIZED</span>
    </div>
    <div class="link-log-list" id="link-command-log"></div>
  </section>
</div>`;

function nodeState(kind, status, frame) {
  const proxy = status.proxy || {};
  const guard = proxy.guard || {};
  const hotspot = status.link?.hotspot || {};
  const receiver = status.link?.receiver || {};
  if (kind === 'guard') {
    const ok = Boolean(proxy.endpointReachable && proxy.systemProxyEnabled && !proxy.tunEnabled);
    const active = Boolean(guard.active);
    return ok || active
      ? { tone: 'good', state: active ? '保护中' : '可共存', detail: proxy.tunEnabled ? 'TUN 开启' : `系统代理 :${proxy.mixedPort || 7897}` }
      : { tone: proxy.detected ? 'warn' : 'idle', state: proxy.detected ? '待保护' : '未启用', detail: proxy.detected ? '需隔离 TUN 后启动' : '未检测到代理' };
  }
  if (kind === 'hotspot') {
    const on = String(hotspot.state).toLowerCase() === 'on';
    return on
      ? { tone: 'good', state: '运行中', detail: `${hotspot.ssid || '热点'} · ${hotspot.clientCount ?? 0} 客户端` }
      : { tone: 'idle', state: '待开启', detail: hotspot.supported === false ? '当前适配器不支持' : '5GHz · WPA2' };
  }
  if (kind === 'receiver') {
    const on = Boolean(receiver.running && receiver.healthy);
    const controllers = Number(receiver.controllerCount || 0);
    return on
      ? { tone: 'good', state: '在线', detail: controllers > 0 ? `${controllers} 路无线手柄 · :${receiver.port || 8008}` : `等待无线手柄 · :${receiver.port || 8008}` }
      : { tone: receiver.running ? 'warn' : 'idle', state: receiver.running ? '探测中' : '待启动', detail: receiver.running ? '进程已启动，等待 8008' : '由 Hub 直接管理' };
  }
  const connected = frame.connected || status.controller?.connected;
  if (connected) {
    const demo = frame.demo || status.demo;
    return { tone: demo ? 'warn' : 'good', state: demo ? '演示' : '已连接', detail: demo ? '演示遥测中' : status.link?.mode === 'wireless' ? '无线输入已送达' : '有线输入在线' };
  }
  return { tone: 'idle', state: '离线', detail: '长按 Stadia 或插 USB' };
}

function renderNodes(status, frame) {
  for (const kind of ['guard', 'hotspot', 'receiver', 'controller']) {
    const data = nodeState(kind, status, frame);
    const node = document.querySelector(`.pipeline-node[data-node="${kind}"]`);
    if (!node) continue;
    node.classList.toggle('is-good', data.tone === 'good');
    node.classList.toggle('is-warn', data.tone === 'warn');
    node.classList.toggle('is-demo', kind === 'controller' && (frame.demo || status.demo));
    const detail = node.querySelector(`[data-node-detail="${kind}"]`);
    const state = node.querySelector(`[data-node-state="${kind}"]`);
    const dot = node.querySelector('.node-state .status-dot');
    if (detail) detail.textContent = data.detail;
    if (state) state.textContent = data.state;
    if (dot) dot.className = `status-dot tone-${data.tone === 'good' ? 'good' : data.tone === 'warn' ? 'warn' : 'idle'}`;
  }
}

function renderGuard(status) {
  const proxy = status.proxy || {};
  const guard = proxy.guard || {};
  const ok = Boolean(proxy.endpointReachable && proxy.systemProxyEnabled && !proxy.tunEnabled);
  const active = Boolean(guard.active);
  const panel = document.getElementById('link-coexist-panel');
  panel?.classList.toggle('is-ok', ok || active);
  panel?.classList.toggle('is-warn', Boolean(proxy.detected) && !ok && !active);
  const badge = document.getElementById('link-guard-badge');
  if (badge) {
    badge.textContent = active ? (guard.pausedTun ? '保护中 · TUN 已暂停' : '保护中') : ok ? '可共存' : proxy.detected ? '需要保护' : '未检测';
    badge.className = `badge ${active || ok ? 'badge-good' : proxy.detected ? 'badge-warn' : ''}`;
  }
  const set = (id, text) => {
    const n = document.getElementById(id);
    if (n) n.textContent = text;
  };
  set('link-guard-product', proxy.product || '未检测到 Clash Verge');
  set('link-guard-system', proxy.systemProxyEnabled ? `ON 127.0.0.1:${proxy.mixedPort || 7897}` : 'OFF');
  set('link-guard-tun', proxy.tunEnabled ? 'ON · 需要隔离' : 'OFF');
  set('link-guard-state', active ? (guard.pausedTun ? 'ACTIVE / TUN PAUSED' : 'ACTIVE') : ok ? 'READY' : 'STANDBY');
  const title = document.getElementById('link-guard-title');
  const desc = document.getElementById('link-guard-desc');
  if (title) title.textContent = active ? '代理共存保护已接管' : ok ? '系统代理路径可用' : proxy.tunEnabled ? 'TUN 与热点冲突风险' : proxy.detected ? '系统代理未就绪' : '未检测到本地代理';
  if (desc) {
    desc.textContent = active
      ? guard.message || 'TUN 已暂停，系统代理保持在线。关闭无线模式后，Hub 会恢复原来的 TUN 状态。'
      : ok
        ? '当前 TUN 已关闭且系统代理可用，可以直接启动无线链路；请让 Hub 管理切换，避免手动改回 TUN。'
        : proxy.tunEnabled
          ? '当前 TUN 开启。点击“启用保护”将暂停 TUN 并保留系统代理；恢复 TUN 前必须先关闭热点。'
          : proxy.detected
            ? '检测到代理软件，但 127.0.0.1 端口或系统代理不可用。请先确定 Clash Verge 正常运行。'
            : '未检测到 Clash Verge；你仍可使用无线手柄，但系统代理不会被自动管理。';
  }
}

function renderHotspot(status) {
  const hotspot = status.link?.hotspot || {};
  const on = String(hotspot.state).toLowerCase() === 'on';
  const chip = document.getElementById('link-hotspot-chip');
  if (chip) {
    chip.className = `hotspot-state-chip ${on ? 'is-on' : ''}`;
    chip.innerHTML = `<span class="status-dot tone-${on ? 'good' : 'idle'}"></span><span>${on ? '运行中' : hotspot.supported === false ? '不可用' : '已关闭'}</span>`;
  }
  const set = (id, text) => {
    const n = document.getElementById(id);
    if (n) n.textContent = text;
  };
  set('link-hotspot-ssid', hotspot.ssid || '—');
  set('link-hotspot-band', hotspot.band || '5GHz');
  set('link-hotspot-clients', `${hotspot.clientCount ?? 0} 客户端`);
  const ssidInput = document.getElementById('link-ssid-input');
  if (ssidInput && !ssidInput.dataset.dirty && hotspot.ssid) ssidInput.value = hotspot.ssid;
  const toggle = document.querySelector('#link-hotspot-toggle span');
  if (toggle) toggle.textContent = on ? '关闭热点' : '开启热点';
  const provSsid = document.getElementById('link-provision-ssid');
  if (provSsid) provSsid.textContent = hotspot.ssid || '未配置';
  const provNote = document.getElementById('link-provision-note');
  if (provNote) {
    provNote.textContent = on
      ? `热点 ${hotspot.ssid || '—'} 已在广播，可开始 BLE 配网。`
      : '先设置并开启上方热点，再开始 BLE 配网。';
  }
}

function renderReceiver(status) {
  const r = status.link?.receiver || {};
  const online = Boolean(r.running && r.healthy);
  const chip = document.getElementById('link-receiver-chip');
  if (chip) {
    chip.className = `hotspot-state-chip ${online ? 'is-on' : ''}`;
    chip.innerHTML = `<span class="status-dot tone-${online ? 'good' : r.running ? 'warn' : 'idle'}"></span><span>${online ? '在线' : r.running ? '探测中' : '已停止'}</span>`;
  }
  const state = document.getElementById('link-receiver-state');
  const detail = document.getElementById('link-receiver-detail');
  const controllers = Number(r.controllerCount || 0);
  const clients = Number(status.link?.hotspot?.clientCount || 0);
  const hint = document.getElementById('link-handshake-hint');
  if (hint) {
    const showHint = online && controllers === 0 && clients > 0;
    hint.hidden = !showHint;
    const hintText = document.getElementById('link-handshake-text');
    if (hintText && showHint) {
      hintText.textContent = `热点已看到 ${clients} 个 Wi-Fi 客户端（${status.link?.hotspot?.ssid || '—'}），但接收端 controllers=0。若握手刚启动或刚重启过 Hub，请完整断电重启一次：长按 Stadia 约 4 秒到灯灭 → 等 3–5 秒 → 短按 1–2 秒到第一次震动 → 等 20–30 秒。成功后显示 N CTRL ≥ 1。`;
    }
  }
  if (state) state.textContent = online
    ? (controllers > 0 ? `接收端在线 · 已接入 ${controllers} 路无线手柄` : clients > 0 ? `Wi-Fi 已关联 ${clients} 个客户端 · 等待 Stadia 握手` : '接收端在线，尚未接入无线手柄')
    : r.running ? '进程已启动，正在等待控制端口…' : '接收端已停止';
  if (detail) detail.textContent = online
    ? (controllers > 0
      ? `Stadiacast v${r.version || '1.4.0'} · ${controllers} 控制器 / ${r.gamepadCount ?? 0} 虚拟手柄 · :${r.port || 8008}`
      : `Stadiacast v${r.version || '1.4.0'} · 控制面就绪；等待控制器连接（controllers=0）`)
    : '本地 DNS + HTTPS + WebRTC → ViGEm 虚拟 Xbox';
  const set = (id, text) => {
    const n = document.getElementById(id);
    if (n) n.textContent = text;
  };
  set('link-receiver-version', r.version ? `v${r.version}` : '—');
  set('link-receiver-slot', r.running && r.healthy ? `${controllers} CTRL · ${r.gamepadCount ?? 0} PAD` : '—');
  const toggle = document.querySelector('#link-receiver-toggle span');
  if (toggle) toggle.textContent = r.running ? '停止接收端' : '启动接收端';
}

function renderWired(status) {
  const wired = status.link?.wiredBridge || { running: false, mode: status.controller?.source === 'xinput' ? 'xbox' : 'xbox' };
  const chip = document.getElementById('link-wired-chip');
  if (chip) {
    chip.className = `hotspot-state-chip ${wired.running ? 'is-on' : ''}`;
    chip.innerHTML = `<span class="status-dot tone-${wired.running ? 'good' : 'idle'}"></span><span>${wired.running ? '桥接运行中' : '已停止'}</span>`;
  }
  const mode = document.getElementById('link-wired-mode');
  if (mode) mode.textContent = `MODE / ${String(wired.mode || 'xbox').toUpperCase()}`;
  const toggle = document.querySelector('#link-wired-toggle span');
  if (toggle) toggle.textContent = wired.running ? '停止有线桥接' : '启动有线桥接';
  const panel = document.getElementById('link-wired-panel');
  panel?.classList.toggle('is-on', Boolean(wired.running));
}

function renderPipelineSteps() {
  const steps = getState().ui.linkSteps || {};
  for (const node of document.querySelectorAll('.pipeline-step')) {
    const id = node.dataset.step;
    const state = steps[id] || 'idle';
    node.classList.toggle('is-active', state === 'active');
    node.classList.toggle('is-done', state === 'done');
    node.classList.toggle('is-error', state === 'error');
  }
}

function renderCommandLog() {
  const list = document.getElementById('link-command-log');
  if (!list) return;
  const log = getState().ui.commandLog || [];
  if (!log.length) {
    list.innerHTML = `<div class="event-empty"><span class="event-empty-orb"></span><span>尚无操作记录。所有网络动作会按顺序记录在这里。</span></div>`;
    return;
  }
  list.innerHTML = log
    .slice(0, 6)
    .map((entry) => `<div class="link-log-row"><span class="mono">${localTime(entry.at)}</span><span class="status-dot tone-${entry.tone === 'error' ? 'warn' : entry.tone === 'success' ? 'good' : 'idle'}"></span><span>${escapeHtml(entry.text)}</span><span class="link-log-result">${escapeHtml(entry.detail || '')}</span></div>`)
    .join('');
}

async function refresh() {
  try {
    const status = await api.status();
    setStatus(status);
    return status;
  } catch (error) {
    toast('无法刷新状态', { tone: 'error', detail: error?.message });
    return null;
  }
}

function logAction(text, tone = 'info', detail = '') {
  pushCommandLog({ text, tone, detail });
  renderCommandLog();
}

function setSteps(steps) {
  // Store only the structural state; command log is separate and append-only.
  const current = getState();
  // Mutating via store.setState is avoided for transient orchestration state;
  // use a simple custom event on the page root so other modules stay isolated.
  const ev = new CustomEvent('stadia:link-steps', { detail: steps });
  document.dispatchEvent(ev);
}

function showHandshakeDiagnosis(ctx, result) {
  const mark = (status) => (status === 'pass' ? '✓' : status === 'warn' ? '!' : status === 'fail' ? '✕' : '·');
  const toneClass = (status) => (status === 'pass' ? 'pass' : status === 'warn' ? 'warn' : status === 'fail' ? 'fail' : 'info');
  const checks = (result?.checks || []).map((check) => `<div class="handshake-check handshake-check-${toneClass(check.status)}">
      <span class="handshake-check-mark">${mark(check.status)}</span>
      <div><strong>${escapeHtml(check.label || check.id || '')}</strong><span>${escapeHtml(check.detail || '')}</span></div>
    </div>`).join('');
  const timeline = `<div class="handshake-meta">
      <span>客户端 <b>${result.clientCount ?? 0}</b></span>
      <span>控制器 <b>${result.controllerCount ?? 0}</b></span>
      <span>游戏手柄 <b>${result.gamepadCount ?? 0}</b></span>
      <span>手柄 DNS 查询 <b>${result.fromControllerQueries ?? 0}</b></span>
    </div>`;
  ctx.openModal({
    eyebrow: 'HANDSHAKE DIAGNOSTICS',
    title: '无线握手自检',
    tone: result?.verdict === 'ok' ? 'default' : 'warn',
    body: `<p class="handshake-summary">${escapeHtml(result?.summary || '诊断完成')}</p>
      ${timeline}
      <div class="handshake-checks">${checks}</div>
      <p class="modal-callout">${escapeHtml(result?.advice || '')}</p>`,
    actions: `<button class="btn btn-primary" data-modal-close>知道了</button>`,
  });
}

export async function mountLink(root, ctx) {
  root.innerHTML = TEMPLATE;
  let disposed = false;
  let busy = false;
  let lastFrame = getFrame();
  const unsubs = [];
  let steps = {};

  function paintSteps(next) {
    steps = { ...steps, ...next };
    for (const node of root.querySelectorAll('.pipeline-step')) {
      const state = steps[node.dataset.step] || 'idle';
      node.classList.toggle('is-active', state === 'active');
      node.classList.toggle('is-done', state === 'done');
      node.classList.toggle('is-error', state === 'error');
      const dot = node.querySelector('.step-dot');
      if (dot) dot.textContent = state === 'done' ? '✓' : state === 'error' ? '!' : '';
    }
  }

  function paintFromState() {
    if (disposed) return;
    const state = getState();
    renderGuard(state.status);
    renderHotspot(state.status);
    renderReceiver(state.status);
    renderWired(state.status);
    renderNodes(state.status, lastFrame);
    renderCommandLog();
  }

  unsubs.push(
    subscribe((state) => {
      paintFromState();
    })
  );
  unsubs.push(
    subscribeTelemetry((frame) => {
      lastFrame = frame;
      if (disposed) return;
      renderNodes(getState().status, frame);
    })
  );

  const onInput = (event) => {
    if (event.target.id === 'link-ssid-input') {
      event.target.dataset.dirty = '1';
    }
  };
  root.addEventListener('input', onInput);
  unsubs.push(() => root.removeEventListener('input', onInput));

  // Windows keeps the old client-DNS binding after the tethering service has
  // been cycled by Hub's normal stop/start. Resetting icssvc (once per start,
  // with a UAC prompt) is the empirically proven repair: keep the receiver
  // alive, let the helper restart icssvc + reset adapter DNS, then start the
  // hotspot again. See docs/VERIFICATION.md §1.24.
  async function resetIcsWithUac(label = '重置 Windows 热点服务（icssvc）+ 清理热点适配器 DNS') {
    logAction(label + '（需要 UAC 授权）');
    toast('需要管理员授权（UAC）', {
      tone: 'info',
      detail: '请在弹出的 Windows 窗口中点「是」。接收端保持在线，热点会短暂关闭后重新开启。',
    });
    try {
      const result = await api.hotspotResetIcs();
      logAction('Windows 热点服务已重置', 'success', result?.message || '');
      return true;
    } catch (error) {
      logAction('热点服务重置未完成', 'error', error?.message || '');
      toast('未能重置 Windows 热点服务', {
        tone: 'warn',
        detail: `${error?.message || ''} 将继续普通启动，客户端 DNS 可能不生效；请再点一次并允许 UAC。`,
      });
      return false;
    }
  }

  async function runAction(action, trigger) {
    if (busy) return;
    const state = getState();
    const status = state.status;
    const hotspot = status.link?.hotspot || {};
    const hotspotOn = String(hotspot.state).toLowerCase() === 'on';
    const receiver = status.link?.receiver || {};

    if (action === 'toggle-password') {
      const input = document.getElementById('link-password-input');
      if (input) {
        input.type = input.type === 'password' ? 'text' : 'password';
        if (trigger) trigger.innerHTML = icon(input.type === 'password' ? 'eye' : 'eyeOff', 15);
      }
      return;
    }
    if (action === 'refresh') {
      await refresh();
      toast('状态已刷新', { tone: 'success' });
      return;
    }
    if (action === 'guard-enable') {
      busy = true;
      logAction('启用代理共存保护');
      try {
        const result = await api.proxyGuardEnable();
        logAction('代理共存保护已启用', 'success', result?.message || '');
        toast('代理共存保护已启用', { tone: 'success', detail: 'TUN 已隔离；系统代理保持在线。' });
        await refresh();
      } catch (error) {
        logAction('启用共存保护失败', 'error', error?.message || '');
        toast('未能启用共存保护', { tone: 'error', detail: error?.message });
      } finally {
        busy = false;
      }
      return;
    }
    if (action === 'guard-disable') {
      busy = true;
      logAction('恢复代理原模式');
      try {
        const result = await api.proxyGuardDisable();
        logAction('恢复原代理模式', 'success', result?.message || '');
        toast('代理原模式已恢复', { tone: 'success', detail: result?.message || 'TUN 状态已还原。' });
        await refresh();
      } catch (error) {
        logAction('恢复原代理模式失败', 'error', error?.message || '');
        toast('未能恢复原代理模式', { tone: 'error', detail: error?.message });
      } finally {
        busy = false;
      }
      return;
    }
    if (action === 'hotspot-toggle') {
      busy = true;
      try {
        if (hotspotOn) {
          logAction('关闭 Windows 移动热点');
          await api.hotspotStop();
          logAction('热点已关闭', 'success');
        } else {
          // Enable the coexistence guard before hotspot start. Even when TUN is
          // already off, engaging the guard records the safe system-proxy state
          // so the session can be restored deterministically on exit.
          if (!state.status.proxy?.guard?.active) {
            logAction(state.status.proxy?.tunEnabled ? '检测到 TUN，先启用共存保护' : '先启用共存保护并记录当前代理状态');
            await api.proxyGuardEnable();
            logAction('共存保护已启用，系统代理保持在线', 'success');
          }
          // Archive-verified ordering: DNS helper must be listening before the
          // hotspot comes up. If the receiver is not ready, start it first.
          if (!(receiver.running && receiver.healthy)) {
            logAction('先启动 Stadiacast，确保 DNS helper 已绑定');
            await api.receiverStart();
            logAction('接收端已启动', 'success');
            await new Promise((resolve) => setTimeout(resolve, 2600));
          }
          logAction('重置 Windows 热点服务以刷新客户端 DNS 路径（需要 UAC）');
          const manualIcsOk = await resetIcsWithUac();
          if (!manualIcsOk) logAction('继续普通开启热点（客户端 DNS 可能不生效）', 'error');
          logAction('开启 5GHz Windows 热点');
          await api.hotspotStart();
          logAction('热点已开启', 'success');
          toast('5GHz 热点已开启', { tone: 'success', detail: '代理继续通过系统代理工作。' });
        }
        await refresh();
      } catch (error) {
        logAction('热点操作失败', 'error', error?.message || '');
        toast('热点操作失败', { tone: 'error', detail: error?.message });
      } finally {
        busy = false;
      }
      return;
    }
    if (action === 'handshake-check') {
      busy = true;
      const checkBtn = document.getElementById('link-handshake-check');
      if (checkBtn) checkBtn.disabled = true;
      try {
        logAction('运行无线握手自检（只读）');
        const result = await api.handshakeDiagnose();
        logAction('握手自检完成', result?.verdict === 'ok' ? 'success' : 'info', result?.summary || '');
        showHandshakeDiagnosis(ctx, result);
      } catch (error) {
        logAction('握手自检失败', 'error', error?.message || '');
        toast('握手自检失败', { tone: 'error', detail: error?.message });
      } finally {
        busy = false;
        if (checkBtn) checkBtn.disabled = false;
      }
      return;
    }
    if (action === 'repair-wireless' || action === 'hotspot-rebind') {
      busy = true;
      const repairBtn = document.getElementById('link-hotspot-repair');
      const legacyRebindBtn = document.getElementById('link-hotspot-rebind');
      if (repairBtn) repairBtn.disabled = true;
      if (legacyRebindBtn) legacyRebindBtn.disabled = true;
      try {
        if (!(receiver.running && receiver.healthy)) {
          logAction('修复无线 DNS 失败：接收端未就绪', 'error');
          toast('接收端未就绪', { tone: 'warn', detail: '请先点击「启动无线链路」，再使用「修复无线 DNS（UAC）」。' });
          return;
        }
        const resetOk = await resetIcsWithUac('修复无线 DNS：重置 Windows 热点服务（icssvc）');
        if (!resetOk) return;
        const afterReset = await refresh();
        if (String(afterReset?.link?.hotspot?.state || '').toLowerCase() !== 'on') {
          logAction('重新开启 5GHz 热点');
          await api.hotspotStart();
          logAction('热点已重新开启', 'success');
        }
        await refresh();
        toast('无线 DNS 已修复 · 请完整断电重启手柄', {
          tone: 'success',
          detail: '长按 Stadia 约 4 秒关机 → 等 3–5 秒 → 短按 1–2 秒到第一次震动 → 等 20–30 秒。',
        });
      } catch (error) {
        logAction('修复无线 DNS 失败', 'error', error?.message || '');
        toast('修复无线 DNS 失败', { tone: 'error', detail: error?.message });
      } finally {
        busy = false;
        if (repairBtn) repairBtn.disabled = false;
        if (legacyRebindBtn) legacyRebindBtn.disabled = false;
      }
      return;
    }
    if (action === 'receiver-toggle') {
      busy = true;
      try {
        if (receiver.running) {
          logAction('停止 Stadiacast 接收端');
          await api.receiverStop();
          logAction('接收端已停止', 'success');
        } else {
          logAction('启动 Stadiacast 接收端');
          await api.receiverStart();
          logAction('接收端已启动，等待控制端口', 'success');
          if (hotspotOn) {
            // Never leave the receiver freshly started behind an already-On
            // hotspot: reset icssvc (not just hotspot) while keeping the
            // receiver alive, then restart the hotspot.
            logAction('等待 2.5 秒让 DNS sink 完成 UDP 53 绑定（与归档启动顺序一致）');
            await new Promise((resolve) => setTimeout(resolve, 2600));
            const icsOk = await resetIcsWithUac('接收端已启动：重置 Windows 热点服务以刷新客户端 DNS 路径');
            if (icsOk) {
              const afterReset = await refresh();
              if (String(afterReset?.link?.hotspot?.state || '').toLowerCase() !== 'on') {
                logAction('重新开启 5GHz 热点');
                await api.hotspotStart();
                logAction('热点已重新开启', 'success');
              }
              toast('接收端已启动 · 热点服务已重置', {
                tone: 'success',
                detail: '请完整断电重启手柄：长按约 4 秒关机 → 等 3–5 秒 → 短按 1–2 秒到第一次震动 → 等 20–30 秒。',
              });
            } else {
              toast('接收端已启动，但热点服务未重置', {
                tone: 'warn',
                detail: '客户端 DNS 可能不生效；请点「修复无线 DNS（UAC）」并允许弹窗。',
              });
            }
          } else {
            toast('接收端已启动', { tone: 'success', detail: '接下来请开启 5GHz 热点，或直接启动无线链路。' });
          }
        }
        await refresh();
      } catch (error) {
        logAction('接收端操作失败', 'error', error?.message || '');
        toast('接收端操作失败', { tone: 'error', detail: error?.message });
      } finally {
        busy = false;
      }
      return;
    }
    if (action === 'wired-toggle') {
      busy = true;
      const wired = status.link?.wiredBridge || {};
      try {
        if (wired.running) {
          logAction('停止 USB 有线桥接');
          await api.wiredStop();
          logAction('有线桥接已停止', 'success');
        } else {
          logAction('启动 USB 有线桥接');
          const result = await api.wiredStart();
          logAction('有线桥接已启动', 'success');
          toast('USB 有线桥接已启动', { tone: 'success', detail: result?.message || '插入 Stadia 数据线后会创建虚拟手柄。' });
        }
        await refresh();
      } catch (error) {
        logAction('有线桥接操作失败', 'error', error?.message || '');
        toast('有线桥接操作失败', { tone: 'error', detail: error?.message });
      } finally {
        busy = false;
      }
      return;
    }
    if (action === 'provision-start') {
      busy = true;
      const progress = document.getElementById('link-provision-progress');
      const logEl = document.getElementById('link-provision-log');
      const statusEl = document.getElementById('link-provision-status');
      const btn = document.getElementById('link-provision-btn');
      progress?.removeAttribute('hidden');
      logEl?.setAttribute('hidden', '');
      if (btn) btn.disabled = true;
      if (statusEl) statusEl.textContent = '正在扫描处于橙灯 BLE 模式的手柄（约 8 秒）…';
      logAction('开始 BLE Wi-Fi 配网', 'info', hotspot.ssid || '');
      try {
        const result = await api.provision({ ssid: hotspot.ssid || '', password: '' });
        if (statusEl) statusEl.textContent = result?.message || '配网完成';
        if (logEl) {
          logEl.textContent = result?.log || 'SUCCESS';
          logEl.removeAttribute('hidden');
        }
        logAction('BLE 配网完成', 'success', result?.message || '');
        toast('BLE 配网完成 · 还差手柄唤醒', {
          tone: 'success',
          detail: '请长按 Stadia 约 4 秒关机，再短按约 1 秒开机，等待两次短震动与稳定灯。成功标志：接收端 N CTRL ≥ 1。',
        });
        await refresh();
      } catch (error) {
        if (statusEl) statusEl.textContent = error?.message || '配网失败';
        if (logEl) {
          logEl.textContent = error?.message || '配网失败';
          logEl.removeAttribute('hidden');
        }
        logAction('BLE 配网失败', 'error', error?.message || '');
        toast('配网失败', { tone: 'error', detail: error?.message });
      } finally {
        busy = false;
        if (btn) btn.disabled = false;
        progress?.setAttribute('hidden', '');
      }
      return;
    }
    if (action === 'start-wireless') {
      busy = true;
      const btn = trigger;
      if (btn) btn.disabled = true;
      paintSteps({ guard: 'active', hotspot: 'idle', receiver: 'idle', wake: 'idle' });
      try {
        // STEP 1 — protect the proxy before touching any shared network state.
        if (!state.status.proxy?.guard?.active) {
          logAction('步骤 1/3 · 启用共存保护');
          await api.proxyGuardEnable();
          logAction(state.status.proxy?.tunEnabled ? 'TUN 已暂停，系统代理保留' : '共存保护已启用，系统代理保留', 'success');
        } else {
          logAction('步骤 1/3 · 共存保护已经启用');
        }
        paintSteps({ guard: 'done', hotspot: 'active' });

        paintSteps({ guard: 'done', receiver: 'active' });

        // STEP 2 — receiver must own the DNS sink *before* the hotspot appears.
        // If a hotspot is already up but the receiver is not, cycle the hotspot
        // off so the proven bind order can be rebuilt from a clean state.
        const receiverReadyBefore = receiver.running && receiver.healthy;
        let icsResetOk = false;
        let icsResetAttempted = false;
        // Both already running: restarting only the hotspot is NOT enough on
        // this Windows build (proved 01:15). Reset icssvc while preserving the
        // receiver, then restart the hotspot below.
        if (hotspotOn && receiverReadyBefore) {
          logAction('接收端与热点均已运行：重建热点服务以刷新客户端 DNS 路径（接收端保持在线）');
          icsResetAttempted = true;
          icsResetOk = await resetIcsWithUac();
        }
        if (hotspotOn && !receiverReadyBefore) {
          logAction('检测到热点已开而接收端未就绪：先关闭热点以重建 DNS 绑定顺序');
          await api.hotspotStop();
          logAction('旧热点已关闭', 'success');
        }
        if (!receiverReadyBefore) {
          logAction('步骤 2/3 · 启动 Stadiacast 接收端（绑定 53/443/8008）');
          await api.receiverStart();
          logAction('接收端已启动，等待控制端口', 'success');
          // Archive launch order: start receiver, wait 2.5s for the DNS sink
          // to bind, then start/rebind the hotspot so ICS uses that sink.
          logAction('等待 2.5 秒让 DNS sink 完成 UDP 53 绑定（与归档启动顺序一致）');
          await new Promise((resolve) => setTimeout(resolve, 2600));
        } else {
          logAction('步骤 2/3 · 接收端已经在线');
        }
        paintSteps({ receiver: 'done', hotspot: 'active' });

        // Any fresh receiver (or a hotspot we are about to start) needs the
        // tethering service reset first; otherwise controller DNS never reaches
        // the new DNS sink (see VERIFICATION §1.24).
        if (!icsResetAttempted) {
          icsResetAttempted = true;
          icsResetOk = await resetIcsWithUac();
        }

        // STEP 3 — hotspot last. Starting it now binds ICS/DNS to the helper
        // that is already listening. Re-check fresh state first.
        const freshAfterReceiver = await refresh();
        const hotspotNowOn = String(freshAfterReceiver?.link?.hotspot?.state || '').toLowerCase() === 'on';
        if (!hotspotNowOn) {
          logAction('步骤 3/3 · 开启 5GHz 热点');
          await api.hotspotStart();
          logAction('5GHz 热点已开启', 'success');
        } else {
          logAction(icsResetOk ? '步骤 3/3 · 热点服务已重建并在运行' : '步骤 3/3 · 热点已经在运行（ICS 未重置）');
        }
        paintSteps({ hotspot: 'done', wake: 'active' });
        await refresh();
        if (icsResetOk) {
          toast('无线链路已就绪 · 热点服务已重置', {
            tone: 'success',
            detail: '客户端 DNS 路径已刷新，接收端未重启。请对控制器做完整断电重启：长按 Stadia 约 4 秒关机 → 等 3–5 秒 → 短按 1–2 秒到第一次震动，等 20–30 秒；不要只短按。',
          });
          logAction('等待手柄唤醒', 'info', 'ICS 已重置；请完整断电重启手柄，等待握手');
        } else {
          toast('无线链路已启动（ICS 未重置）', {
            tone: 'warn',
            detail: 'UAC 未完成，客户端 DNS 可能仍不生效；请再点一次「启动无线链路」并允许 UAC，或点「修复无线 DNS（UAC）」。',
          });
          logAction('等待手柄唤醒', 'warn', 'ICS 未重置；若 controllers 一直为 0，请点修复无线 DNS');
        }
      } catch (error) {
        const failed = steps;
        for (const key of ['guard', 'hotspot', 'receiver', 'wake']) {
          if (failed[key] === 'active') paintSteps({ [key]: 'error' });
        }
        logAction('无线链路启动中断', 'error', error?.message || '');
        toast('无线链路启动中断', { tone: 'error', detail: `${error?.message || '请检查连接中心状态。'} 已完成的步骤不会继续叠加。` });
        await refresh();
      } finally {
        busy = false;
        if (btn) btn.disabled = false;
      }
      return;
    }
    if (action === 'stop-wireless') {
      busy = true;
      if (trigger) trigger.disabled = true;
      try {
        logAction('停止无线链路');
        if (receiver.running) {
          await api.receiverStop();
          logAction('接收端已停止', 'success');
        }
        const fresh = await refresh();
        if (String(fresh?.link?.hotspot?.state || '').toLowerCase() === 'on') {
          await api.hotspotStop();
          logAction('热点已关闭', 'success');
        }
        if (fresh?.proxy?.guard?.active) {
          await api.proxyGuardDisable();
          logAction('原代理模式已恢复', 'success');
        }
        paintSteps({ guard: 'idle', hotspot: 'idle', receiver: 'idle', wake: 'idle' });
        await refresh();
        toast('无线链路已停止', { tone: 'success', detail: '接收端、热点与代理保护均已收束。' });
      } catch (error) {
        logAction('停止无线链路失败', 'error', error?.message || '');
        toast('停止链路时出错', { tone: 'error', detail: error?.message });
      } finally {
        busy = false;
        if (trigger) trigger.disabled = false;
      }
    }
  }

  async function onSubmit(event) {
    if (event.target.id !== 'link-hotspot-form') return;
    event.preventDefault();
    if (busy) return;
    busy = true;
    const ssid = (document.getElementById('link-ssid-input')?.value || '').trim();
    const password = document.getElementById('link-password-input')?.value || '';
    if (ssid.length < 1 || ssid.length > 32) {
      busy = false;
      toast('热点名称长度需要为 1–32 个字符', { tone: 'warn' });
      return;
    }
    if (password && password.length < 8) {
      busy = false;
      toast('WPA2 密码至少需要 8 位', { tone: 'warn' });
      return;
    }
    try {
      logAction('应用热点配置', 'info', ssid);
      const result = await api.hotspotConfigure(password ? { ssid, password } : { ssid });
      logAction('热点配置已应用', 'success', result?.message || '');
      const passInput = document.getElementById('link-password-input');
      if (passInput) passInput.value = '';
      toast('热点配置已应用', { tone: 'success', detail: '新配置将在下一次开启热点时生效。' });
      await refresh();
      const status = getState().status;
      const on = String(status.link?.hotspot?.state || '').toLowerCase() === 'on';
      if (on && !status.proxy?.tunEnabled) {
        toast('热点正在使用新配置', { tone: 'success', detail: '如刚修改过密码，请在下方重新做一次 BLE 配网。' });
      }
    } catch (error) {
      logAction('应用热点配置失败', 'error', error?.message || '');
      toast('应用热点配置失败', { tone: 'error', detail: error?.message });
    } finally {
      busy = false;
    }
  }

  root.addEventListener('submit', onSubmit);
  unsubs.push(() => root.removeEventListener('submit', onSubmit));

  function onClick(event) {
    const el = event.target.closest('[data-link-action]');
    if (!el) return;
    runAction(el.dataset.linkAction, el);
  }
  root.addEventListener('click', onClick);
  unsubs.push(() => root.removeEventListener('click', onClick));

  paintFromState();
  paintSteps({});
  await refresh();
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
