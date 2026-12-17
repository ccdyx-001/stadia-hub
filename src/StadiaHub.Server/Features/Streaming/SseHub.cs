using System.Collections.Concurrent;
using System.Threading.Channels;

namespace StadiaHub.Server.Features.Streaming;

/// <summary>One pre-formatted SSE event queued for a single client.</summary>
public readonly record struct SsePacket(string Text, long TelemetrySeq);

/// <summary>
/// Fan-out hub for Server-Sent Events. Each subscriber owns a small bounded
/// channel (DropOldest) so a slow browser can never block the 250 Hz sampler;
/// if it falls behind it simply skips old telemetry frames.
/// </summary>
public sealed class SseHub
{
    private const int PerClientCapacity = 128;
    private readonly ConcurrentDictionary<long, Channel<SsePacket>> _clients = new();
    private long _nextId;

    public bool HasSubscribers => !_clients.IsEmpty;
    public int ClientCount => _clients.Count;

    public SseSubscription Subscribe()
    {
        long id = Interlocked.Increment(ref _nextId);
        var channel = Channel.CreateBounded<SsePacket>(new BoundedChannelOptions(PerClientCapacity)
        {
            FullMode = BoundedChannelFullMode.DropOldest,
            SingleReader = true,
            SingleWriter = false,
            AllowSynchronousContinuations = false,
        });
        _clients[id] = channel;
        return new SseSubscription(this, id, channel);
    }

    public void PublishTelemetry(long seq, string json)
    {
        if (_clients.IsEmpty) return;
        var packet = new SsePacket("event: telemetry\ndata: " + json + "\n\n", seq);
        foreach (var pair in _clients) pair.Value.Writer.TryWrite(packet);
    }

    public void PublishStatus(string json)
    {
        if (_clients.IsEmpty) return;
        var packet = new SsePacket("event: status\ndata: " + json + "\n\n", -1);
        foreach (var pair in _clients) pair.Value.Writer.TryWrite(packet);
    }

    public void PublishPing()
    {
        if (_clients.IsEmpty) return;
        var packet = new SsePacket(": ping\n\n", -1);
        foreach (var pair in _clients) pair.Value.Writer.TryWrite(packet);
    }

    private void Unsubscribe(long id, Channel<SsePacket> channel)
    {
        if (_clients.TryRemove(id, out Channel<SsePacket>? removed))
        {
            removed.Writer.TryComplete();
        }
    }

    /// <summary>Handle for one SSE client; dispose to detach from the hub.</summary>
    public sealed class SseSubscription : IDisposable
    {
        private readonly SseHub _hub;
        private readonly long _id;
        private readonly Channel<SsePacket> _channel;
        private int _disposed;

        internal SseSubscription(SseHub hub, long id, Channel<SsePacket> channel)
        {
            _hub = hub;
            _id = id;
            _channel = channel;
        }

        public ChannelReader<SsePacket> Reader => _channel.Reader;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 0) _hub.Unsubscribe(_id, _channel);
        }
    }
}
