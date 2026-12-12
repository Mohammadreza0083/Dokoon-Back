namespace Dokoon.Modules.Ordering.Infrastructure.Realtime;

/// <summary>
/// Per-instance connection caps (D-96). The registration's token is canceled when the cap is passed,
/// so the oldest connection closes itself; nothing here is shared across instances.
/// </summary>
internal sealed class ConnectionRegistry
{
    public static readonly ConnectionRegistry Instance = new();

    private readonly Dictionary<string, LinkedList<CancellationTokenSource>> _slots = [];
    private readonly object _gate = new();

    private ConnectionRegistry()
    {
    }

    public Registration Acquire(string key, int limit)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(limit, 1);
        var source = new CancellationTokenSource();
        lock (_gate)
        {
            if (!_slots.TryGetValue(key, out var list))
            {
                _slots[key] = list = new LinkedList<CancellationTokenSource>();
            }

            list.AddLast(source);
            if (list.Count > limit)
            {
                list.First!.Value.Cancel();
                list.RemoveFirst();
            }
        }

        return new Registration(this, key, source);
    }

    private void Release(string key, CancellationTokenSource source)
    {
        lock (_gate)
        {
            if (_slots.TryGetValue(key, out var list))
            {
                list.Remove(source);
                if (list.Count == 0)
                {
                    _slots.Remove(key);
                }
            }
        }

        source.Dispose();
    }

    internal sealed class Registration(ConnectionRegistry owner, string key, CancellationTokenSource source) : IDisposable
    {
        public CancellationToken Token => source.Token;

        public void Dispose() => owner.Release(key, source);
    }
}
