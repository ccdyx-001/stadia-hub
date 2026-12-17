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
SHOT = ROOT / "docs/screenshots/overview-rate-clarity-v041.png"
RAW_HID = {
    "ok": True, "observedHz": 979.5, "medianMs": 0.998, "p95Ms": 1.172,
    "reports": 3918, "durationS": 4.0, "measuredAt": "2026-12-17T23:58:04.4913532+08:00",
    "bridgeWasRunning": True, "bridgeRestarted": False,
}

failures = 0
checks = 0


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
                self.wfile.write(("event: hello\ndata: " + json.dumps(state(), ensure_ascii=False) + "\n\n").encode("utf-8"))
                self.wfile.flush()
                for i in range(180):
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
    return s


def main():
    server = ThreadingHTTPServer(("127.0.0.1", 0), partial(Handler, directory=str(PUBLIC)))
    threading.Thread(target=server.serve_forever, daemon=True).start()
    base = f"http://127.0.0.1:{server.server_address[1]}"
    st = state()

    with sync_playwright() as pw:
        browser = pw.chromium.launch(headless=True)
        page = browser.new_page(viewport={"width": 1500, "height": 1000})
        errors = []
        page.on("console", lambda m: errors.append(m.text) if m.type == "error" else None)

        def route(r, req):
            path = urlparse(req.url).path
            if path == "/api/status":
                r.fulfill(status=200, content_type="application/json", body=json.dumps(st, ensure_ascii=False))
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

        kicker = page.locator('#ov-rate-chart').locator('xpath=ancestor::article[1]').locator('.panel-kicker').inner_text()
        target = page.locator("#ov-rate-target").inner_text()
        rate = page.locator("#ov-rate-value").inner_text()
        prov = page.locator("#ov-kpi-provenance").inner_text()
        hw = page.locator("#ov-hw-text").inner_text()
        print("kicker:", kicker, "| target:", target, "| rate:", rate)
        print("hardware row:", hw)
        check("HUB XINPUT SAMPLE RATE" in kicker, "heading names the Hub XInput sampling scope")
        check("上限 250" in target, "chip states the 250Hz sampling cap")
        check("不是手柄硬件回报率" in prov, "visible methodology says it is NOT hardware report rate")
        check("979.5" in hw and "0.998" in hw and "上次独占实测" in hw, "hardware row shows last exclusive Raw HID measurement, clearly timestamped")
        check(rate not in ("—", ""), "live XInput rate still shows a measured value")
        check(len(errors) == 0, f"no console errors ({errors[:2]})")
        page.screenshot(path=str(SHOT), full_page=False)

        # Ensure the "去输入实验室实测" affordance navigates.
        page.locator('[data-goto="lab"]').first.click()
        page.wait_for_timeout(600)
        check("#/lab" in page.url, "hardware-rate row links to input lab for a fresh Raw HID measurement")
        browser.close()
    server.shutdown()
    print(f"==== {checks - failures} passed, {failures} failed ====")
    return 0 if failures == 0 else 1


if __name__ == "__main__":
    sys.exit(main())
