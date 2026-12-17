using StadiaHub.Server.Models;

namespace StadiaHub.Server.Features.Telemetry;

/// <summary>
/// Deterministic synthetic controller signal: a pure function of elapsed demo
/// time, so every run produces the same smooth, human-looking animation.
/// Sticks trace overlapping sine/cosine paths, triggers rise and fall, A/B/X/Y
/// pulse regularly, the D-pad steps through directions, and shoulder/system
/// buttons fire occasionally.
/// </summary>
public static class DemoSignalGenerator
{
    public static void Apply(double elapsedSeconds, TelemetryFrame frame)
    {
        double t = Math.Max(0.0, elapsedSeconds);
        frame.Connected = true;
        frame.Source = "demo";
        frame.Demo = true;

        ButtonState b = frame.Buttons;
        b.A = Pulse(t, 2.60, 0.42, 0.00);
        b.B = Pulse(t, 3.40, 0.32, 0.95);
        b.X = Pulse(t, 1.90, 0.26, 0.55);
        b.Y = Pulse(t, 4.10, 0.38, 1.65);
        b.Lb = Pulse(t, 5.30, 0.24, 0.75);
        b.Rb = Pulse(t, 6.10, 0.24, 2.10);
        b.Back = Pulse(t, 6.90, 0.20, 1.30);
        b.Start = Pulse(t, 7.70, 0.20, 3.25);
        b.Ls = Pulse(t, 6.30, 0.16, 4.05);
        b.Rs = Pulse(t, 7.10, 0.16, 5.15);
        b.Guide = Pulse(t, 11.00, 0.22, 6.10);
        b.Capture = Pulse(t, 9.20, 0.18, 2.75);
        b.Assistant = Pulse(t, 10.10, 0.20, 7.65);

        // D-pad: one direction at a time in a rotating 8-step pattern (rests between).
        int step = (int)Math.Floor(t / 0.82) % 8;
        switch (step)
        {
            case 0: b.Up = true; break;
            case 2: b.Right = true; break;
            case 4: b.Down = true; break;
            case 6: b.Left = true; break;
        }

        // Sticks: smooth, bounded, non-repeating-looking Lissajous motion.
        frame.Axes.LeftX = RoundAxis(0.84 * Math.Sin(1.90 * t));
        frame.Axes.LeftY = RoundAxis(0.80 * Math.Sin(2.35 * t + 0.50));
        frame.Axes.RightX = RoundAxis(0.72 * Math.Cos(2.70 * t));
        frame.Axes.RightY = RoundAxis(0.66 * Math.Sin(3.10 * t + 0.80));

        // Triggers: raised-cosine sweeps from 0..255 with different periods/phases.
        frame.Triggers.Left = Trigger(0.19, 0.70, t);
        frame.Triggers.Right = Trigger(0.13, 1.80, t);
    }

    private static bool Pulse(double t, double period, double width, double offset)
    {
        double phase = (t - offset) % period;
        if (phase < 0) phase += period;
        return phase < width;
    }

    private static int Trigger(double frequency, double phaseOffset, double t)
    {
        double value = 127.5 * (1.0 - Math.Cos(2.0 * Math.PI * frequency * t + phaseOffset));
        return (int)Math.Round(Math.Clamp(value, 0.0, 255.0));
    }

    private static double RoundAxis(double value) => Math.Round(Math.Clamp(value, -1.0, 1.0), 3);
}
