"""Isolated UI tests for the v0.4.0 Link page (static server + mocked API).

Run: C:\\software\\miniconda3\\python.exe tools/verify/link_ui_tests.py

No network, hotspot, receiver or controller is touched. The real status document
is used as a shape fixture and then adapted per scenario. Screenshots go to
docs/screenshots/link-redesign-v040-*.png.
"""
from __future__ import annotations

import copy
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
SHOTS = ROOT / "docs" / "screenshots"
STATUS = json.loads((ROOT / "tools/verify/fixtures/link-status.json").read_text(encoding="utf-8-sig"))
SETTINGS = json.loads((ROOT / "tools/verify/fixtures/settings.json").read_text(encoding="utf-8-sig"))
SETTINGS["telemetryRateHz"] = 250

failures = 0
passes = 0


def check(cond, label):
    global failures, passes
    if cond:
        passes += 1
        print(f"PASS {label}")
    else:
        failures += 1
        print(f"FAIL {label}")


def make_state(kind):
    s = copy.deepcopy(STATUS)
    s["timestamp"] = "2026-12-18T02:30:00+08:00"
    s["version"] = "0.4.0"
    s["demo"] = False
    s["controller"] = {
        "connected": False, "source": "none", "slot": None, "name": "Stadia Controller",
        "serial": None, "batteryPercent": None, "charging": False, "firmware": None,
    }
    s["link"]["mode"] = "offline"
    s["link"]["hotspot"].update(state="Off", ssid="CCDYX", band="5GHz", clientCount=0, ip="192.168.137.1")
    s["link"]["receiver"].update(running=False, healthy=False, version="1.4.0", pid=None, port=8008, gamepadCount=0, controllerCount=0)
    s["link"]["wiredBridge"] = {"running": True, "pid": 33372, "mode": "xbox"}
    s["link"]["virtualGamepad"] = {"slot": None, "present": False}
    s["proxy"].update(detected=True, product="Clash Verge", systemProxyEnabled=True, tunEnabled=False, mixedPort=7897, endpointReachable=True)
    s["proxy"]["guard"] = {"state": "inactive", "active": False, "pausedTun": False, "message": ""}

    if kind in ("waiting", "associated", "wireless"):
        s["proxy"]["guard"] = {"state": "active", "active": True, "pausedTun": False, "message": "代理已处于可共存状态；可安全开启无线链路。"}
        s["link"]["receiver"].update(running=True, healthy=True, pid=65032, version="1.4.0")
        s["link"]["hotspot"].update(state="On", clientCount=1 if kind in ("associated", "wireless") else 0)
    if kind == "associated":
        s["link"]["receiver"].update(controllerCount=0, gamepadCount=0)
    if kind == "wireless":
        s["link"]["receiver"].update(controllerCount=1, gamepadCount=1)
        s["link"]["mode"] = "wireless"
        s["link"]["virtualGamepad"] = {"slot": 0, "present": True}
        s["controller"].update(connected=True, source="xinput", slot=0, batteryPercent=51, charging=False)
    if kind == "wired":
        s["link"]["wiredBridge"] = {"running": True, "pid": 33372, "mode": "xbox"}
        s["link"]["mode"] = "wired"
        s["controller"].update(connected=True, source="xinput", slot=0, batteryPercent=52, charging=False)
    return s


class QuietHandler(SimpleHTTPRequestHandler):
    def log_message(self, *args):
        pass

    def do_GET(self):
        if urlparse(self.path).path == "/api/stream":
            self.send_response(200)
            self.send_header("Content-Type", "text/event-stream")
            self.send_header("Cache-Control", "no-cache")
            self.end_headers()
            try:
                state = self.server.harness.state
                hello = "retry: 60000\n\nevent: hello\ndata: " + json.dumps(state, ensure_ascii=False) + "\n\n"
                self.wfile.write(hello.encode("utf-8"))
                self.wfile.flush()
                while True:
                    time.sleep(1.5)
                    state = self.server.harness.state
                    frame = "event: status\ndata: " + json.dumps(state, ensure_ascii=False) + "\n\n"
                    self.wfile.write(frame.encode("utf-8"))
                    self.wfile.flush()
            except Exception:
                return
        super().do_GET()


class Harness:
    def __init__(self, browser):
        self.browser = browser
        self.state = make_state("offline")
        self.calls = []
        self.diagnose_result = {
            "verdict": "waiting-dtls",
            "summary": "手柄已经连上 Wi-Fi，但还没有发起 Stadia 握手",
            "advice": "请完整断电重启手柄：长按约 4 秒到灯灭 → 等 3–5 秒 → 短按 1–2 秒到第一次震动 → 等 20–30 秒。",
            "clientCount": 1, "controllerCount": 0, "gamepadCount": 0, "fromControllerQueries": 0,
            "checks": [
                {"id": "receiver", "label": "接收端健康", "status": "pass", "detail": "127.0.0.1:8008"},
                {"id": "dns", "label": "客户端 DNS 查询", "status": "warn", "detail": "还没有来自手柄的查询"},
            ],
        }

    def route(self, route, request):
        path = urlparse(request.url).path
        method = request.method
        self.calls.append((method, path))
        if path == "/api/status" and method == "GET":
            route.fulfill(status=200, content_type="application/json", body=json.dumps(self.state, ensure_ascii=False))
            return
        if path == "/api/settings":
            route.fulfill(status=200, content_type="application/json", body=json.dumps(SETTINGS))
            return
        if path == "/api/firmware/library":
            route.fulfill(status=200, content_type="application/json", body=json.dumps({"items": []}))
            return
        if path == "/api/telemetry":
            route.fulfill(status=200, content_type="application/json", body=json.dumps({
                "seq": 1, "timestamp": 0, "connected": False, "source": "none", "demo": False,
                "buttons": {}, "axes": {}, "triggers": {},
            }))
            return
        if path == "/api/stream":
            route.continue_()
            return
        if path == "/api/hotspot/configure" and method == "POST":
            route.fulfill(status=200, content_type="application/json", body=json.dumps({
                "ok": True, "message": "热点配置已应用：CCDYX（5GHz / WPA2）。密码已更新：必须重新 BLE 配网，再完整断电重启手柄。",
            }, ensure_ascii=False))
            return
        if path == "/api/hotspot/reset-ics" and method == "POST":
            self.state["link"]["hotspot"]["state"] = "Off"
            self.state["link"]["hotspot"]["clientCount"] = 0
            route.fulfill(status=200, content_type="application/json", body=json.dumps({
                "ok": True, "message": "Windows 热点服务（icssvc）已重置；接收端未重启。",
            }, ensure_ascii=False))
            return
        if path == "/api/hotspot/start" and method == "POST":
            self.state["link"]["hotspot"]["state"] = "On"
            route.fulfill(status=200, content_type="application/json", body=json.dumps({"ok": True, "message": "热点已开启"}))
            return
        if path == "/api/provision" and method == "POST":
            self.state["link"]["hotspot"]["state"] = "On"
            self.state["link"]["hotspot"]["clientCount"] = 1
            route.fulfill(status=200, content_type="application/json", body=json.dumps({
                "ok": True, "message": "Wi-Fi 配网成功。现在完整断电重启手柄。",
            }, ensure_ascii=False))
            return
        if path == "/api/handshake/diagnose":
            route.fulfill(status=200, content_type="application/json", body=json.dumps(self.diagnose_result, ensure_ascii=False))
            return
        if path == "/api/wired/start" and method == "POST":
            self.state["link"]["wiredBridge"]["running"] = True
            route.fulfill(status=200, content_type="application/json", body=json.dumps({"ok": True, "message": "USB 桥接已启动"}))
            return
        print(f"  (unmocked API) {method} {path}")
        route.fulfill(status=200, content_type="application/json", body=json.dumps({"ok": True, "message": ""}))
        return

    def open(self, kind, *, open_advanced=False, width=1500, height=1000):
        self.state = make_state(kind)
        self.calls = []
        page = self.browser.new_page(viewport={"width": width, "height": height})
        errors = []
        page.on("console", lambda msg: errors.append(msg.text) if msg.type == "error" else None)
        page.on("pageerror", lambda exc: errors.append(str(exc)))
        page.route("**/api/**", self.route)
        page.goto(self.server_url + "/#/link", wait_until="domcontentloaded", timeout=30000)
        page.wait_for_selector("#lx-title", timeout=20000)
        page.wait_for_timeout(900)
        if open_advanced:
            page.locator("#lx-advanced > summary").click()
            page.wait_for_timeout(350)
        return page, errors


def visible(page, selector):
    return page.locator(selector).is_visible()


def main():
    server = ThreadingHTTPServer(("127.0.0.1", 0), partial(QuietHandler, directory=str(PUBLIC)))
    server.daemon_threads = True
    threading.Thread(target=server.serve_forever, daemon=True).start()
    server_url = f"http://127.0.0.1:{server.server_address[1]}"

    with sync_playwright() as pw:
        browser = pw.chromium.launch(headless=True)
        h = Harness(browser)
        h.server_url = server_url
        server.harness = h

        # ---------------- offline ----------------
        page, errors = h.open("offline")
        print("\n== offline ==")
        check(page.locator("#lx-title").inner_text() == "先启动无线链路", "offline hero title is clear")
        check(visible(page, "#link-start-btn"), "offline: primary start button visible")
        check(not visible(page, "#link-stop-btn"), "offline: stop button hidden")
        check(page.locator("#link-provision-btn").is_disabled(), "offline: BLE provision disabled until chain ready")
        check(page.locator("#lx-wired-start").is_hidden(), "offline: wired start hidden because bridge is running")
        actions = sorted(set(page.locator("[data-link-action]").evaluate_all("els => els.map(e => e.dataset.linkAction)")))
        check("refresh" not in actions and "guard-enable" not in actions and "guard-disable" not in actions
              and "hotspot-toggle" not in actions and "receiver-toggle" not in actions and "wired-toggle" not in actions,
              "removed redundant refresh/guard/hotspot/receiver/wired toggle buttons")
        check(set(actions) == {"start-wireless", "stop-wireless", "provision-start", "toggle-password", "wired-start", "handshake-check", "repair-wireless"},
              f"expected action set only ({actions})")
        page.screenshot(path=str(SHOTS / "link-redesign-v040-offline.png"), full_page=False)
        check(not errors, f"offline: no console errors ({errors[:2]})")
        page.close()

        # ---------------- waiting for controller ----------------
        page, errors = h.open("waiting")
        print("\n== waiting ==")
        check(page.locator("#lx-title").inner_text() == "等待手柄开机", "waiting hero title")
        check(not visible(page, "#link-start-btn"), "waiting: start hidden once chain is ready")
        check(visible(page, "#link-stop-btn"), "waiting: stop visible")
        check(page.locator('[data-lx-step="link"]').get_attribute("class").find("is-done") >= 0, "waiting: step 2 marked done")
        check(page.locator('[data-lx-step="connect"]').get_attribute("class").find("is-active") >= 0, "waiting: step 4 is the active step")
        check(page.locator('[data-lx-detail="provision"]').inner_text().strip() != "", "step 3 has readable detail")
        page.screenshot(path=str(SHOTS / "link-redesign-v040-waiting.png"), full_page=False)
        page.locator("#lx-advanced > summary").click()
        page.wait_for_timeout(450)
        page.locator("#lx-advanced").scroll_into_view_if_needed()
        page.wait_for_timeout(250)
        page.screenshot(path=str(SHOTS / "link-redesign-v040-advanced.png"), full_page=False)
        check(not errors, f"waiting: no console errors ({errors[:2]})")

        # font audit (main flow + open advanced)
        fonts = page.evaluate("""() => [...document.querySelectorAll('.page-link *')]
            .filter(e => e.children.length === 0 && (e.innerText || '').trim() && e.getClientRects().length > 0)
            .map(e => ({fs: parseFloat(getComputedStyle(e).fontSize), t: (e.innerText || '').trim().replace(/\\s+/g,' ').slice(0,55)}))""")
        tiny = [f for f in fonts if f["fs"] < 11.4]
        check(not tiny, f"no visible Link-page text below 11.4px (min={min(f['fs'] for f in fonts):.1f}px) {tiny[:5]}")
        main_copy = page.evaluate("""() => {
            const pick = (s) => { const e = document.querySelector(s); const c = e ? getComputedStyle(e) : null; return c ? {fs: parseFloat(c.fontSize), fw: c.fontWeight, lh: c.lineHeight} : null; };
            return {sub: pick('#lx-sub'), step: pick('.lx-step > p'), h3: pick('.lx-step h3'), btn: pick('#link-start-btn'), field: pick('.lx-field'), small: pick('.lx-small')};
        }""")
        print("  typography:", main_copy)
        check(main_copy["sub"]["fs"] >= 14.5 and int(main_copy["sub"]["fw"]) >= 500, "hero subtitle is 15px medium")
        check(main_copy["step"]["fs"] >= 13.8, "step body copy is >=14px")
        check(main_copy["h3"]["fs"] >= 18, "step headings are >=18px")
        check(main_copy["btn"]["fs"] >= 13.5 and int(main_copy["btn"]["fw"]) >= 600, "buttons are >=13.5px / semibold")
        overflow = page.evaluate("document.documentElement.scrollWidth - window.innerWidth")
        check(overflow <= 2, f"no horizontal overflow at 1500px (delta={overflow})")
        page.close()

        # ---------------- Wi-Fi associated, waiting handshake ----------------
        page, errors = h.open("associated")
        print("\n== associated ==")
        check(page.locator("#lx-title").inner_text() == "Wi-Fi 已连上，等待 Stadia 握手", "associated hero title")
        sub = page.locator("#lx-sub").inner_text()
        check("完整断电重启" in sub and "4 秒" in sub and "20–30 秒" in sub, "associated hero explains the full power-cycle sequence")
        check("is-active" in page.locator('[data-lx-step="connect"]').get_attribute("class"), "associated: step 4 active")
        check(page.locator('[data-lx-state="connect"]').inner_text() == "完整重启", "associated: step 4 tag says 完整重启")
        check("必须完整断电重启" in page.locator("#lx-hint").inner_text(), "associated: warning hint requires full power cycle")
        check(page.locator("#link-provision-btn").is_hidden(), "associated: BLE button hidden — the only next step is full restart")
        page.screenshot(path=str(SHOTS / "link-redesign-v040-associated.png"), full_page=False)
        check(not errors, f"associated: no console errors ({errors[:2]})")
        page.close()

        # ---------------- wireless connected ----------------
        page, errors = h.open("wireless")
        print("\n== wireless ==")
        check(page.locator("#lx-title").inner_text() == "已连接 · 无线在线", "wireless hero title")
        check("51%" in page.locator("#lx-sub").inner_text(), "wireless hero shows live battery")
        check("is-done" in page.locator('[data-lx-step="connect"]').get_attribute("class"), "wireless: step 4 done")
        check(not visible(page, "#link-start-btn") and visible(page, "#link-stop-btn"), "wireless: start hidden, stop visible")
        check("已连接" in page.locator("#lx-hint").inner_text(), "wireless hint present")
        page.screenshot(path=str(SHOTS / "link-redesign-v040-wireless.png"), full_page=False)
        check(not errors, f"wireless: no console errors ({errors[:2]})")
        page.close()

        # ---------------- wired connected ----------------
        page, errors = h.open("wired")
        print("\n== wired ==")
        check(page.locator("#lx-title").inner_text() == "已连接 · USB 有线", "wired hero title")
        check("52%" in page.locator("#lx-sub").inner_text(), "wired hero shows battery")
        check("USB 有线已连接" in page.locator("#lx-usb-title").inner_text(), "USB row shows connected")
        check(not visible(page, "#link-start-btn"), "wired: start hidden to avoid conflict")
        check("is-done" in page.locator('[data-lx-step="connect"]').get_attribute("class"), "wired: step 4 marked done")
        page.screenshot(path=str(SHOTS / "link-redesign-v040-wired.png"), full_page=False)
        check(not errors, f"wired: no console errors ({errors[:2]})")
        page.close()

        # ---------------- direct BLE provisioning ----------------
        page, errors = h.open("waiting")
        print("\n== direct BLE provision ==")
        page.locator("#link-provision-btn").click()
        page.wait_for_function("document.getElementById('lx-title').innerText.includes('Wi-Fi 已连上')", timeout=15000)
        page.wait_for_timeout(300)
        check(page.locator("#lx-title").inner_text() == "Wi-Fi 已连上，等待 Stadia 握手", "after BLE provision, next step is full restart")
        check("is-done" in page.locator('[data-lx-step="provision"]').get_attribute("class"), "after BLE provision: step 3 done")
        check("is-active" in page.locator('[data-lx-step="connect"]').get_attribute("class"), "after BLE provision: step 4 active")
        check(any(c[1] == "/api/provision" for c in h.calls), "provision API called")
        check(not any(c[1] == "/api/hotspot/reset-ics" for c in h.calls), "provisioning does not require manual DNS repair")
        page.screenshot(path=str(SHOTS / "link-redesign-v040-provisioned.png"), full_page=False)
        check(not errors, f"provision: no console errors ({errors[:2]})")
        page.close()

        # ---------------- password change -> automatic ICS reset + BLE guidance ----------------
        page, errors = h.open("waiting", open_advanced=True)
        print("\n== password change ==")
        page.locator("#link-password-input").fill("NewPass1234")
        page.locator("#link-hotspot-form button[type=submit]").click()
        page.wait_for_function("document.getElementById('lx-title').innerText.includes('BLE 配网')", timeout=20000)
        page.wait_for_timeout(350)
        calls = [c[1] for c in h.calls]
        print("  calls:", calls)
        check(page.locator("#lx-title").inner_text() == "下一步：BLE 配网", "password change leads to BLE provisioning step")
        check("is-warn" in page.locator('[data-lx-step="provision"]').get_attribute("class"), "password change highlights step 3")
        check("密码或热点名称已修改" in page.locator("#lx-hint").inner_text(), "password change shows explicit next-step hint")
        cfg = calls.index("/api/hotspot/configure")
        rst = calls.index("/api/hotspot/reset-ics")
        start = calls.index("/api/hotspot/start")
        check(cfg < rst < start, "configure → automatic reset-ics (UAC) → hotspot start order verified")
        check("hotspot/rebind" not in calls, "no standalone manual repair button was needed")
        page.screenshot(path=str(SHOTS / "link-redesign-v040-password-needs-provision.png"), full_page=False)
        page.locator("#link-provision-btn").click()
        page.wait_for_function("document.getElementById('lx-title').innerText.includes('Wi-Fi 已连上')", timeout=15000)
        page.wait_for_timeout(250)
        check("is-done" in page.locator('[data-lx-step="provision"]').get_attribute("class"), "after re-provisioning: step 3 done")
        check("is-active" in page.locator('[data-lx-step="connect"]').get_attribute("class"), "after re-provisioning: step 4 full restart")
        check(not errors, f"password flow: no console errors ({errors[:2]})")
        page.close()

        # ---------------- advanced diagnostics modal ----------------
        page, errors = h.open("associated", open_advanced=True)
        print("\n== handshake diagnosis ==")
        page.locator("#link-handshake-check").click()
        page.wait_for_timeout(700)
        modal_text = page.locator(".modal, [role=dialog]").first.inner_text() if page.locator(".modal, [role=dialog]").count() else ""
        check("无线握手自检" in modal_text or "等待" in modal_text or "完整断电重启" in modal_text, "diagnostics modal opens with advice")
        page.screenshot(path=str(SHOTS / "link-redesign-v040-diagnostics.png"), full_page=False)
        check(not errors, f"diagnostics: no console errors ({errors[:2]})")
        page.close()

        browser.close()
    server.shutdown()

    print(f"\n==== {passes} passed, {failures} failed ====")
    return 0 if failures == 0 else 1


if __name__ == "__main__":
    sys.exit(main())
