using StadiaHub.Server.Models;
using StadiaHub.Server.Platform.Windows;

namespace StadiaHub.Server.Features.Telemetry;

/// <summary>
/// Maps standard XInput button bits and raw axis values onto the canonical
/// Stadia telemetry contract. XInput has no guide/capture/assistant inputs and
/// no Stadia-specific hardware, so those three bits always stay false.
/// </summary>
public static class XInputTelemetryMapper
{
    public const ushort DPadUp = 0x0001;
    public const ushort DPadDown = 0x0002;
    public const ushort DPadLeft = 0x0004;
    public const ushort DPadRight = 0x0008;
    public const ushort Start = 0x0010;
    public const ushort Back = 0x0020;
    public const ushort LeftThumb = 0x0040;
    public const ushort RightThumb = 0x0080;
    public const ushort LeftShoulder = 0x0100;
    public const ushort RightShoulder = 0x0200;
    public const ushort A = 0x1000;
    public const ushort B = 0x2000;
    public const ushort X = 0x4000;
    public const ushort Y = 0x8000;

    public static void Apply(XInputReading reading, TelemetryFrame frame)
    {
        frame.Connected = true;
        frame.Source = "xinput";
        frame.Demo = false;

        ushort mask = reading.Buttons;
        ButtonState b = frame.Buttons;
        b.A = (mask & A) != 0;
        b.B = (mask & B) != 0;
        b.X = (mask & X) != 0;
        b.Y = (mask & Y) != 0;
        b.Up = (mask & DPadUp) != 0;
        b.Down = (mask & DPadDown) != 0;
        b.Left = (mask & DPadLeft) != 0;
        b.Right = (mask & DPadRight) != 0;
        b.Lb = (mask & LeftShoulder) != 0;
        b.Rb = (mask & RightShoulder) != 0;
        b.Back = (mask & Back) != 0;
        b.Start = (mask & Start) != 0;
        b.Ls = (mask & LeftThumb) != 0;
        b.Rs = (mask & RightThumb) != 0;
        b.Guide = false;
        b.Capture = false;
        b.Assistant = false;

        // XInput's Y axes are positive when the stick is pushed up, matching the API.
        frame.Axes.LeftX = NormalizeAxis(reading.LeftX);
        frame.Axes.LeftY = NormalizeAxis(reading.LeftY);
        frame.Axes.RightX = NormalizeAxis(reading.RightX);
        frame.Axes.RightY = NormalizeAxis(reading.RightY);
        frame.Triggers.Left = reading.LeftTrigger;
        frame.Triggers.Right = reading.RightTrigger;
    }

    private static double NormalizeAxis(short raw)
    {
        // 32767 -> 1.0, -32768 -> -1.0 (clamped); no deadzone is applied so the raw
        // device report is preserved exactly for the input laboratory view.
        return Math.Round(Math.Clamp(raw / 32767.0, -1.0, 1.0), 4);
    }
}
