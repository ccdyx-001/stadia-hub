import {
  BUTTON_IDS,
  BUTTON_LABELS,
  emptyFrame,
  emptyButtons,
  normalizeFrame,
} from './model.js';
import { median, percentile, round } from './utils.js';

/**
 * High-frequency input hub.
 *
 * The shell pushes normalised samples here. The 3D stage, HUD counters and the
 * Input Laboratory subscribe independently; none of them can block ingestion
 * and an exception in one visual consumer can never take down another.
 */

const HISTORY_LIMIT = 720;
const SERIES_LIMIT = 420;

const state = {
  frame: emptyFrame(),
  previous: emptyFrame(),
  history: [],
  arrivalIntervals: [],
  timestampIntervals: [],
  ages: [],
  listeners: new Set(),
  lastActivePerf: null,
  lastFrameTime: null,
  activeSource: null,
  session: createSession(),
};

function createSession() {
  return {
    startedAt: performance.now(),
    source: null,
    pressCounts: Object.fromEntries(BUTTON_IDS.map((id) => [id, 0])),
    maxHoldMs: Object.fromEntries(BUTTON_IDS.map((id) => [id, 0])),
    lastPressAt: Object.fromEntries(BUTTON_IDS.map((id) => [id, null])),
    downAt: {},
    events: [],
    axes: {
      leftX: { min: 0, max: 0 },
      leftY: { min: 0, max: 0 },
      rightX: { min: 0, max: 0 },
      rightY: { min: 0, max: 0 },
    },
    leftMaxRadius: 0,
    rightMaxRadius: 0,
    triggerLeft: { min: 255, max: 0, values: new Set(), samples: 0 },
    triggerRight: { min: 255, max: 0, values: new Set(), samples: 0 },
    samples: 0,
    rawObserved: {},
  };
}

function resetSessionInternal(source = null) {
  state.session = createSession();
  state.session.source = source;
  state.session.startedAt = performance.now();
}

function pushLimited(list, value, limit) {
  list.push(value);
  if (list.length > limit) list.splice(0, list.length - limit);
}

function recordAxis(axisStats, key, value) {
  if (!Number.isFinite(value)) return;
  if (value < axisStats[key].min) axisStats[key].min = value;
  if (value > axisStats[key].max) axisStats[key].max = value;
}

function recordButtonTransitions(prev, next, nowPerf) {
  const session = state.session;
  for (const id of BUTTON_IDS) {
    const was = Boolean(prev.buttons[id]);
    const down = Boolean(next.buttons[id]);
    if (down && !was) {
      session.pressCounts[id] += 1;
      session.lastPressAt[id] = Date.now();
      session.downAt[id] = nowPerf;
      session.events = [{ kind: 'press', button: id, at: Date.now() }, ...session.events].slice(0, 36);
    } else if (!down && was) {
      const downAt = session.downAt[id];
      if (downAt != null) {
        session.maxHoldMs[id] = Math.max(session.maxHoldMs[id], nowPerf - downAt);
        session.downAt[id] = null;
      }
      session.events = [{ kind: 'release', button: id, at: Date.now() }, ...session.events].slice(0, 36);
    }
  }
}

function updateSession(frame, nowPerf) {
  let session = state.session;
  const source = frame.source || 'unknown';
  if (session.source !== source) {
    const carried = session;
    resetSessionInternal(source);
    // resetSessionInternal replaces state.session; the first frame of a new
    // session must count into the NEW object, not the carried one (off-by-one).
    session = state.session;
    // Source switches (demo → hardware, wired → wireless) start a new report.
    if (carried.samples > 0) state.session.source = source;
  }
  session.samples += 1;
  recordButtonTransitions(state.previous, frame, nowPerf);
  for (const key of ['leftX', 'leftY', 'rightX', 'rightY']) recordAxis(session.axes, key, frame.axes[key]);
  const leftR = Math.hypot(frame.axes.leftX, frame.axes.leftY);
  const rightR = Math.hypot(frame.axes.rightX, frame.axes.rightY);
  if (leftR > session.leftMaxRadius) session.leftMaxRadius = leftR;
  if (rightR > session.rightMaxRadius) session.rightMaxRadius = rightR;
  for (const side of ['left', 'right']) {
    const target = side === 'left' ? session.triggerLeft : session.triggerRight;
    const v = frame.triggers[side];
    target.samples += 1;
    if (v < target.min) target.min = v;
    if (v > target.max) target.max = v;
    target.values.add(v);
  }
}

/**
 * Ingest one frame. `receivedPerf` is a `performance.now()` timestamp; it is
 * injectable to keep this module deterministic in tests.
 */
export function ingestTelemetry(raw, receivedPerf = performance.now()) {
  const frame = normalizeFrame(raw);
  const wallNow = Date.now();
  const prev = state.frame;
  state.previous = prev;

  const active = frame.connected;
  const sourceChanged = active && state.activeSource !== frame.source && state.activeSource !== null;
  if (!active) {
    state.lastActivePerf = null;
    state.lastFrameTime = null;
    if (prev?.connected) {
      // Session ended (or liveness gating dropped): do not let old samples,
      // rate windows or events masquerade as a live feed after disconnect.
      state.arrivalIntervals = [];
      state.timestampIntervals = [];
      state.ages = [];
      state.history = [];
      state.activeSource = null;
      resetSessionInternal(null);
    } else if (state.session.events.length) {
      state.session.events = [];
    }
  } else {
    if (state.lastActivePerf != null) {
      const arrival = receivedPerf - state.lastActivePerf;
      if (arrival > 0 && arrival < 500) pushLimited(state.arrivalIntervals, arrival, SERIES_LIMIT);
    }
    if (state.lastFrameTime != null && frame.timestamp > state.lastFrameTime) {
      const sourceDelta = frame.timestamp - state.lastFrameTime;
      if (sourceDelta > 0 && sourceDelta < 500) pushLimited(state.timestampIntervals, sourceDelta, SERIES_LIMIT);
    }
    if (frame.timestamp > 0) {
      const age = wallNow - frame.timestamp;
      if (age >= -5 && age < 2000) pushLimited(state.ages, Math.max(0, age), 300);
    }
    if (sourceChanged) {
      state.arrivalIntervals = [];
      state.timestampIntervals = [];
    }
    state.activeSource = frame.source;
    state.lastActivePerf = receivedPerf;
    state.lastFrameTime = frame.timestamp;
    updateSession(frame, receivedPerf);
  }

  state.frame = frame;
  state.history.push({
    frame,
    at: receivedPerf,
    age: frame.timestamp > 0 ? Math.max(0, wallNow - frame.timestamp) : null,
  });
  if (state.history.length > HISTORY_LIMIT) state.history.splice(0, state.history.length - HISTORY_LIMIT);

  for (const fn of state.listeners) {
    try {
      fn(frame, { previous: prev, active, sourceChanged });
    } catch (error) {
      // A broken visualisation must never stall input ingestion.
      console.error('[telemetry] listener failed:', error);
    }
  }
}

export function subscribeTelemetry(fn) {
  state.listeners.add(fn);
  return () => state.listeners.delete(fn);
}

export function getFrame() {
  return state.frame;
}

export function getHistory() {
  return state.history;
}

export function getSession() {
  return state.session;
}

/** Raw rolling series for small charts; copied so callers cannot mutate. */
export function getArrivalSeries() {
  return state.arrivalIntervals.slice();
}

export function getSourceSeries() {
  return state.timestampIntervals.slice();
}

export function getAgeSeries() {
  return state.ages.slice();
}

export function getActiveButtons(frame = state.frame) {
  return BUTTON_IDS.filter((id) => frame.buttons[id]);
}

export function resetLabSession() {
  resetSessionInternal(state.frame.connected ? state.frame.source : null);
  state.history = [];
  state.arrivalIntervals = [];
  state.timestampIntervals = [];
  state.ages = [];
  state.previous = emptyFrame();
}

/**
 * Merge button presses observed by the exclusive Raw HID probe into the
 * current lab session. Only zero-count channels are filled so live XInput
 * counts (and hold times) are never double-counted. This is how raw-only
 * Guide / Capture / Assistant reach the 17-channel checklist.
 */
export function recordRawButtonObservations(counts = {}) {
  const session = state.session;
  let added = 0;
  for (const id of BUTTON_IDS) {
    const n = Math.max(0, Math.floor(Number(counts[id] || 0)));
    if (!n) continue;
    session.rawObserved = { ...(session.rawObserved || {}), [id]: Math.max(n, session.rawObserved?.[id] || 0) };
    if (session.pressCounts[id] === 0) {
      session.pressCounts[id] = n;
      session.lastPressAt[id] = Date.now();
      added += 1;
    }
  }
  return added;
}

function summarize(values) {
  if (!values.length) return { count: 0, mean: null, median: null, p95: null, jitter: null, rate: null, medianRate: null, windowMs: 0, min: null, max: null };
  const sum = values.reduce((a, b) => a + b, 0);
  const mean = sum / values.length;
  const variance = values.reduce((acc, v) => acc + (v - mean) ** 2, 0) / values.length;
  const med = median(values);
  return {
    count: values.length,
    mean: round(mean, 3),
    median: round(med, 3),
    p95: round(percentile(values, 95), 3),
    jitter: round(Math.sqrt(variance), 3),
    // Headline rate = actual average throughput across the rolling window
    // (intervals / total time). The old 1000/median figure ignored occasional
    // long gaps and read 250.0 Hz while the real average was ~235 Hz.
    rate: mean > 0 ? round(1000 / mean, 1) : null,
    medianRate: med && med > 0 ? round(1000 / med, 1) : null,
    windowMs: round(sum, 1),
    min: round(Math.min(...values), 3),
    max: round(Math.max(...values), 3),
  };
}

export function getTelemetryMetrics() {
  const arrival = summarize(state.arrivalIntervals);
  const source = summarize(state.timestampIntervals);
  const ageValues = state.ages;
  const ageMean = ageValues.length ? ageValues.reduce((a, b) => a + b, 0) / ageValues.length : null;
  const ageP95 = ageValues.length ? percentile(ageValues, 95) : null;
  return {
    arrival,
    source,
    age: {
      mean: ageMean == null ? null : round(ageMean, 1),
      p95: ageP95 == null ? null : round(ageP95, 1),
      last: ageValues.length ? round(ageValues[ageValues.length - 1], 1) : null,
    },
    activeCount: BUTTON_IDS.filter((id) => state.frame.buttons[id]).length,
  };
}

/** Full snapshot used by the report tab and JSON export. */
export function buildReport() {
  const session = state.session;
  const frame = state.frame;
  const elapsed = Math.max(0, performance.now() - session.startedAt);
  const rates = getTelemetryMetrics();
  const pressedOrder = [...BUTTON_IDS].sort((a, b) => (session.lastPressAt[b] || 0) - (session.lastPressAt[a] || 0));
  return {
    generatedAt: new Date().toISOString(),
    source: frame.source,
    elapsedMs: Math.round(elapsed),
    connected: frame.connected,
    frames: session.samples,
    reportRate: rates.arrival,
    sourcePeriod: rates.source,
    telemetryAgeMs: rates.age,
    buttons: BUTTON_IDS.map((id) => ({
      id,
      label: BUTTON_LABELS[id],
      presses: session.pressCounts[id],
      maxHoldMs: round(session.maxHoldMs[id], 0),
      tested: session.pressCounts[id] > 0,
    })),
    sticks: {
      left: {
        x: session.axes.leftX,
        y: session.axes.leftY,
        maxRadius: round(session.leftMaxRadius, 3),
        current: { x: round(frame.axes.leftX, 3), y: round(frame.axes.leftY, 3) },
      },
      right: {
        x: session.axes.rightX,
        y: session.axes.rightY,
        maxRadius: round(session.rightMaxRadius, 3),
        current: { x: round(frame.axes.rightX, 3), y: round(frame.axes.rightY, 3) },
      },
    },
    triggers: {
      left: {
        min: session.triggerLeft.min === 255 ? null : session.triggerLeft.min,
        max: session.triggerLeft.samples ? session.triggerLeft.max : null,
        distinctValues: session.triggerLeft.values.size,
        current: frame.triggers.left,
      },
      right: {
        min: session.triggerRight.min === 255 ? null : session.triggerRight.min,
        max: session.triggerRight.samples ? session.triggerRight.max : null,
        distinctValues: session.triggerRight.values.size,
        current: frame.triggers.right,
      },
    },
    pressedOrder: pressedOrder.filter((id) => session.pressCounts[id] > 0),
    rawButtonObservations: session.rawObserved || {},
  };
}
