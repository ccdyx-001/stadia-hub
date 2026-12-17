"""Isolated overview test for v0.4.1 rate-scope labels and Raw HID row.

Static page + mocked API/SSE; never touches the live controller, bridge or hotspot.
Run: C:\\software\\miniconda3\\python.exe tools/verify/overview_rate_tests.py
"""
from __future__ import annotations

import json
import sys
import threading
import time
from functools import partial
from http.server import SimpleHTTPRequestHandler, ThreadingHTTPServer
from pathlib import Path
from urllib.parse import urlparse

from playwright.sync_api import sync_playwright

ROOT = Path(__file__).resolve().parents[2]
PUBLIC = ROOT / "src" / "StadiaHub.Web" / "public"
STATUS = json.loads((ROOT / "tools/verify/fixtures/link-status.json").read_text(encoding="utf-8-sig"))
SETTINGS = json.loads((ROOT / "tools/verify/fixtures/settings.json").read_text(encoding="utf-8-sig"))
SHOT = ROOT / "docs/screenshots/overview-actual-rawhid-v050.png"
RAW_HID = {
    "ok": True, "observedHz": 979.5, "medianMs": 0.998, "p95Ms": 1.172,
    "reports": 3918, "durationS": 4.0, "measuredAt": "2026-12-17T23:58:04.4913532+08:00",
    "bridgeWasRunning": True, "bridgeRestarted": False,
}
HID_RATE = {
    "live": True, "observedHz": 979.8, "windowReports": 600, "windowMs": 612.0,
    "medianMs": 0.999, "p95Ms": 1.152, "minMs": 0.722, "maxMs": 3.011,
    "totalReports": 12345, "state": "reading",
    "updatedAt": "2026-12-18T03:12:00+08:00", "ageSeconds": 0.4,
}

failures = 0
checks = 0
CURRENT_STATE = None


def check(cond, label):
    global failures, checks
    checks += 1
    print(("PASS " if cond else "FAIL ") + label)
    if not cond:
        failures += 1


class Handler(SimpleHTTPRequestHandler):
    def log_message(self, *args):
        pass

    def do_GET(self):
        if urlparse(self.path).path == "/api/stream":
            self.send_response(200)
            self.send_header("Content-Type", "text/event-stream")
            self.send_header("Cache-Control", "no-cache")
            self.end_headers()
            try:
                self.wfile.write(("event: hello\ndata: " + json.dumps(CURRENT_STATE, ensure_ascii=False) + "\n\n").encode("utf-8"))
                self.wfile.flush()
                for i in range(1500):
                    time.sleep(0.008)
                    now = int(time.time() * 1000)
                    frame = {
                        "seq": i + 1, "timestamp": now, "connected": True, "source": "xinput", "demo": False,
                        "buttons": {}, "axes": {"leftX": 0, "leftY": 0, "rightX": 0, "rightY": 0}, "triggers": {"left": 0, "right": 0},
                    }
                    self.wfile.write(("event: telemetry\ndata: " + json.dumps(frame) + "\n\n").encode("utf-8"))
                    self.wfile.flush()
            except Exception:
                return
            return
        super().do_GET()


def state():
    s = json.loads(json.dumps(STATUS))
    s["version"] = "0.4.1"
    s["demo"] = False
    s["controller"].update(connected=True, source="xinput", slot=0, batteryPercent=55, charging=False)
    s["link"]["mode"] = "wired"
    s["link"]["receiver"].update(running=True, healthy=True, controllerCount=0, gamepadCount=0)
    s["link"]["hotspot"].update(state="On", clientCount=0)
    s["link"]["wiredBridge"] = {"running": True, "pid": 20476, "mode": "xbox"}
    s["link"]["wiredBridge"]["hidRate"] = dict(HID_RATE)
    return s


def main():
    global CURRENT_STATE
    server = ThreadingHTTPServer(("127.0.0.1", 0), partial(Handler, directory=str(PUBLIC)))
    threading.Thread(target=server.serve_forever, daemon=True).start()
    base = f"http://127.0.0.1:{server.server_address[1]}"
    st = state()
    CURRENT_STATE = st

    with sync_playwright() as pw:
        browser = pw.chromium.launch(headless=True)
        page = browser.new_page(viewport={"width": 1500, "height": 1000})
        errors = []
        page.on("console", lambda m: errors.append(m.text) if m.type == "error" else None)

        def route(r, req):
            path = urlparse(req.url).path
            if path == "/api/status":
                r.fulfill(status=200, content_type="application/json", body=json.dumps(CURRENT_STATE, ensure_ascii=False))
            elif path == "/api/settings":
                r.fulfill(status=200, content_type="application/json", body=json.dumps(SETTINGS, ensure_ascii=False))
            elif path == "/api/firmware/library":
                r.fulfill(status=200, content_type="application/json", body=json.dumps({"items": []}))
            elif path == "/api/rawhid/latest":
                r.fulfill(status=200, content_type="application/json", body=json.dumps({"ok": True, "latest": RAW_HID}, ensure_ascii=False))
            elif path == "/api/stream":
                r.continue_()
            else:
                r.fulfill(status=200, content_type="application/json", body=json.dumps({"ok": True}))

        page.route("**/api/**", route)
        page.goto(base + "/#/overview", wait_until="domcontentloaded", timeout=30000)
        page.wait_for_selector("#ov-rate-value", timeout=20000)
        page.wait_for_timeout(2200)

        kicker = page.locator('#ov-rate-kicker').inner_text()
        target = page.locator("#ov-rate-target").inner_text()
        rate = page.locator("#ov-rate-value").inner_text()
        prov = page.locator("#ov-kpi-provenance").inner_text()
        hw = page.locator("#ov-hw-text").inner_text()
        print("kicker:", kicker, "| target:", target, "| rate:", rate)
        print("hardware row:", hw)
        check("RAW HID · REPORT RATE" in kicker, "wired headline names the actual hardware Raw HID report rate")
        check(target.strip() == "LIVE", "chip says LIVE")
        check(float(rate) > 950, f"wired headline shows actual ~980 Hz hardware rate (got {rate})")
        check("不是 XInput 采样率" in prov and "Hub 的 XInput 遥测采样率" in prov, "methodology distinguishes hardware rate from Hub XInput sampling")
        check("实时" in hw and "979.8" in hw and "窗口 600 份" in hw, "hardware row shows live bridge stats (not only stale exclusive measurement)")
        check(len(errors) == 0, f"no console errors ({errors[:2]})")
        page.screenshot(path=str(SHOT), full_page=False)

        # Ensure the "去输入实验室实测" affordance navigates.
        page.locator('[data-goto="lab"]').first.click()
        page.wait_for_timeout(600)
        check("#/lab" in page.url, "hardware-rate row links to input lab for a fresh Raw HID measurement")

        # Fallback: no live bridge stats (wireless / no USB) — clearly labelled Hub XInput sample rate.
        CURRENT_STATE["link"]["wiredBridge"]["hidRate"] = {"live": False}
        page2 = browser.new_page(viewport={"width": 1500, "height": 1000})
        page2.on("pageerror", lambda e: print("PAGE2 ERROR:", e))
        page2.on("console", lambda m: print("PAGE2 CONSOLE:", m.text) if m.type == "error" else None)
        page2.route("**/api/**", route)
        page2.goto(base + "/#/overview", wait_until="domcontentloaded", timeout=30000)
        try:
            page2.wait_for_selector("#ov-rate-value", timeout=20000)
        except Exception:
            print("PAGE2 TITLE:", page2.title(), "URL:", page2.url)
            print("PAGE2 BODY:", page2.locator("body").inner_text()[:700])
            raise
        page2.wait_for_timeout(1800)
        kicker2 = page2.locator("#ov-rate-kicker").inner_text()
        target2 = page2.locator("#ov-rate-target").inner_text()
        prov2 = page2.locator("#ov-kpi-provenance").inner_text()
        hw2 = page2.locator("#ov-hw-text").inner_text()
        check("HUB XINPUT SAMPLE RATE" in kicker2 and "上限 250" in target2, "without live Raw HID stats, headline is explicitly the Hub XInput sample rate with 250Hz cap")
        check("当前无实时 Raw HID 统计" in prov2, "fallback methodology says no live Raw HID stats")
        check("979.5" in hw2 and "上次独占实测" in hw2, "fallback hardware row shows last exclusive measurement, not pretending to be live")
        browser.close()
    server.shutdown()
    print(f"==== {checks - failures} passed, {failures} failed ====")
    return 0 if failures == 0 else 1


if __name__ == "__main__":
    sys.exit(main())
