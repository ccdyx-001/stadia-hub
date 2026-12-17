using StadiaHub.Server.Common;
using StadiaHub.Server.Features.Demo;
using StadiaHub.Server.Features.Firmware;
using StadiaHub.Server.Features.Network;
using StadiaHub.Server.Features.Telemetry;
using StadiaHub.Server.Models;
using StadiaHub.Server.Platform.Windows;

namespace StadiaHub.Server.Features.System;

/// <summary>
/// Composes the public /api/status document from the cached detection snapshot
/// plus two live, microsecond-cheap reads: the demo switch and XInput state.
/// </summary>
public sealed class StatusService
{
    private static readonly TimeSpan FastProbeWait = TimeSpan.FromMilliseconds(850);

    private readonly DetectionService _detection;
    private readonly DemoState _demo;
    private readonly XInputProbe _xinput;
    private readonly FirmwareService _firmware;
    private readonly ProxyGuardService _guard;
    private readonly WiredBridgeController _wired;
    private readonly WiredBatteryService _wiredBattery;
    private readonly DeviceProbe _deviceProbe;
    private DeviceObservation? _lastDevice;

    public StatusService(DetectionService detection, DemoState demo, XInputProbe xinput, FirmwareService firmware, ProxyGuardService guard, WiredBridgeController wired, WiredBatteryService wiredBattery, DeviceProbe deviceProbe)
    {
        _detection = detection;
        _demo = demo;
        _xinput = xinput;
        _firmware = firmware;
        _guard = guard;
        _wired = wired;
        _wiredBattery = wiredBattery;
        _deviceProbe = deviceProbe;
    }

    /// <summary>
    /// Waits at most 850 ms for the one-time fast probe phase, then builds the
    /// status from cache. Later calls never wait for any probe.
    /// </summary>
    public async Task<StatusDto> BuildAsync(CancellationToken ct)
    {
        try
        {
            await _detection.EnsureFastAsync().WaitAsync(FastProbeWait, ct).ConfigureAwait(false);
        }
        catch (TimeoutException) { /* fall through to the cached baseline */ }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { }
        if (!_demo.Enabled)
        {
            // Distinguish a real USB Stadia from a lingering ViGEm pad left by
            // a dead wireless session. Cached for 2.5s inside DeviceProbe.
            try
            {
                _lastDevice = await _deviceProbe.ReadAsync(ct)
                    .WaitAsync(TimeSpan.FromMilliseconds(900), ct).ConfigureAwait(false);
            }
            catch (TimeoutException) { }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested) { }
        }
        if (!_demo.Enabled)
        {
            // XInput has no percentage for this wired controller. Refresh the
            // HID battery reading asynchronously and let Build() reuse the
            // cache; a missing probe must never delay /api/status for long.
            ControllerReading quick = _xinput.ProbeController();
            if (quick.Connected && quick.BatteryPercent is null)
            {
                try
                {
                    await _wiredBattery.EnsureFreshAsync(true, ct)
                        .WaitAsync(TimeSpan.FromMilliseconds(2400), ct).ConfigureAwait(false);
                }
                catch (TimeoutException) { }
                catch (OperationCanceledException) when (!ct.IsCancellationRequested) { }
            }
        }
        return Build();
    }

    public StatusDto Build()
    {
        DetectionSnapshot detection = _detection.Current;
        bool demo = _demo.Enabled;
        ReceiverObservation receiver = detection.Receiver;
        HotspotObservation hotspot = detection.Hotspot;
        DriverPresence drivers = detection.Drivers;
        bool hotspotOn = string.Equals(hotspot.State, "On", StringComparison.OrdinalIgnoreCase);
        bool receiverOk = receiver.Healthy && receiver.Running;
        // A controller entry can linger for minutes after the hotspot is closed;
        // last_seen_s + hotspot/client state gate every "live" claim below.
        bool wirelessController = ControllerLiveness.IsWirelessLive(receiver, hotspot);
        bool usbControllerPresent = ControllerLiveness.IsRealUsbStadia(_lastDevice ?? new DeviceObservation());

        // --- controller (live) ---
        var controller = new ControllerStatus { Name = AppInfo.ControllerName };
        int? xinputSlot = null;
        if (demo)
        {
            controller.Connected = true;
            controller.Source = "demo";
            controller.Slot = null;
            controller.BatteryPercent = 87;
            controller.Charging = false;
        }
        else
        {
            ControllerReading reading = _xinput.ProbeController();
            bool live = wirelessController || usbControllerPresent;
            if (reading.Connected && live)
            {
                xinputSlot = reading.Slot;
                controller.Connected = true;
                controller.Source = "xinput";
                controller.Slot = reading.Slot;
                if (wirelessController)
                {
                    controller.BatteryPercent = receiver.BatteryPercent ?? reading.BatteryPercent;
                    controller.Charging = false;
                }
                else
                {
                    controller.BatteryPercent = reading.BatteryPercent ?? _wiredBattery.FreshPercent;
                    controller.Charging = reading.Charging;
                }
            }
        }

        // --- link ---
        string mode;
        if (demo) mode = "demo";
        // A running receiver/hotspot alone is not a wireless controller: when
        // the wired bridge supplies XInput while the receiver is idle, call it
        // wired. Only a controller entry in stadiacast /_status means wireless.
        else if (controller.Connected) mode = wirelessController ? "wireless" : "wired";
        else mode = "offline";

        bool virtualGamepadPresent = wirelessController && receiver.GamepadCount > 0;
        var link = new LinkStatus
        {
            Mode = mode,
            WiredBridge = _wired.GetStatus(),
            Receiver = new ReceiverStatus
            {
                Installed = receiver.Installed,
                Running = receiver.Running,
                Healthy = receiver.Healthy,
                Version = receiver.Version,
            Pid = receiver.Pid,
            Port = receiver.Port,
            // Do not surface stale receiver sessions as live counts.
            GamepadCount = wirelessController ? receiver.GamepadCount : 0,
            ControllerCount = wirelessController ? receiver.ControllerCount : 0,
            },
            Hotspot = new HotspotStatus
            {
                Supported = hotspot.Supported,
                State = hotspot.State,
                Ssid = hotspot.Ssid,
                Band = hotspot.Band,
                ClientCount = hotspot.ClientCount,
                Ip = hotspot.Ip,
            },
            VirtualGamepad = new VirtualGamepadStatus
            {
                Slot = virtualGamepadPresent ? xinputSlot : null,
                Present = virtualGamepadPresent,
            },
        };

        // --- proxy (read-only advisory; no TUN/system-proxy writes are performed) ---
        ProxyObservation proxy = detection.Proxy;
        bool proxyOk = proxy.SystemProxyEnabled && proxy.EndpointReachable && !proxy.TunEnabled;
        ProxyGuardStatus guard = _guard.Compose(proxy);

        var proxyStatus = new ProxyStatus
        {
            Detected = proxy.Detected,
            Product = proxy.Product,
            SystemProxyEnabled = proxy.SystemProxyEnabled,
            TunEnabled = proxy.TunEnabled,
            MixedPort = proxy.MixedPort,
            EndpointReachable = proxy.EndpointReachable,
            Guard = guard,
        };

        var driversStatus = new DriversStatus
        {
            Vigem = drivers.Vigem,
            Hidhide = drivers.Hidhide,
            Vbcable = drivers.Vbcable,
        };

        int firmwareCount = _firmware.CountAvailable();
        var features = new List<FeatureStatus>
        {
            new()
            {
                Id = "telemetry", Name = "实时遥测", State = "ready",
                Detail = demo ? "演示源 · 250 Hz" : controller.Connected ? "XInput 硬件输入" : "XInput / 演示源",
            },
            new()
            {
                Id = "receiver", Name = "无线接收端",
                State = receiverOk ? "ready" : receiver.Installed ? "idle" : "unavailable",
                Detail = receiverOk
                    ? string.Join(' ', new[] { "stadiacast", receiver.Version }.Where(s => !string.IsNullOrWhiteSpace(s)))
                    : receiver.Running ? "正在探测" : receiver.Installed ? "已安装 · 待机" : "未安装",
            },
            new()
            {
                Id = "hotspot", Name = "移动热点",
                State = hotspotOn ? "active" : hotspot.Supported ? "ready" : "unavailable",
                Detail = hotspotOn
                    ? $"{hotspot.Ssid} · {hotspot.Band} · {hotspot.ClientCount} 台"
                    : hotspot.Supported ? $"只读检测 · {hotspot.Band}" : "不可用",
            },
            new()
            {
                Id = "virtual-gamepad", Name = "虚拟手柄",
                State = drivers.Vigem ? (virtualGamepadPresent ? "active" : "ready") : "unavailable",
                Detail = drivers.Vigem
                    ? (virtualGamepadPresent ? $"XInput 槽位 {(xinputSlot?.ToString() ?? "?")}" : "ViGEmBus 已安装")
                    : "ViGEmBus 未安装",
            },
            new()
            {
                Id = "firmware", Name = "固件仓库",
                State = firmwareCount > 0 ? "ready" : "unavailable",
                Detail = $"{firmwareCount} 个固件 · 只读",
            },
            new()
            {
                Id = "proxy", Name = "代理共存",
                State = (proxyOk || _guard.IsActive) ? "ready" : (proxy.Detected || proxy.SystemProxyEnabled) ? "idle" : "unavailable",
                Detail = _guard.IsActive
                    ? (_guard.PausedTun ? "共存保护中 · TUN 已暂停" : "共存保护中")
                    : proxyOk
                        ? $"系统代理 :{proxy.MixedPort}"
                        : proxy.TunEnabled ? "TUN 已开启" : proxy.Detected ? "待检查" : "未检测到",
            },
        };

        return new StatusDto
        {
            Timestamp = AppInfo.UtcNowIso(),
            Version = AppInfo.Version,
            Demo = demo,
            Controller = controller,
            Link = link,
            Proxy = proxyStatus,
            Drivers = driversStatus,
            Features = features,
        };
    }
}
