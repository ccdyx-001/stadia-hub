import { emptySettings, emptyStatus, normalizeSettings, normalizeStatus } from './model.js';

/**
 * Application store for *slow* UI state: connection status, settings, routing
 * and notifications. High-frequency input samples live in `telemetry.js` so
 * that 250 Hz updates never re-render the whole application shell.
 */
const listeners = new Set();

let state = {
  route: 'overview',
  status: emptyStatus(),
  statusLoaded: false,
  backendOnline: false,
  backendError: null,
  streamState: 'connecting',
  settings: { ...emptySettings },
  firmware: [],
  toasts: [],
  ui: {
    labTab: 'buttons',
    labSession: 0,
    settingsDirty: false,
    commandLog: [],
  },
};

export function getState() {
  return state;
}

export function subscribe(fn) {
  listeners.add(fn);
  return () => listeners.delete(fn);
}

export function setState(patch) {
  const next = typeof patch === 'function' ? patch(state) : patch;
  state = { ...state, ...next };
  for (const fn of listeners) fn(state);
  return state;
}

export function setStatus(raw) {
  return setState({ status: normalizeStatus(raw), statusLoaded: true, backendOnline: true, backendError: null });
}

export function setSettings(raw) {
  return setState({ settings: normalizeSettings(raw) });
}

export function setBackendOnline(online, error = null) {
  return setState({
    backendOnline: online,
    backendError: error,
    ...(online ? {} : { streamState: 'offline' }),
  });
}

export function setStreamState(streamState) {
  return setState({ streamState });
}

export function setUi(patch) {
  return setState((s) => ({ ui: { ...s.ui, ...patch } }));
}

export function setFirmware(list) {
  return setState({ firmware: Array.isArray(list) ? list : [] });
}

let toastCounter = 0;

export function toast(message, options = {}) {
  const id = ++toastCounter;
  const item = {
    id,
    message,
    detail: options.detail || '',
    tone: options.tone || 'info', // info | success | warn | error
    createdAt: Date.now(),
  };
  setState((s) => ({ toasts: [...s.toasts.slice(-3), item] }));
  const ttl = options.ttl ?? 4200;
  if (ttl > 0) {
    setTimeout(() => dismissToast(id), ttl);
  }
  return id;
}

export function dismissToast(id) {
  setState((s) => ({ toasts: s.toasts.filter((t) => t.id !== id) }));
}

export function pushCommandLog(entry) {
  const item = { id: `${Date.now()}-${Math.random().toString(16).slice(2)}`, at: Date.now(), ...entry };
  setState((s) => ({ ui: { ...s.ui, commandLog: [item, ...s.ui.commandLog].slice(0, 40) } }));
}
