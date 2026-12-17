namespace StadiaHub.Server.Features.Demo;

/// <summary>
/// Process-wide demo-signal switch. Lock-free reads make it safe for the 250 Hz
/// sampler; <see cref="Changed"/> lets the SSE broadcaster push a fresh status
/// immediately when the user toggles demo mode.
/// </summary>
public sealed class DemoState
{
    private int _enabled;

    public bool Enabled => Volatile.Read(ref _enabled) == 1;

    public event Action<bool>? Changed;

    public void Set(bool enabled)
    {
        int next = enabled ? 1 : 0;
        int previous = Interlocked.Exchange(ref _enabled, next);
        if (previous == next) return;

        Action<bool>? handlers = Changed;
        if (handlers == null) return;
        foreach (Action<bool> handler in handlers.GetInvocationList().Cast<Action<bool>>())
        {
            try { handler(enabled); }
            catch { /* a status subscriber must never break the demo toggle */ }
        }
    }
}
