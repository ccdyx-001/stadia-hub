"""Exclusive raw HID probe for the wired Stadia controller.

Two modes:
  --mode rate     (default) report arrival rate + gap statistics
  --mode buttons  decode all 17 raw button channels, including Guide / Capture /
                  Assistant which XInput cannot expose

Run only while the wired bridge is stopped: two readers sharing one HID path
compete for reports and produce unreliable rates (observed 482-696 Hz with
multi-second gaps in earlier tests). The Hub temporarily stops its bridge,
runs this probe, then restores the bridge.

Outputs a single JSON line. No passwords, paths or device serials are emitted.
"""
import argparse
import json
import statistics
import time

import hid

VID, PID = 0x18D1, 0x9400

# Canonical order matches the web lab's BUTTON_IDS.
BUTTON_KEYS = [
    "a", "b", "x", "y",
    "up", "down", "left", "right",
    "lb", "rb", "back", "start",
    "ls", "rs", "guide", "capture", "assistant",
]

# Raw HID hat nibble -> (up, down, left, right), copied from the proven
# wired_bridge.py mapping.
HAT_MAP = {
    0: (True, False, False, False),   # N
    1: (True, False, False, True),    # NE
    2: (False, False, False, True),   # E
    3: (False, True, False, True),    # SE
    4: (False, True, False, False),   # S
    5: (False, True, True, False),    # SW
    6: (False, False, True, False),   # W
    7: (True, False, True, False),    # NW
}


def decode_buttons(data):
    """Decode a 0x03 wired USB HID report into the 17 canonical channels."""
    if len(data) < 10 or data[0] != 0x03:
        return set()
    hat = data[1] & 0x0F
    sys_b = data[2]
    btn_b = data[3]
    pressed = set()
    if sys_b & 0x10:
        pressed.add("guide")
    if sys_b & 0x01:
        pressed.add("capture")
    if sys_b & 0x02:
        pressed.add("assistant")
    if sys_b & 0x20:
        pressed.add("start")
    if sys_b & 0x40:
        pressed.add("back")
    if sys_b & 0x80:
        pressed.add("rs")
    if btn_b & 0x01:
        pressed.add("ls")
    if btn_b & 0x02:
        pressed.add("rb")
    if btn_b & 0x04:
        pressed.add("lb")
    if btn_b & 0x08:
        pressed.add("y")
    if btn_b & 0x10:
        pressed.add("x")
    if btn_b & 0x20:
        pressed.add("b")
    if btn_b & 0x40:
        pressed.add("a")
    directions = HAT_MAP.get(hat, (False, False, False, False))
    for name, active in zip(("up", "down", "left", "right"), directions):
        if active:
            pressed.add(name)
    return pressed


def emit(payload):
    print(json.dumps(payload))
    raise SystemExit(0)


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--mode", choices=["rate", "buttons"], default="rate")
    parser.add_argument("--seconds", type=float, default=4.0)
    args = parser.parse_args()
    mode = args.mode
    max_seconds = 20.0 if mode == "buttons" else 8.0
    seconds = max(0.5, min(max_seconds, args.seconds))

    paths = [
        d["path"] for d in hid.enumerate(VID, PID)
        if d.get("usage_page") == 1 and d.get("usage") in (4, 5)
    ]
    if not paths:
        emit({"ok": False, "mode": mode, "error": "no_raw_hid_path"})

    dev = hid.device()
    try:
        dev.open_path(paths[0])
        dev.set_nonblocking(0)
    except Exception:
        emit({"ok": False, "mode": mode, "error": "open_failed"})

    counts = {key: 0 for key in BUTTON_KEYS}
    seen = set()
    prev = set()
    stamps = []
    valid_reports = 0
    invalid_reports = 0

    try:
        # Warm-up: discard the first partially-captured interval.
        warm_end = time.perf_counter() + 0.35
        while time.perf_counter() < warm_end:
            dev.read(64, 40)

        start = time.perf_counter()
        while time.perf_counter() - start < seconds:
            data = dev.read(64, 50)
            now = time.perf_counter()
            if not data:
                continue
            if mode == "rate":
                stamps.append(now)
                if len(data) >= 10 and data[0] == 0x03:
                    valid_reports += 1
            else:
                pressed = decode_buttons(data)
                if len(data) < 10 or data[0] != 0x03:
                    invalid_reports += 1
                    continue
                valid_reports += 1
                stamps.append(now)
                for key in pressed:
                    if key not in prev:
                        counts[key] += 1
                        seen.add(key)
                prev = pressed
        elapsed = time.perf_counter() - start
    finally:
        try:
            dev.close()
        except Exception:
            pass

    duration = round(elapsed, 3)
    common = {
        "ok": True,
        "mode": mode,
        "seconds": round(seconds, 2),
        "durationS": duration,
        "reports": valid_reports,
        "observedHz": round(valid_reports / elapsed, 1) if elapsed > 0 else 0.0,
        "invalidReports": invalid_reports,
    }
    if not stamps:
        common.update({"ok": False, "error": "too_few_reports", "reports": 0})
        emit(common)

    span = stamps[-1] - stamps[0]
    idle_tail_ms = max(0.0, (elapsed - span) * 1000.0)
    common.update({"spanS": round(span, 3), "idleTailMs": round(idle_tail_ms, 1)})

    # A healthy 125/250/1000 Hz stream must cover the whole window. If reports
    # stop early (observed once when HID handles changed), median gaps still
    # look fine while overall rate collapses; flag that as a stalled sample so
    # the Hub can retry instead of reporting a bogus 178 Hz.
    stalled = idle_tail_ms > 250.0 or valid_reports < 20
    if stalled:
        common.update({"ok": False, "error": "stream_stalled"})

    if mode == "rate":
        gaps = [(b - a) * 1000.0 for a, b in zip(stamps, stamps[1:])]
        ordered = sorted(gaps)
        n = len(ordered)
        common.update({
            "medianMs": round(statistics.median(gaps), 3),
            "meanMs": round(statistics.mean(gaps), 3),
            "p95Ms": round(ordered[min(n - 1, int(n * 0.95))], 3),
            "p99Ms": round(ordered[min(n - 1, int(n * 0.99))], 3),
            "minMs": round(ordered[0], 3),
            "maxMs": round(ordered[-1], 3),
            "over5Ms": sum(1 for g in gaps if g > 5.0),
            "over10Ms": sum(1 for g in gaps if g > 10.0),
        })
    else:
        observed = [key for key in BUTTON_KEYS if key in seen]
        missing = [key for key in BUTTON_KEYS if key not in seen]
        common.update({
            "ok": common.get("ok", True) and not stalled,
            "counts": counts,
            "observed": observed,
            "missing": missing,
            "observedChannels": len(observed),
            "all17": len(observed) == len(BUTTON_KEYS),
            "rawOnlyObserved": {
                key: counts[key] for key in ("guide", "capture", "assistant") if counts[key] > 0
            },
        })
    emit(common)


if __name__ == "__main__":
    main()
