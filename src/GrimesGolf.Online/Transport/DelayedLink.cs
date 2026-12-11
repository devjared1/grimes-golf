using System.Threading.Channels;

namespace GrimesGolf.Online.Transport;

/// <summary>
/// A lobby connection with lag added each way, order kept: for seeing how something holds up on a slow connection
/// (the monitor protocols through a browser, in docs/browser-play-plan.md) without leaving the desk.
/// </summary>
public sealed class DelayedLink : ILobbyLink
{
    private readonly ILobbyLink _inner;
    private readonly TimeSpan _delay;
    private readonly Channel<(long Due, Action Do)> _out = Channel.CreateUnbounded<(long, Action)>(), _in = Channel.CreateUnbounded<(long, Action)>();
    private readonly CancellationTokenSource _stop = new();

    public DelayedLink(ILobbyLink inner, TimeSpan eachWay)
    {
        _inner = inner;
        _delay = eachWay;
        _inner.Event += e => Queue(_in, () => Event?.Invoke(e));
        _ = PumpAsync(_out.Reader);
        _ = PumpAsync(_in.Reader);
    }

    public event Action<LinkEvent>? Event;
    public string? Code => _inner.Code;
    public int? Peer => _inner.Peer;

    public void Send(string data, int? to = null) => Queue(_out, () => _inner.Send(data, to));

    private void Queue(Channel<(long, Action)> channel, Action what) =>
        channel.Writer.TryWrite((Environment.TickCount64 + (long)_delay.TotalMilliseconds, what));

    private async Task PumpAsync(ChannelReader<(long Due, Action Do)> reader)
    {
        try
        {
            await foreach (var (due, action) in reader.ReadAllAsync(_stop.Token))
            {
                long wait = due - Environment.TickCount64;
                if (wait > 0) await Task.Delay((int)wait, _stop.Token);
                try { action(); } catch { /* a handler's problem mustn't stop the rest */ }
            }
        }
        catch (OperationCanceledException) { }
    }

    public void Dispose()
    {
        _stop.Cancel();
        _inner.Dispose();
    }
}
