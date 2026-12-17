// Development-only static + API mock used to iterate on the Stadia Hub UI
// while the C# engine is being built. Never shipped in the app bundle.
import http from 'node:http';
import { createReadStream, existsSync, statSync } from 'node:fs';
import { createHash } from 'node:crypto';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const __dirname = path.dirname(fileURLToPath(import.meta.url));
const repoRoot = path.resolve(__dirname, '..', '..');
const publicRoot = path.join(repoRoot, 'src', 'StadiaHub.Web', 'public');
const port = Number(process.argv.includes('--port') ? process.argv[process.argv.indexOf('--port') + 1] : 5188);
let demoEnabled = process.argv.includes('--demo');

const MIME = {
  '.html': 'text/html; charset=utf-8',
  '.js': 'text/javascript; charset=utf-8',
  '.mjs': 'text/javascript; charset=utf-8',
  '.css': 'text/css; charset=utf-8',
  '.json': 'application/json; charset=utf-8',
  '.svg': 'image/svg+xml',
  '.png': 'image/png',
  '.jpg': 'image/jpeg',
  '.glb': 'model/gltf-binary',
  '.woff2': 'font/woff2',
  '.ico': 'image/x-icon',
};

const clients = new Set();
let seq = 0;
let frameTimer = null;
let statusTimer = null;
let demoStart = performance.now();

const settings = {
  animations: true,
  demoMode: demoEnabled,
  preferredGamepadMode: 'xbox',
  telemetryRateHz: 250,
  launchAtLogin: false,
  reduceMotion: false,
};

const firmware = [
  {
    id: 'dual',
    name: '双模高刷',
    description: 'USB 1000Hz + Wi-Fi 250Hz；缩小硬件死区，保留 Xbox / PS4 虚拟手柄路径。',
    fileName: '316382_1000hz_wired_250hz_wifi.bin',
    path: 'D:\\google stadia\\firmware_lab\\out\\316382_1000hz_wired_250hz_wifi.bin',
    size: 4163944,
    sha256: 'fa6e505ada18632d8a2c0a9bda8982bd20010bb62e6bb124ff17409f8ed2b5b0',
    recommended: true,
    available: true,
  },
  {
    id: 'wired_only',
    name: '仅高刷有线',
    description: 'USB 1000Hz + 原厂 Wi-Fi 125Hz；只提速有线，不改无线轮询。',
    fileName: '316382_1000hz_wired_only.bin',
    path: 'D:\\google stadia\\firmware_lab\\out\\316382_1000hz_wired_only.bin',
    size: 4163944,
    sha256: '666023c3d3376be7bfcdb3e1acd5471fe383d0d6caadce1bc1b2b64445d3fcb',
    recommended: false,
    available: true,
  },
  {
    id: 'stock',
    name: '原厂 316382',
    description: 'Google 原厂恢复镜像；用于恢复官方行为，不撤销已烧写的 eFuse。',
    fileName: 'ota.316382.stable-channel.gotham-pvt-b.da986392604309ea67eab5fa84f747e955f2875c.bin',
    path: 'D:\\google stadia\\firmware_lab\\stadiatool_win\\data\\ota.316382.stable-channel.gotham-pvt-b.da986392604309ea67eab5fa84f747e955f2875c.bin',
    size: 4163944,
    sha256: '4545a7bcc889b911f19409ae363586806922c1423ca519ccdb44c595c1d9c261',
    recommended: false,
    available: true,
  },
];

function makeFrame(now) {
  const t = (now - demoStart) / 1000;
  const pressed = (period, offset, width = 0.34) => {
    const phase = ((t + offset) % period) / period;
    return phase < width;
  };
  const buttons = {
    a: pressed(3.6, 0.3, 0.22),
    b: pressed(4.4, 1.8, 0.2),
    x: pressed(5.2, 3.2, 0.18),
    y: pressed(6.0, 4.8, 0.16),
    up: pressed(7.2, 0.6, 0.13),
    down: pressed(7.2, 2.2, 0.13),
    left: pressed(7.2, 3.8, 0.13),
    right: pressed(7.2, 5.4, 0.13),
    lb: pressed(5.6, 2.9, 0.2),
    rb: pressed(5.6, 0.8, 0.2),
    back: false,
    start: pressed(8.4, 1.1, 0.1),
    ls: false,
    rs: false,
    guide: false,
    capture: false,
    assistant: false,
  };
  return {
    seq: ++seq,
    timestamp: Date.now(),
    connected: demoEnabled,
    source: demoEnabled ? 'demo' : 'none',
    demo: demoEnabled,
    buttons: demoEnabled ? buttons : Object.fromEntries(Object.keys(buttons).map((k) => [k, false])),
    axes: {
      leftX: demoEnabled ? 0.58 * Math.sin(t * 0.95) : 0,
      leftY: demoEnabled ? 0.5 * Math.cos(t * 0.72) : 0,
      rightX: demoEnabled ? 0.36 * Math.sin(t * 0.63 + 1.2) : 0,
      rightY: demoEnabled ? 0.4 * Math.cos(t * 0.82 + 0.4) : 0,
    },
    triggers: {
      left: demoEnabled ? Math.round(127.5 * (1 + Math.sin(t * 0.84))) : 0,
      right: demoEnabled ? Math.round(127.5 * (1 + Math.sin(t * 0.68 + 1.4))) : 0,
    },
  };
}

function readJson(req) {
  return new Promise((resolve) => {
    let raw = '';
    req.on('data', (chunk) => (raw += chunk));
    req.on('end', () => {
      try {
        resolve(raw ? JSON.parse(raw) : {});
      } catch {
        resolve({});
      }
    });
  });
}

function status() {
  return {
    timestamp: new Date().toISOString(),
    version: '0.1.0',
    demo: demoEnabled,
    controller: {
      connected: demoEnabled,
      source: demoEnabled ? 'demo' : 'none',
      slot: demoEnabled ? 0 : null,
      name: 'Stadia Controller',
      serial: demoEnabled ? 'DEMO-…' : null,
      batteryPercent: null,
      charging: null,
      firmware: null,
    },
    link: {
      mode: demoEnabled ? 'demo' : 'offline',
      receiver: { installed: true, running: false, healthy: false, version: null, pid: null, port: 8008 },
      hotspot: { supported: true, state: 'Off', ssid: 'CCDYX', band: '5GHz', clientCount: 0, ip: null },
      virtualGamepad: { slot: null, present: false },
    },
    proxy: {
      detected: true,
      product: 'Clash Verge',
      systemProxyEnabled: true,
      tunEnabled: false,
      mixedPort: 7897,
      endpointReachable: true,
      guard: { state: 'standby', active: false, pausedTun: false, message: '系统代理可用' },
    },
    drivers: { vigem: true, hidhide: true, vbcable: true },
    features: [],
  };
}

function sendJson(res, code, payload) {
  const body = JSON.stringify(payload);
  res.writeHead(code, { 'Content-Type': 'application/json; charset=utf-8', 'Cache-Control': 'no-store' });
  res.end(body);
}

function broadcast(event, payload) {
  const message = `event: ${event}\ndata: ${JSON.stringify(payload)}\n\n`;
  for (const res of clients) {
    try {
      res.write(message);
    } catch {
      clients.delete(res);
    }
  }
}

function tickFrames() {
  if (!demoEnabled) return;
  broadcast('telemetry', makeFrame(performance.now()));
}

function startLoops() {
  clearInterval(frameTimer);
  clearInterval(statusTimer);
  if (demoEnabled) {
    frameTimer = setInterval(tickFrames, 4);
  }
  statusTimer = setInterval(() => broadcast('status', status()), 2000);
}

function stopLoops() {
  clearInterval(frameTimer);
  clearInterval(statusTimer);
  frameTimer = null;
  statusTimer = null;
}

const server = http.createServer(async (req, res) => {
  const url = new URL(req.url, 'http://127.0.0.1');
  const pathname = decodeURIComponent(url.pathname);

  if (pathname === '/api/health') return sendJson(res, 200, { ok: true, name: 'Stadia Hub', version: '0.1.0', serverTime: new Date().toISOString() });
  if (pathname === '/api/status') return sendJson(res, 200, status());
  if (pathname === '/api/demo') {
    if (req.method === 'POST') {
      const body = await readJson(req);
      demoEnabled = Boolean(body.enabled);
      settings.demoMode = demoEnabled;
      demoStart = performance.now();
      startLoops();
      broadcast('status', status());
      return sendJson(res, 200, { enabled: demoEnabled, message: demoEnabled ? '演示信号已开启' : '演示信号已关闭' });
    }
    return sendJson(res, 200, { enabled: demoEnabled });
  }
  if (pathname === '/api/settings') {
    if (req.method === 'PUT') {
      const patch = await readJson(req);
      Object.assign(settings, patch);
      if (typeof patch.demoMode === 'boolean' && patch.demoMode !== demoEnabled) {
        demoEnabled = patch.demoMode;
        demoStart = performance.now();
        startLoops();
        broadcast('status', status());
      }
      return sendJson(res, 200, { settings });
    }
    return sendJson(res, 200, settings);
  }
  if (pathname === '/api/firmware/library') return sendJson(res, 200, firmware);
  if (pathname === '/api/firmware/status') return sendJson(res, 200, { installedToolsDetected: true, runtimeExists: true, flashingSupported: false, availableCount: firmware.length });
  if (pathname === '/api/diagnostics') {
    return sendJson(res, 200, {
      version: '0.1.0',
      isElevated: false,
      isWindows: true,
      runtimeExists: true,
      xinputFound: true,
      webRootExists: true,
      tools: { stadiacast: true, python: true, stadiatool: true, sdp: true, zadig: true },
      serverTime: new Date().toISOString(),
    });
  }
  if (pathname === '/api/telemetry') return sendJson(res, 200, makeFrame(performance.now()));
  if (pathname === '/api/stream') {
    res.writeHead(200, {
      'Content-Type': 'text/event-stream; charset=utf-8',
      'Cache-Control': 'no-cache, no-transform',
      Connection: 'keep-alive',
      'X-Accel-Buffering': 'no',
    });
    res.write(`event: hello\ndata: ${JSON.stringify(status())}\n\n`);
    res.write(`event: telemetry\ndata: ${JSON.stringify(makeFrame(performance.now()))}\n\n`);
    clients.add(res);
    req.on('close', () => clients.delete(res));
    return;
  }
  if (pathname.startsWith('/api/')) return sendJson(res, 404, { message: '该能力尚未接入本地引擎（开发 mock）' });

  // Static files
  let filePath = path.join(publicRoot, pathname === '/' ? 'index.html' : pathname);
  if (!filePath.startsWith(publicRoot)) {
    res.writeHead(403);
    return res.end('Forbidden');
  }
  if (!existsSync(filePath) || statSync(filePath).isDirectory()) filePath = path.join(publicRoot, 'index.html');
  const ext = path.extname(filePath).toLowerCase();
  res.writeHead(200, {
    'Content-Type': MIME[ext] || 'application/octet-stream',
    'Cache-Control': ext === '.html' ? 'no-store' : 'no-cache',
  });
  createReadStream(filePath).pipe(res);
});

server.listen(port, '127.0.0.1', () => {
  console.log(`Stadia Hub mock on http://127.0.0.1:${port} (demo=${demoEnabled})`);
});

startLoops();

process.on('SIGINT', () => {
  stopLoops();
  server.close(() => process.exit(0));
});
