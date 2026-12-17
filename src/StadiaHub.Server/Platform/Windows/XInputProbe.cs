using System.Runtime.InteropServices;

namespace StadiaHub.Server.Platform.Windows;

[StructLayout(LayoutKind.Sequential)]
public struct XInputGamepad
{
    public ushort Buttons;
    public byte LeftTrigger;
    public byte RightTrigger;
    public short LeftThumbX;
    public short LeftThumbY;
    public short RightThumbX;
    public short RightThumbY;
}

[StructLayout(LayoutKind.Sequential)]
public struct XInputState
{
    public uint PacketNumber;
    public XInputGamepad Gamepad;
}

[StructLayout(LayoutKind.Sequential)]
public struct XInputBatteryInformation
{
    public byte BatteryType;
    public byte BatteryLevel;
}

/// <summary>A single XInput sample, before mapping to the public telemetry contract.</summary>
public readonly record struct XInputReading(
    int Slot,
    ushort Buttons,
    byte LeftTrigger,
    byte RightTrigger,
    short LeftX,
    short LeftY,
    short RightX,
    short RightY,
    int? BatteryPercent,
    bool? Charging);

public readonly record struct ControllerReading(
    bool Connected,
    int Slot,
    int? BatteryPercent,
    bool? Charging);

/// <summary>
/// Thin, read-only P/Invoke wrapper around xinput1_4.dll. All four user slots
/// are polled in order; the first connected one wins. Never throws to callers.
/// </summary>
public sealed class XInputProbe
{
    private const int ErrorSuccess = 0;
    private const uint BatteryDevTypeGamepad = 0;
    private const byte BatteryTypeWired = 1;
    private const byte BatteryTypeAlkaline = 2;
    private const byte BatteryTypeNiMh = 3;

    private readonly ILogger<XInputProbe> _logger;
    private int _unavailable;
    private int _errorLogged;

    public XInputProbe(ILogger<XInputProbe> logger) => _logger = logger;

    public bool Available => OperatingSystem.IsWindows() && Volatile.Read(ref _unavailable) == 0;

    [DllImport("xinput1_4.dll", EntryPoint = "XInputGetState")]
    private static extern uint XInputGetState(uint dwUserIndex, out XInputState pState);

    [DllImport("xinput1_4.dll", EntryPoint = "XInputGetBatteryInformation")]
    private static extern uint XInputGetBatteryInformation(uint dwUserIndex, byte devType, out XInputBatteryInformation pBatteryInformation);

    /// <summary>Reads the controller on a specific slot; false when disconnected or unavailable.</summary>
    public bool TryRead(int slot, out XInputReading reading)
    {
        reading = default;
        if (slot < 0 || slot > 3) return false;
        if (!TryGetState(slot, out XInputState state)) return false;

        XInputGamepad g = state.Gamepad;
        int? batteryPercent = null;
        bool? charging = null;

        if (TryGetBattery(slot, out XInputBatteryInformation battery))
        {
            switch (battery.BatteryType)
            {
                case BatteryTypeWired:
                    // XInput reports "wired" for USB power; no percentage is available.
                    charging = true;
                    break;
                case BatteryTypeAlkaline:
                case BatteryTypeNiMh:
                    charging = false;
                    batteryPercent = battery.BatteryLevel switch
                    {
                        0 => 5,      // empty
                        1 => 25,     // low
                        2 => 60,     // medium
                        3 => 100,    // full
                        _ => (int?)null,
                    };
                    break;
            }
        }

        reading = new XInputReading(slot, g.Buttons, g.LeftTrigger, g.RightTrigger,
            g.LeftThumbX, g.LeftThumbY, g.RightThumbX, g.RightThumbY, batteryPercent, charging);
        return true;
    }

    /// <summary>Returns the lowest connected slot, or -1.</summary>
    public int FindConnectedSlot()
    {
        for (int slot = 0; slot < 4; slot++)
        {
            if (TryGetState(slot, out _)) return slot;
        }
        return -1;
    }

    /// <summary>Convenience probe for /api/status (connected flag + coarse battery).</summary>
    public ControllerReading ProbeController()
    {
        for (int slot = 0; slot < 4; slot++)
        {
            if (TryRead(slot, out XInputReading r))
            {
                return new ControllerReading(true, slot, r.BatteryPercent, r.Charging);
            }
        }
        return new ControllerReading(false, -1, null, null);
    }

    private bool TryGetState(int slot, out XInputState state)
    {
        state = default;
        if (!OperatingSystem.IsWindows() || Volatile.Read(ref _unavailable) == 1) return false;
        try
        {
            uint result = XInputGetState((uint)slot, out state);
            if (result == ErrorSuccess) return true;
            if (result != 1167 && Interlocked.Exchange(ref _errorLogged, 1) == 0)
            {
                _logger.LogDebug("XInputGetState(slot {Slot}) 返回错误码 {Code}", slot, result);
            }
            return false;
        }
        catch (DllNotFoundException)
        {
            MarkUnavailable("xinput1_4.dll 不可用");
            return false;
        }
        catch (EntryPointNotFoundException)
        {
            MarkUnavailable("xinput1_4.dll 缺少所需导出函数");
            return false;
        }
        catch (Exception ex)
        {
            if (Interlocked.Exchange(ref _errorLogged, 1) == 0)
                _logger.LogDebug(ex, "XInput 读取失败");
            return false;
        }
    }

    private bool TryGetBattery(int slot, out XInputBatteryInformation info)
    {
        info = default;
        if (!OperatingSystem.IsWindows() || Volatile.Read(ref _unavailable) == 1) return false;
        try
        {
            return XInputGetBatteryInformation((uint)slot, (byte)BatteryDevTypeGamepad, out info) == ErrorSuccess;
        }
        catch (DllNotFoundException) { MarkUnavailable("xinput1_4.dll 不可用"); return false; }
        catch (EntryPointNotFoundException) { MarkUnavailable("xinput1_4.dll 缺少电池接口"); return false; }
        catch (Exception) { return false; }
    }

    private void MarkUnavailable(string reason)
    {
        if (Interlocked.Exchange(ref _unavailable, 1) == 0) _logger.LogWarning("XInput 已禁用: {Reason}", reason);
    }
}
