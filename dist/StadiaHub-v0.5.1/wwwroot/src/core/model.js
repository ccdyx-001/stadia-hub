/** Shared data shapes and normalisation. Keeping defaults in one place lets
 *  every feature render safely even while the backend is still booting. */

export const BUTTON_IDS = [
  'a', 'b', 'x', 'y',
  'up', 'down', 'left', 'right',
  'lb', 'rb', 'back', 'start',
  'ls', 'rs', 'guide', 'capture', 'assistant',
];

export const BUTTON_LABELS = {
  a: 'A', b: 'B', x: 'X', y: 'Y',
  up: '↑', down: '↓', left: '←', right: '→',
  lb: 'LB', rb: 'RB', back: 'VIEW', start: 'MENU',
  ls: 'L3', rs: 'R3', guide: 'STADIA',
  capture: 'CAPTURE', assistant: 'ASSISTANT',
};

export function emptyButtons() {
  return Object.fromEntries(BUTTON_IDS.map((id) => [id, false]));
}

export function emptyFrame() {
  return {
    seq: 0,
    timestamp: 0,
    connected: false,
    source: 'none',
    demo: false,
    buttons: emptyButtons(),
    axes: { leftX: 0, leftY: 0, rightX: 0, rightY: 0 },
    triggers: { left: 0, right: 0 },
  };
}

export function normalizeFrame(raw) {
  const empty = emptyFrame();
  if (!raw || typeof raw !== 'object') return empty;
  const buttons = { ...empty.buttons };
  for (const id of BUTTON_IDS) buttons[id] = Boolean(raw.buttons?.[id]);
  return {
    seq: Number.isFinite(Number(raw.seq)) ? Number(raw.seq) : empty.seq,
    timestamp: Number.isFinite(Number(raw.timestamp)) ? Number(raw.timestamp) : empty.timestamp,
    connected: Boolean(raw.connected),
    source: raw.source ?? 'none',
    demo: Boolean(raw.demo),
    buttons,
    axes: {
      leftX: finiteOr(raw.axes?.leftX, 0),
      leftY: finiteOr(raw.axes?.leftY, 0),
      rightX: finiteOr(raw.axes?.rightX, 0),
      rightY: finiteOr(raw.axes?.rightY, 0),
    },
    triggers: {
      left: clampInt(raw.triggers?.left, 0, 255),
      right: clampInt(raw.triggers?.right, 0, 255),
    },
  };
}

function finiteOr(value, fallback) {
  const n = Number(value);
  return Number.isFinite(n) ? n : fallback;
}

function clampInt(value, min, max) {
  return Math.max(min, Math.min(max, Math.round(finiteOr(value, 0))));
}

export function emptyStatus() {
  return {
    timestamp: new Date().toISOString(),
      version: '0.5.1',
    demo: false,
    controller: {
      connected: false,
      source: 'none',
      slot: null,
      name: 'Stadia Controller',
      serial: null,
      batteryPercent: null,
      charging: null,
      firmware: null,
    },
    link: {
      mode: 'offline',
      receiver: { installed: true, running: false, healthy: false, version: null, pid: null, port: 8008, gamepadCount: 0, controllerCount: 0 },
      hotspot: { supported: true, state: 'Off', ssid: '—', band: '5GHz', clientCount: 0, ip: null },
      virtualGamepad: { slot: null, present: false },
      wiredBridge: { running: false, pid: null, mode: 'xbox' },
    },
    proxy: {
      detected: false,
      product: null,
      systemProxyEnabled: false,
      tunEnabled: false,
      mixedPort: 7897,
      endpointReachable: false,
      guard: { state: 'standby', active: false, pausedTun: false, message: '等待检测' },
    },
    drivers: { vigem: null, hidhide: null, vbcable: null },
    features: [],
  };
}

export function normalizeStatus(raw) {
  const base = emptyStatus();
  if (!raw || typeof raw !== 'object') return base;
  return {
    ...base,
    ...raw,
    controller: { ...base.controller, ...(raw.controller || {}) },
    link: {
      ...base.link,
      ...(raw.link || {}),
      receiver: { ...base.link.receiver, ...(raw.link?.receiver || {}) },
      hotspot: { ...base.link.hotspot, ...(raw.link?.hotspot || {}) },
      virtualGamepad: { ...base.link.virtualGamepad, ...(raw.link?.virtualGamepad || {}) },
      wiredBridge: { ...base.link.wiredBridge, ...(raw.link?.wiredBridge || {}) },
    },
    proxy: {
      ...base.proxy,
      ...(raw.proxy || {}),
      guard: { ...base.proxy.guard, ...(raw.proxy?.guard || {}) },
    },
    drivers: { ...base.drivers, ...(raw.drivers || {}) },
    features: Array.isArray(raw.features) ? raw.features : [],
  };
}

export const emptySettings = {
  animations: true,
  demoMode: false,
  preferredGamepadMode: 'xbox',
  telemetryRateHz: 250,
  launchAtLogin: false,
  reduceMotion: false,
};

export function normalizeSettings(raw) {
  return { ...emptySettings, ...(raw && typeof raw === 'object' ? raw : {}) };
}

/** Human-friendly labels used consistently across all screens. */
export function describeConnection(status, frame) {
  if (status?.demo || frame?.demo || frame?.source === 'demo') {
    return { tone: 'amber', label: '演示信号', code: 'DEMO FEED' };
  }
  if (frame?.connected || status?.controller?.connected) {
    // Only the live, gated mode counts. A running receiver kept a stale
    // controller entry during the false-live bug; never infer wireless from it.
    const wireless = status?.link?.mode === 'wireless';
    return wireless
      ? { tone: 'green', label: '无线在线', code: 'WIRELESS LINK' }
      : { tone: 'green', label: '有线在线', code: 'WIRED LINK' };
  }
  return { tone: 'muted', label: '等待手柄', code: 'NO SIGNAL' };
}
