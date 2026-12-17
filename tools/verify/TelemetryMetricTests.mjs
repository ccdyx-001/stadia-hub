// Zero-dependency checks for the overview telemetry KPI wording/formula fix.
// Run: node tools/verify/TelemetryMetricTests.mjs
import {
  ingestTelemetry,
  getTelemetryMetrics,
  getSession,
  getFrame,
} from '../../src/StadiaHub.Web/public/src/core/telemetry.js';

let failures = 0;
function check(cond, label) {
  console.log(`${cond ? 'PASS' : 'FAIL'} ${label}`);
  if (!cond) failures += 1;
}
const near = (a, b, tol) => Number.isFinite(a) && Math.abs(a - b) <= tol;

let seq = 0;
let ts = Date.now();
let perf = performance.now();
function feed(dtMs, count, connected = true) {
  for (let i = 0; i < count; i += 1) {
    ts += dtMs;
    perf += dtMs;
    seq += 1;
    ingestTelemetry({
      seq, timestamp: ts, connected, source: connected ? 'xinput' : 'none',
      axes: { leftX: 0, leftY: 0, rightX: 0, rightY: 0 },
      triggers: { left: 0, right: 0 }, buttons: {},
    }, perf);
  }
}

// 1) Skewed intervals: 23 × 4 ms + 2 × 20 ms. Old code showed 250 Hz (median);
// real average throughput is 25 intervals / 132 ms = 189.4 Hz.
ts += 4;
perf += 4;
const first = { seq: seq + 1, timestamp: ts, connected: true, source: 'xinput', axes: {}, triggers: {}, buttons: {} };
ingestTelemetry(first, perf);
feed(4, 23);
feed(20, 2);
let m = getTelemetryMetrics();
check(m.source.count === 25, '25 measured intervals in rolling window');
check(near(m.source.median, 4, 0.001), 'median interval remains 4 ms');
check(near(m.source.medianRate, 250, 0.1), 'median-derived cadence would still read 250.0 Hz');
check(near(m.source.rate, 189.4, 1), 'headline rate uses window average (25 / 0.132 s = 189.4 Hz)');
check(m.source.rate < m.source.medianRate, 'average rate is honestly lower than the old median-derived headline');
check(near(m.source.windowMs, 132, 1), 'window duration is measured (132 ms)');
check(getSession().samples === 26, 'session frame counter is separate and grows (26)');

// 2) Rolling window caps at 420 intervals, while session frames keep growing.
feed(4, 500);
m = getTelemetryMetrics();
check(m.source.count === 420, 'rolling interval window is capped at 420 (not a fake sample count)');
check(getSession().samples === 526, 'session sample count continues to grow beyond the window cap');
check(near(m.source.rate, 250, 3), 'after 500 steady 4 ms frames, average rate approaches 250 Hz');

// 3) Disconnect clears the old window/session immediately (0.3.1 liveness).
ts += 250;
perf += 250;
ingestTelemetry({ seq: seq + 1, timestamp: ts, connected: false, source: 'none', axes: {}, triggers: {}, buttons: {} }, perf);
m = getTelemetryMetrics();
check(getFrame().connected === false, 'idle frame is connected=false');
check(m.source.count === 0 && m.age.mean == null, 'metrics cleared on disconnect (no stale 250 Hz / latency)');
check(getSession().samples === 0 && getSession().events.length === 0, 'session samples and events cleared on disconnect');

console.log(failures === 0 ? 'ALL TELEMETRY METRIC TESTS PASSED' : `${failures} TEST(S) FAILED`);
process.exit(failures === 0 ? 0 : 1);
