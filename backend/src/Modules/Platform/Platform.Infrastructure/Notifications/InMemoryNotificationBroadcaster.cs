using System.Runtime.CompilerServices;
using System.Threading.Channels;
using Construction.Platform.Core.Application.Notifications;

namespace Construction.Platform.Infrastructure.Notifications;

/// <summary>
/// Process-local, bounded, race-safe fan-out hub for SSE notification refresh pings.
/// Each subscriber receives a capacity-1 <see cref="BoundedChannelFullMode.DropOldest"/> channel
/// so bursts coalesce into a single refresh signal and slow consumers never grow unboundedly.
/// Do NOT register this class directly as the production Worker-to-API transport; use
/// <see cref="PostgresNotificationBackplane"/> which wraps this hub with PostgreSQL LISTEN/NOTIFY.
/// </summary>
public sealed class InMemoryNotificationBroadcaster : INotificationBroadcaster
{
    private readonly Lock _gate = new();
    private readonly Dictionary<(Guid TenantId, Guid UserId), List<Channel<NotificationPing>>> _channels = new();

    public int ActiveSubscriberCount
    {
        get
        {
            lock (_gate)
            {
                var total = 0;
                foreach (var list in _channels.Values)
                {
                    total += list.Count;
                }
                return total;
            }
        }
    }

    public async IAsyncEnumerable<NotificationPing> Subscribe(
        Guid tenantId,
        Guid userId,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var key = (tenantId, userId);
        var channel = Channel.CreateBounded<NotificationPing>(
            new BoundedChannelOptions(1)
            {
                FullMode = BoundedChannelFullMode.DropOldest,
                SingleReader = true,
                SingleWriter = false
            });

        lock (_gate)
        {
            if (!_channels.TryGetValue(key, out var list))
            {
                list = [];
                _channels[key] = list;
            }
            list.Add(channel);
        }

        try
        {
            await foreach (var ping in channel.Reader.ReadAllAsync(cancellationToken).ConfigureAwait(false))
            {
                yield return ping;
            }
        }
        finally
        {
            lock (_gate)
            {
                if (_channels.TryGetValue(key, out var list))
                {
                    list.Remove(channel);
                    if (list.Count == 0)
                    {
                        _channels.Remove(key);
                    }
                }
            }
            channel.Writer.TryComplete();
        }
    }

    public void Publish(Guid tenantId, Guid userId, NotificationPing ping)
    {
        Channel<NotificationPing>[] snapshot;
        lock (_gate)
        {
            if (!_channels.TryGetValue((tenantId, userId), out var list) || list.Count == 0)
            {
                return;
            }
            snapshot = [.. list];
        }

        foreach (var channel in snapshot)
        {
            channel.Writer.TryWrite(ping);
        }
    }
}
