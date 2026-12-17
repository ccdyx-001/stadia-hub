// Development-only helper for querying Clash Verge's Mihomo core over its
// Windows named pipe. This is intentionally a local diagnostic tool, not part
// of the shipped application.
import { readFileSync } from 'node:fs';
import http from 'node:http';
import { homedir } from 'node:os';
import path from 'node:path';

const configRoot = path.join(
  process.env.APPDATA || path.join(homedir(), 'AppData', 'Roaming'),
  'io.github.clash-verge-rev.clash-verge-rev',
);
const baseConfig = readFileSync(path.join(configRoot, 'config.yaml'), 'utf8');
const secret = /^secret:\s*(.+?)\s*$/m.exec(baseConfig)?.[1] || '';
const pipeMatch = /external-controller-pipe:\s*(.+?)\s*$/m.exec(baseConfig);
const pipePath = pipeMatch?.[1]?.replace(/^['"]|['"]$/g, '') || '\\\\.\\pipe\\verge-mihomo';

const [method, requestPath, rawBody] = process.argv.slice(2);
if (!method || !requestPath) {
  console.error('usage: node clash-api.mjs <GET|PATCH|PUT|POST|DELETE> <path> [json-body]');
  process.exit(2);
}
const body = rawBody ?? '';
const request = http.request(
  {
    socketPath: pipePath,
    path: requestPath,
    method,
    headers: {
      Authorization: `Bearer ${secret}`,
      'Content-Type': 'application/json',
      'Content-Length': Buffer.byteLength(body),
    },
  },
  (response) => {
    const chunks = [];
    response.on('data', (chunk) => chunks.push(chunk));
    response.on('end', () => {
      if (process.env.CLASH_API_HEADERS === '1') {
        console.log(`HTTP ${response.statusCode}`);
        for (const [key, value] of Object.entries(response.headers)) console.log(`${key}: ${value}`);
      }
      console.log(Buffer.concat(chunks).toString('utf8'));
    });
  },
);
request.setTimeout(20000, () => {
  console.error('TIMEOUT');
  request.destroy();
  process.exit(1);
});
request.on('error', (error) => {
  console.error(error.message);
  process.exit(1);
});
request.end(body);
