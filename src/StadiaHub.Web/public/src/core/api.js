/**
 * Thin transport layer for the local Stadia Hub service.
 *
 * Everything in the UI talks to the engine exclusively through these typed
 * helpers — the interface stays stable while individual backend capabilities
 * are implemented in isolation.
 */

const API_ROOT = '/api';

export class ApiError extends Error {
  constructor(message, { status = 0, path = '', detail = '' } = {}) {
    super(message);
    this.name = 'ApiError';
    this.status = status;
    this.path = path;
    this.detail = detail || '';
  }
}

export async function request(path, { method = 'GET', body, timeoutMs = 6500, signal } = {}) {
  const controller = new AbortController();
  const timer = setTimeout(() => controller.abort('timeout'), timeoutMs);
  const onAbort = () => controller.abort(signal.reason);
  signal?.addEventListener('abort', onAbort, { once: true });
  try {
    const response = await fetch(`${API_ROOT}${path}`, {
      method,
      headers: body === undefined ? undefined : { 'Content-Type': 'application/json' },
      body: body === undefined ? undefined : JSON.stringify(body),
      signal: controller.signal,
      cache: 'no-store',
    });
    const contentType = response.headers.get('content-type') || '';
    let payload = null;
    if (contentType.includes('application/json')) {
      payload = await response.json();
    } else {
      payload = await response.text();
    }
    if (!response.ok) {
      const message = payload?.message || payload?.error || `请求失败（HTTP ${response.status}）`;
      const detail = typeof payload?.detail === 'string' ? payload.detail : '';
      throw new ApiError(message, { status: response.status, path, detail });
    }
    return payload;
  } catch (error) {
    if (error instanceof ApiError) throw error;
    if (error?.name === 'AbortError') throw new ApiError('服务响应超时', { path });
    throw new ApiError('无法连接 Stadia Hub 本地服务', { path });
  } finally {
    clearTimeout(timer);
    signal?.removeEventListener('abort', onAbort);
  }
}

export const api = {
  health: () => request('/health', { timeoutMs: 2500 }),
  status: () => request('/status', { timeoutMs: 5000 }),
  telemetry: () => request('/telemetry', { timeoutMs: 2500 }),
  diagnostics: () => request('/diagnostics'),
  async getSettings() {
    return request('/settings');
  },
  async updateSettings(patch) {
    return request('/settings', { method: 'PUT', body: patch });
  },
  async setDemo(enabled) {
    return request('/demo', { method: 'POST', body: { enabled } });
  },
  async demoStatus() {
    return request('/demo');
  },
  async firmwareLibrary() {
    return request('/firmware/library');
  },
  async firmwareStatus() {
    return request('/firmware/status');
  },
  async firmwareDevice() {
    return request('/firmware/device');
  },
  flashStart: (payload) => request('/firmware/flash', { method: 'POST', body: payload, timeoutMs: 20000 }),
  flashStatus: () => request('/firmware/flash/status'),
  driverStatus: () => request('/drivers/status'),
  driversInstall: () => request('/drivers/install', { method: 'POST', timeoutMs: 30000 }),
  rawHidLatest: () => request('/rawhid/latest'),
  measureRawHid: (mode = 'rate', seconds = 4) => request('/rawhid/measure', { method: 'POST', body: { mode, seconds }, timeoutMs: 60000 }),
  handshakeDiagnose: () => request('/handshake/diagnose', { timeoutMs: 20000 }),

  // Optional capabilities. The UI treats 404/501 as "not wired yet" instead of
  // crashing, allowing features to land one at a time without blocking others.
  hotspotStart: () => request('/hotspot/start', { method: 'POST', timeoutMs: 30000 }),
  hotspotStop: () => request('/hotspot/stop', { method: 'POST', timeoutMs: 30000 }),
  hotspotRebind: () => request('/hotspot/rebind', { method: 'POST', timeoutMs: 60000 }),
  hotspotResetIcs: () => request('/hotspot/reset-ics', { method: 'POST', timeoutMs: 70000 }),
  hotspotConfigure: (payload) => request('/hotspot/configure', { method: 'POST', body: payload, timeoutMs: 30000 }),
  proxyGuardEnable: () => request('/proxy/guard/enable', { method: 'POST', timeoutMs: 15000 }),
  proxyGuardDisable: () => request('/proxy/guard/disable', { method: 'POST', timeoutMs: 15000 }),
  receiverStart: () => request('/receiver/start', { method: 'POST', timeoutMs: 30000 }),
  receiverStop: () => request('/receiver/stop', { method: 'POST', timeoutMs: 30000 }),
  wiredStart: () => request('/wired/start', { method: 'POST', timeoutMs: 20000 }),
  wiredStop: () => request('/wired/stop', { method: 'POST', timeoutMs: 15000 }),
  provision: (payload) => request('/provision', { method: 'POST', body: payload, timeoutMs: 60000 }),
  flashPreflight: (firmwareId) => request('/firmware/preflight', { method: 'POST', body: { firmwareId }, timeoutMs: 20000 }),
};

/**
 * Open the single realtime stream used by the shell and all live features.
 * Returns a disposer; EventSource handles reconnect on its own.
 */
export function openEventStream({ onHello, onStatus, onTelemetry, onOpen, onError, onState }) {
  let source = null;
  let disposed = false;
  let retryTimer = null;
  let retryCount = 0;

  const dispatch = (event) => {
    if (!event.data) return;
    try {
      const payload = JSON.parse(event.data);
      if (event.type === 'hello') onHello?.(payload);
      else if (event.type === 'status') onStatus?.(payload);
      else if (event.type === 'telemetry') onTelemetry?.(payload);
      else if (event.type === 'message') {
        // Tolerate servers that omit an event name.
        if (payload?.buttons && payload?.axes) onTelemetry?.(payload);
        else if (payload?.controller) onStatus?.(payload);
      }
    } catch {
      /* Ignore malformed, non-fatal stream frames. */
    }
  };

  const connect = () => {
    clearTimeout(retryTimer);
    if (disposed) return;
    onState?.(retryCount === 0 ? 'connecting' : 'reconnecting');
    try {
      source = new EventSource(`${API_ROOT}/stream`);
      source.onopen = () => {
        retryCount = 0;
        onState?.('live');
        onOpen?.();
      };
      source.onerror = () => {
        onState?.('reconnecting');
        onError?.();
      };
      for (const type of ['hello', 'status', 'telemetry', 'message']) {
        source.addEventListener(type, dispatch);
      }
    } catch {
      onState?.('offline');
      onError?.();
      retryTimer = setTimeout(connect, 2000);
    }
  };

  connect();
  return () => {
    disposed = true;
    clearTimeout(retryTimer);
    source?.close();
    source = null;
  };
}

export function isMissingCapability(error) {
  return error instanceof ApiError && (error.status === 404 || error.status === 501 || error.status === 405);
}
