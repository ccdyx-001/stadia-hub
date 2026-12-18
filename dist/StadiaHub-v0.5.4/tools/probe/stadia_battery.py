"""Read the Stadia Controller's real HID battery percentage over USB.

The XInput battery field for this controller is empty (wired), so Hub asks
libusb for the HID class control-transfer battery report used by the archived
status_helper.py. This only issues a read; it does not change controller state
and can run while the wired bridge owns the HID stream.

Output: one JSON line, e.g. {"ok": true, "percent": 60}
"""

import json
import struct
import sys
import time


def read_battery() -> dict:
    try:
        import libusb_package
        import usb.core
        import usb.util
    except Exception as exc:  # pragma: no cover - environment-dependent
        return {"ok": False, "error": "python_usb_missing", "detail": str(exc)}

    try:
        backend = libusb_package.get_libusb1_backend()
        dev = usb.core.find(idVendor=0x18D1, idProduct=0x9400, backend=backend)
        if dev is None:
            return {"ok": False, "error": "no_wired_controller"}
        dev.ctrl_transfer(
            usb.util.CTRL_TYPE_CLASS | usb.util.CTRL_RECIPIENT_INTERFACE | usb.util.CTRL_OUT,
            0x83,
            timeout=300,
        )
        time.sleep(0.08)
        buf = dev.ctrl_transfer(
            usb.util.CTRL_TYPE_CLASS | usb.util.CTRL_RECIPIENT_INTERFACE | usb.util.CTRL_IN,
            0x84,
            0,
            0,
            64,
            timeout=300,
        )
        if not buf or len(buf) < 2:
            return {"ok": False, "error": "empty_battery_report"}
        percent = struct.unpack("<H", bytes(buf[:2]))[0]
        if 0 <= percent <= 100:
            return {"ok": True, "percent": percent}
        return {"ok": False, "error": "implausible_percent", "value": percent}
    except Exception as exc:
        return {"ok": False, "error": "usb_error", "detail": str(exc)}


if __name__ == "__main__":
    try:
        print(json.dumps(read_battery(), ensure_ascii=False))
        sys.stdout.flush()
    except Exception as exc:  # last-resort guard: never break the caller
        print(json.dumps({"ok": False, "error": "unexpected", "detail": str(exc)}))
