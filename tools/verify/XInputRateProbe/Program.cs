using System.Diagnostics;
using System.Runtime.InteropServices;

// Read-only probe: how often does the XInput path actually change, and how
// many distinct samples does a 1 kHz poller see vs the Hub's 250 Hz default?
// Does not write anything or touch the bridge/receiver.

[StructLayout(LayoutKind.Sequential)]
struct XInputGamepad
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
struct XInputState
{
    public uint PacketNumber;
    public XInputGamepad Gamepad;
}

static class Probe
{
    [DllImport("xinput1_4.dll", EntryPoint = "XInputGetState")]
    static extern uint XInputGetState(uint userIndex, out XInputState state);

    static bool TryRead(out XInputState state) => XInputGetState(0, out state) == 0;

    static void Run(string label, double targetHz, int seconds)
    {
        Stopwatch clock = Stopwatch.StartNew();
        double intervalMs = 1000.0 / targetHz;
        double nextDue = 0;
        int reads = 0, changed = 0, found = 0;
        uint lastPacket = 0;
        var changes = new List<double>();
        var readCosts = new List<double>();
        double firstChangeMs = -1, lastChangeMs = -1;
        while (clock.Elapsed.TotalSeconds < seconds)
        {
            double nowMs = clock.Elapsed.TotalMilliseconds;
            if (nowMs < nextDue) { Thread.SpinWait(32); continue; }
            nextDue = Math.Max(nextDue + intervalMs, nowMs + intervalMs * 0.5);
            long t0 = Stopwatch.GetTimestamp();
            if (TryRead(out XInputState s))
            {
                reads++;
                found++;
                if (s.PacketNumber != lastPacket)
                {
                    if (lastPacket != 0)
                    {
                        changes.Add(nowMs - lastChangeMs);
                        if (firstChangeMs < 0) firstChangeMs = nowMs;
                        lastChangeMs = nowMs;
                    }
                    lastPacket = s.PacketNumber;
                    changed++;
                }
            }
            readCosts.Add((Stopwatch.GetTimestamp() - t0) * 1000.0 / Stopwatch.Frequency);
        }
        double secs = clock.Elapsed.TotalSeconds;
        double span = lastChangeMs > firstChangeMs && lastChangeMs > 0 ? lastChangeMs - firstChangeMs : 0;
        double p95 = 0;
        if (changes.Count > 1)
        {
            double[] sorted = changes.OrderBy(x => x).ToArray();
            p95 = sorted[(int)Math.Floor((sorted.Length - 1) * 0.95)];
        }
        Console.WriteLine($"{label}: target={targetHz:0} Hz, readSuccess={found}/{reads} ({reads / secs:0.0}/s), distinctPacketChanges={changed} ({(span > 0 ? (changed - 1) * 1000.0 / span : 0):0.0}/s by change span)");
        Console.WriteLine($"  change interval: median={(changes.Count > 0 ? changes.OrderBy(x => x).ElementAt(changes.Count / 2) : 0):0.00} ms, P95={p95:0.00} ms, min={(changes.Count > 0 ? changes.Min() : 0):0.00} ms, max={(changes.Count > 0 ? changes.Max() : 0):0.00} ms");
        Console.WriteLine($"  XInputGetState call cost: median={readCosts.OrderBy(x => x).ElementAt(readCosts.Count / 2):0.000} ms, max={readCosts.Max():0.000} ms");
    }

    static int Main()
    {
        if (!TryRead(out XInputState initial))
        {
            Console.WriteLine("No XInput controller on slot 0.");
            return 1;
        }
        Console.WriteLine($"XInput controller found on slot 0. Initial packet={initial.PacketNumber}. Starting read-only probe (no writes).");
        Run("1 kHz poll", 1000, 4);
        Run("250 Hz poll (Hub default)", 250, 4);
        return 0;
    }
}
