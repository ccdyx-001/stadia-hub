import { icon, brandMark } from './core/icons.js';
import { ROUTES, navigationMarkup, routeFromHash, navigate } from './core/router.js';
import {
  getState,
  setState,
  setStatus,
  setSettings,
  setBackendOnline,
  setStreamState,
  setUi,
  setFirmware,
  subscribe,
  toast,
  dismissToast,
} from './core/store.js';
import { ingestTelemetry } from './core/telemetry.js';
import { api, openEventStream, isMissingCapability } from './core/api.js';
import { icon as renderIcon } from './core/icons.js';

import { mountOverview } from './features/overview.js';
import { mountLink } from './features/link.js';
import { mountLab } from './features/lab.js';
import { mountFirmware } from './features/firmware.js';
import { mountSettings } from './features/settings.js';

const PAGE_MODULES = {
  overview: mountOverview,
  link: mountLink,
  lab: mountLab,
  firmware: mountFirmware,
  settings: mountSettings,
};

const appEl = document.getElementById('app');
let currentPage = null;
let currentRouteId = null;
let streamDisposer = null;
let statusTimer = null;
let toastRenderQueued = false;

appEl.innerHTML = `
  <div class="ambient" aria-hidden="true">
    <div class="ambient-orb orb-cyan"></div>
    <div class="ambient-orb orb-violet"></div>
    <div class="ambient-orb orb-amber"></div>
    <div class="ambient-grid"></div>
    <div class="ambient-grain"></div>
    <div class="ambient-cursor"></div>
  </div>
  <div class="shell">
    <aside class="sidebar">
      <div class="brand-row">
        <div class="brand-logo">${brandMark(44)}</div>
        <div class="brand-copy">
          <div class="brand-name">STADIA <span>HUB</span></div>
          <div class="brand-sub">CONTROLLER COMMAND DECK</div>
        </div>
      </div>
      <div class="side-rule"></div>
      <div class="side-label"><span>WORKSPACE</span><span class="side-label-count">05</span></div>
      <nav class="nav" aria-label="主导航">${navigationMarkup()}</nav>
      <div class="side-label side-label-second"><span>COEXISTENCE GUARD</span><span class="live-tick"></span></div>
      <div class="shield-mini" id="shield-mini"></div>
      <div class="side-spacer"></div>
      <div class="side-foot">
        <div class="side-foot-row"><span class="mono">SH//0.5.1</span><span>LOCAL-FIRST</span></div>
        <div class="side-foot-hint">所有控制面都在本机闭环</div>
      </div>
    </aside>
    <section class="workspace">
      <header class="topbar" id="topbar">
        <div class="topbar-heading">
          <div class="topbar-eyebrow"><span class="eyebrow-line"></span><span id="page-eyebrow">MISSION CONTROL</span><span class="eyebrow-index" id="page-index">01</span></div>
          <h1 id="page-title">主控台</h1>
          <p id="page-subtitle">手柄、链路与代理共存的实时作战视图</p>
        </div>
        <div class="topbar-right">
          <div class="status-pills" id="status-pills"></div>
          <div class="window-controls" aria-label="窗口控制">
            <button class="window-btn" data-window-action="minimize" aria-label="最小化">${icon('minimize', 16, 1.9)}</button>
            <button class="window-btn" data-window-action="maximize" aria-label="最大化">${icon('maximize', 14, 1.8)}</button>
            <button class="window-btn window-btn-close" data-window-action="close" aria-label="关闭">${icon('close', 15, 1.9)}</button>
          </div>
        </div>
      </header>
      <main class="page-view" id="page-view" tabindex="-1"></main>
    </section>
  </div>
  <div class="toast-stack" id="toast-stack" role="status" aria-live="polite"></div>
  <div id="modal-root"></div>
  <div class="boot-screen" id="boot-screen" aria-hidden="true">
    <div class="boot-mark">${brandMark(74)}</div>
    <div class="boot-name">STADIA HUB</div>
    <div class="boot-line"><span></span></div>
    <div class="boot-caption">INITIALIZING LOCAL CONTROL PLANE</div>
  </div>
`;

const el = {
  topbar: document.getElementById('topbar'),
  title: document.getElementById('page-title'),
  eyebrow: document.getElementById('page-eyebrow'),
  index: document.getElementById('page-index'),
  subtitle: document.getElementById('page-subtitle'),
  pills: document.getElementById('status-pills'),
  shield: document.getElementById('shield-mini'),
  view: document.getElementById('page-view'),
  toastStack: document.getElementById('toast-stack'),
  modal: document.getElementById('modal-root'),
  boot: document.getElementById('boot-screen'),
};

function renderPills(state) {
  const { status } = state;
  const online = state.backendOnline;
  const proxy = status.proxy || {};
  const hotspot = status.link?.hotspot || {};
  const receiver = status.link?.receiver || {};
  const proxyOk = online && proxy.endpointReachable && proxy.systemProxyEnabled;
  const proxyLabel = proxyOk ? (proxy.tunEnabled ? 'TUN 模式' : '系统代理') : proxy.detected ? '需检查' : '未检测';
  const hotspotOn = String(hotspot.state).toLowerCase() === 'on';
  const receiverOk = receiver.running && receiver.healthy;
  const items = [
    {
      id: 'proxy',
      icon: proxyOk ? 'shield' : 'shieldOff',
      label: '代理链路',
      value: proxyLabel,
      tone: proxyOk ? 'green' : 'muted',
    },
    {
      id: 'hotspot',
      icon: 'wifi',
      label: '移动热点',
      value: hotspotOn ? '运行中' : '关闭',
      tone: hotspotOn ? 'cyan' : 'muted',
    },
    {
      id: 'receiver',
      icon: 'radio',
      label: '接收端',
      value: receiverOk ? '在线' : receiver.running ? '检测中' : '待机',
      tone: receiverOk ? 'green' : 'muted',
    },
  ];
  el.pills.innerHTML = items
    .map(
      (item) => `
      <div class="status-pill tone-${item.tone}" data-pill="${item.id}" title="${item.label}：${item.value}">
        <span class="pill-icon">${icon(item.icon, 14, 1.8)}</span>
        <span class="pill-copy"><b>${item.label}</b><span>${item.value}</span></span>
        <span class="pill-dot"></span>
      </div>`
    )
    .join('');
}

function renderShieldMini(state) {
  const { status, streamState } = state;
  const proxy = status.proxy || {};
  const online = state.backendOnline;
  const guardOn = online && proxy.systemProxyEnabled && proxy.endpointReachable && !proxy.tunEnabled;
  const title = guardOn ? '代理共存已保护' : online ? '代理状态待确认' : '正在连接本地服务';
  const detail = guardOn
    ? `系统代理 :${proxy.mixedPort || 7897} · TUN 已隔离`
    : online
      ? proxy.tunEnabled
        ? 'TUN 开启 · 建议先启用共存保护'
        : '未检测到可用的系统代理'
      : '保持冷静，引擎正在重新连接';
  el.shield.innerHTML = `
    <div class="shield-mini-top">
      <div class="shield-orb ${guardOn ? 'is-good' : 'is-warn'}">${icon(guardOn ? 'shield' : 'shieldOff', 17, 1.7)}</div>
      <div class="shield-mini-copy">
        <strong>${title}</strong>
        <span>${detail}</span>
      </div>
    </div>
    <div class="shield-mini-meter"><span style="width:${guardOn ? 100 : proxy.endpointReachable ? 64 : 22}%"></span></div>
    <div class="shield-mini-foot"><span><span class="status-dot tone-${guardOn ? 'green' : 'muted'}"></span>${online ? 'ENGINE ONLINE' : 'RECONNECTING'}</span><span>${streamState.toUpperCase()}</span></div>
  `;
}

function updateChrome(state) {
  const route = ROUTES.find((r) => r.id === state.route) || ROUTES[0];
  el.title.textContent = route.title;
  el.eyebrow.textContent = route.eyebrow;
  el.index.textContent = route.index;
  el.subtitle.textContent = route.subtitle;
  document.title = `${route.title} · Stadia Hub`;
  for (const link of document.querySelectorAll('.nav-item')) {
    const active = link.dataset.nav === route.id;
    link.classList.toggle('is-active', active);
    if (active) link.setAttribute('aria-current', 'page');
    else link.removeAttribute('aria-current');
  }
  renderPills(state);
  renderShieldMini(state);
}

function renderToasts(state) {
  const toasts = state.toasts || [];
  el.toastStack.innerHTML = toasts
    .map((t) => {
      const iconName = t.tone === 'success' ? 'check' : t.tone === 'error' ? 'alert' : t.tone === 'warn' ? 'alert' : 'info';
      return `<div class="toast tone-${t.tone}" data-toast-id="${t.id}">
        <div class="toast-icon">${icon(iconName, 17, 1.8)}</div>
        <div class="toast-copy"><strong>${escape(t.message)}</strong>${t.detail ? `<span>${escape(t.detail)}</span>` : ''}</div>
        <button class="toast-close" data-toast-dismiss="${t.id}" aria-label="关闭提示">${icon('close', 13, 1.8)}</button>
      </div>`;
    })
    .join('');
}

function escape(value) {
  return String(value ?? '')
    .replaceAll('&', '&amp;')
    .replaceAll('<', '&lt;')
    .replaceAll('>', '&gt;')
    .replaceAll('"', '&quot;');
}

function scheduleToastRender() {
  if (toastRenderQueued) return;
  toastRenderQueued = true;
  requestAnimationFrame(() => {
    toastRenderQueued = false;
    renderToasts(getState());
  });
}

let lastRouteId = null;

async function syncRoute() {
  const route = routeFromHash();
  if (route.id !== getState().route) setState({ route: route.id });
  updateChrome(getState());
  if (route.id === currentRouteId) return;
  currentRouteId = route.id;

  if (currentPage?.cleanup) {
    try {
      currentPage.cleanup();
    } catch (error) {
      console.error('[route] cleanup failed', error);
    }
  }
  currentPage = null;

  el.view.classList.remove('page-enter');
  el.view.innerHTML = '';
  // Keep scroll position per navigation intentional and fresh.
  el.view.scrollTop = 0;
  const mount = PAGE_MODULES[route.id] || PAGE_MODULES.overview;
  try {
    currentPage = await mount(el.view, {
      navigate,
      route,
      api,
      toast,
      openModal,
      closeModal,
    });
    if (route.id !== currentRouteId) {
      currentPage?.cleanup?.();
      return;
    }
    el.view.classList.add('page-enter');
    el.view.focus({ preventScroll: true });
  } catch (error) {
    console.error('[route] mount failed', error);
    el.view.innerHTML = `<div class="fatal-panel panel"><div class="fatal-icon">${icon('alert', 28)}</div><h2>这个模块没有正确加载</h2><p>${escape(error?.message || '未知错误')}</p><button class="btn btn-primary" data-action="reload">重新加载</button></div>`;
    el.view.querySelector('[data-action="reload"]')?.addEventListener('click', () => window.location.reload());
  }
}

/* ------------------------------------------------------------------ */
/* Modal helpers shared by feature modules                             */
/* ------------------------------------------------------------------ */

export function openModal({ eyebrow = '', title, body = '', actions = '', tone = 'default', dismissible = true }) {
  el.modal.innerHTML = `<div class="modal-backdrop" data-modal-backdrop>
    <div class="modal panel modal-${tone}" role="dialog" aria-modal="true" aria-label="${escape(title)}">
      <div class="modal-head">
        <div><div class="modal-eyebrow">${escape(eyebrow)}</div><h2>${escape(title)}</h2></div>
        ${dismissible ? `<button class="icon-btn" data-modal-close aria-label="关闭">${icon('close', 18)}</button>` : ''}
      </div>
      <div class="modal-body">${body}</div>
      ${actions ? `<div class="modal-actions">${actions}</div>` : ''}
    </div>
  </div>`;
  const root = el.modal.querySelector('.modal-backdrop');
  root.addEventListener('click', (event) => {
    if (event.target === root && dismissible) closeModal();
    if (event.target.closest('[data-modal-close]')) closeModal();
  });
  const focusable = el.modal.querySelector('button, [href], input, select, textarea');
  focusable?.focus();
  return root;
}

export function closeModal() {
  el.modal.innerHTML = '';
}

/* ------------------------------------------------------------------ */
/* Global listeners                                                    */
/* ------------------------------------------------------------------ */

window.addEventListener('hashchange', () => {
  syncRoute();
});

document.addEventListener('click', (event) => {
  const dismiss = event.target.closest('[data-toast-dismiss]');
  if (dismiss) {
    dismissToast(Number(dismiss.dataset.toastDismiss));
  }
  const winBtn = event.target.closest('[data-window-action]');
  if (winBtn) {
    const action = winBtn.dataset.windowAction;
    try {
      window.chrome?.webview?.postMessage(JSON.stringify({ type: 'window', action }));
    } catch {
      /* browser preview: window controls are decorative */
    }
  }
});

// Window dragging is handled natively by WebView2's NonClientRegion support:
// `.topbar` is marked `app-region: drag` in CSS, while its interactive children
// are `app-region: no-drag`. The browser shell routes drag / double-click to
// the host window, which gives correct DPI and multi-monitor behaviour.

// Very subtle pointer-following ambient light; entirely CSS-driven.
let pointerRaf = 0;
window.addEventListener('pointermove', (event) => {
  if (pointerRaf) return;
  pointerRaf = requestAnimationFrame(() => {
    pointerRaf = 0;
    const x = Math.round((event.clientX / window.innerWidth) * 100);
    const y = Math.round((event.clientY / window.innerHeight) * 100);
    document.documentElement.style.setProperty('--pointer-x', `${x}%`);
    document.documentElement.style.setProperty('--pointer-y', `${y}%`);
  });
});

// Keyboard shortcuts 1–5 jump between modules when not typing.
window.addEventListener('keydown', (event) => {
  if (event.altKey || event.ctrlKey || event.metaKey) return;
  if (document.activeElement?.matches?.('input, textarea, select, [contenteditable]')) return;
  if (event.key >= '1' && event.key <= '5') {
    const route = ROUTES[Number(event.key) - 1];
    if (route) navigate(route.id);
  }
});

/* ------------------------------------------------------------------ */
/* Store subscriptions                                                 */
/* ------------------------------------------------------------------ */

let chromeRaf = 0;
subscribe((state) => {
  if (state.route === lastRouteId) return;
  lastRouteId = state.route;
});

subscribe((state) => {
  if (chromeRaf) return;
  chromeRaf = requestAnimationFrame(() => {
    chromeRaf = 0;
    updateChrome(getState());
    scheduleToastRender();
  });
});

/* ------------------------------------------------------------------ */
/* Boot sequence                                                       */
/* ------------------------------------------------------------------ */

async function loadInitialData() {
  const [statusResult, settingsResult, firmwareResult] = await Promise.allSettled([
    api.status(),
    api.getSettings(),
    api.firmwareLibrary(),
  ]);
  if (statusResult.status === 'fulfilled') {
    setStatus(statusResult.value);
    setBackendOnline(true);
  } else {
    setBackendOnline(false, statusResult.reason?.message || '本地服务未启动');
  }
  if (settingsResult.status === 'fulfilled') setSettings(settingsResult.value);
  if (firmwareResult.status === 'fulfilled') {
    const list = Array.isArray(firmwareResult.value) ? firmwareResult.value : firmwareResult.value?.items || [];
    setFirmware(list);
  }
}

function connectStream() {
  streamDisposer?.();
  streamDisposer = openEventStream({
    onHello(payload) {
      if (payload?.controller) setStatus(payload);
      else if (payload?.status?.controller) setStatus(payload.status);
      setBackendOnline(true);
    },
    onStatus(payload) {
      setStatus(payload);
      setBackendOnline(true);
    },
    onTelemetry(payload) {
      ingestTelemetry(payload);
    },
    onOpen() {
      setBackendOnline(true);
    },
    onError() {
      // Keep the last known status visible but mark the stream as stale.
    },
    onState(state) {
      setStreamState(state);
      if (state === 'live') setBackendOnline(true);
    },
  });
}

async function boot() {
  updateChrome(getState());
  await loadInitialData();
  connectStream();
  await syncRoute();
  // Fallback status refresh keeps slow badges fresh even if SSE is down.
  statusTimer = setInterval(async () => {
    const state = getState();
    if (state.streamState === 'live') return;
    try {
      const status = await api.status();
      setStatus(status);
      setBackendOnline(true);
    } catch {
      setBackendOnline(false);
    }
  }, 4000);
  if (getState().settings.demoMode) {
    // Settings are the source of truth for opt-in demo telemetry.
    api.setDemo(true).catch(() => {});
  }
  setTimeout(() => el.boot?.classList.add('is-hidden'), 420);
  setTimeout(() => el.boot?.remove(), 1300);
}

boot().catch((error) => {
  console.error('[boot] failed', error);
  el.boot?.classList.add('is-hidden');
  setBackendOnline(false, error?.message || '启动失败');
});

// Expose a tiny debugging surface. It is read-only and makes UI diagnostics
// possible without coupling modules to global variables.
window.StadiaHubDebug = {
  state: getState,
  refreshStatus: async () => {
    try {
      setStatus(await api.status());
      setBackendOnline(true);
    } catch (error) {
      setBackendOnline(false, error?.message);
    }
  },
};
