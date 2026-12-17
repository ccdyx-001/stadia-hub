namespace StadiaHub.Server.Models;

/// <summary>One immutable input snapshot. A new instance is created per sampled frame.</summary>
public sealed class TelemetryFrame
{
    public long Seq { get; set; }
    public long Timestamp { get; set; }
    public bool Connected { get; set; }
    public string Source { get; set; } = "none";
    public bool Demo { get; set; }
    public ButtonState Buttons { get; set; } = new();
    public AxesState Axes { get; set; } = new();
    public TriggerState Triggers { get; set; } = new();
}

/// <summary>Canonical 17-button Stadia layout. Property order matches the API contract.</summary>
public sealed class ButtonState
{
    public bool A { get; set; }
    public bool B { get; set; }
    public bool X { get; set; }
    public bool Y { get; set; }
    public bool Up { get; set; }
    public bool Down { get; set; }
    public bool Left { get; set; }
    public bool Right { get; set; }
    public bool Lb { get; set; }
    public bool Rb { get; set; }
    public bool Back { get; set; }
    public bool Start { get; set; }
    public bool Ls { get; set; }
    public bool Rs { get; set; }
    public bool Guide { get; set; }
    public bool Capture { get; set; }
    public bool Assistant { get; set; }
}

public sealed class AxesState
{
    /// <summary>-1..1; leftY and rightY are positive when pushed up.</summary>
    public double LeftX { get; set; }
    public double LeftY { get; set; }
    public double RightX { get; set; }
    public double RightY { get; set; }
}

public sealed class TriggerState
{
    /// <summary>0..255.</summary>
    public int Left { get; set; }
    public int Right { get; set; }
}
