"""Stadia Hub BLE provisioning bridge.

Reads credentials as JSON from stdin (never from the process command line),
reuses the BLE provisioner embedded in the proven stadiacast executable, and
prints only progress/status lines. Passwords are never printed.
"""
import asyncio
import glob
import json
import marshal
import os
import struct
import sys
import types
import zlib


def _find_stadiacast():
    env = os.environ.get("STADIAHUB_STADIACAST_EXE")
    candidates = []
    if env:
        candidates.append(env)
    runtime = os.environ.get("STADIAHUB_RUNTIME_DIR", "")
    if runtime:
        candidates += glob.glob(os.path.join(runtime, "stadiacast", "*", "stadiacast.exe"))
        candidates.append(os.path.join(runtime, "stadiacast", "stadiacast.exe"))
    candidates += [
        os.path.join(os.path.dirname(__file__), "..", "..", "runtime", "stadiacast", "stadiacast.exe"),
        os.path.join(os.path.dirname(__file__), "..", "..", "research", "proxy", "stadiacast-1.4.0", "stadiacast.exe"),
    ]
    for path in candidates:
        if path and os.path.isfile(path):
            return os.path.abspath(path)
    raise RuntimeError("stadiacast.exe not found for BLE provisioner")


def _load_ble_provisioner():
    with open(_find_stadiacast(), "rb") as f:
        data = f.read()
    idx = data.rfind(b"MEI\x0c\x0b\x0a\x0b\x0e")
    if idx < 0:
        raise RuntimeError("PyInstaller archive marker not found")
    _, length_of_pkg, toc_off, toc_len, _, _ = struct.unpack("!8siiii64s", data[idx:idx + 88])
    pkg_start = idx + 88 - length_of_pkg
    pos = pkg_start + toc_off
    end = pos + toc_len
    while pos < end:
        entrylen, dpos, dlen, _, _, _ = struct.unpack("!iiiiBB", data[pos:pos + 18])
        name = data[pos + 18:pos + entrylen].rstrip(b"\x00").decode("utf-8", "ignore")
        if "PYZ" in name:
            pyz = data[pkg_start + dpos:pkg_start + dpos + dlen]
            _, _, pyz_toc_off = struct.unpack("!4s4si", pyz[:12])
            for k, (_, p, l) in marshal.loads(pyz[pyz_toc_off:]):
                ks = k.decode() if isinstance(k, bytes) else k
                if ks == "stadiacast.ble_provisioner":
                    co = marshal.loads(zlib.decompress(pyz[p:p + l]))
                    mod = types.ModuleType("stadiacast.ble_provisioner")
                    exec(co, mod.__dict__)
                    return mod
        pos += entrylen
    raise RuntimeError("stadiacast.ble_provisioner not found")


async def _run(ssid: str, password: str):
    bp = _load_ble_provisioner()
    if not getattr(bp, "BLEAK_AVAILABLE", False):
        print("ERROR: bleak 不可用，请检查运行环境。", file=sys.stderr)
        return 2
    print("扫描处于橙灯 BLE 设置模式的手柄…", flush=True)
    devices = await bp.BleakScanner.discover(timeout=8.0, return_adv=True)
    matches = [(d, adv) for d, adv in devices.values() if bp.is_stadia_advertiser(d, adv)]
    if not matches:
        print("未扫描到处于橙灯配网模式的 Stadia 手柄。请确认电脑蓝牙已开、手柄已进入 BLE 设置模式。", file=sys.stderr)
        return 1
    dev, adv = matches[0]
    addr = dev.address
    name = getattr(adv, "local_name", None) or getattr(dev, "name", None) or "Stadia Controller"
    print(f"找到手柄：{name} ({addr})", flush=True)
    print(f"正在写入 Wi-Fi 凭据：{ssid} …", flush=True)
    if password:
        wpa_auth, wpa_cipher = bp.WPA2_PERSONAL
    else:
        wpa_auth, wpa_cipher = bp.OPEN_NETWORK
    await bp.provision(
        address=addr,
        ssid=ssid,
        password=password or None,
        wpa_auth=wpa_auth,
        wpa_cipher=wpa_cipher,
        wifi_scan=False,
    )
    print("SUCCESS: Wi-Fi 配网成功。手柄已保存凭据并开始连接。", flush=True)
    return 0


def main():
    try:
        payload = json.loads(sys.stdin.read() or "{}")
        ssid = str(payload.get("ssid") or "").strip()
        password = str(payload.get("password") or "")
        if not ssid:
            print("ERROR: 缺少热点 SSID。", file=sys.stderr)
            return 2
        return asyncio.run(_run(ssid, password))
    except Exception as exc:
        print(f"ERROR: {exc}", file=sys.stderr)
        return 1


if __name__ == "__main__":
    raise SystemExit(main())
