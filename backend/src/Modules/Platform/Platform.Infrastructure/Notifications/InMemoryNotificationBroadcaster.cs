using System.Collections.Concurrent;
using System.Threading.Channels;
using Construction.Platform.Core.Application.Notifications;

namespace Construction.Platform.Infrastructure.Notifications;

public sealed class InMemoryNotificationBroadcaster : INotificationBroadcaster
{
    private readonly ConcurrentDictionary<(Guid TenantId, Guid UserId), List<Channel<NotificationPing>>> _channels = new();

    public async IAsyncEnumerable<NotificationPing> Subscribe(
        Guid tenantId,
        Guid userId,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var key = (tenantId, userId);
        var channel = Channel.CreateUnbounded<NotificationPing>(
            new UnboundedChannelOptions { SingleReader = true, SingleWriter = false });

        var list = _channels.GetOrAdd(key, _ => new List<Channel<NotificationPing>>());
        lock (list)
        {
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
            lock (list)
            {
                list.Remove(channel);
                if (list.Count == 0)
                {
                    _channels.TryRemove(key, out _);
                }
            }
            channel.Writer.TryComplete();
        }
    }

    public void Publish(Guid tenantId, Guid userId, NotificationPing ping)
    {
        var key = (tenantId, userId);
        if (!_channels.TryGetValue(key, out var list))
        {
            return;
        }
        Channel<NotificationPing>[] snapshot;
        lock (list)
        {
            snapshot = list.ToArray();
        }
        foreach (var channel in snapshot)
        {
            channel.Writer.TryWrite(ping);
        }
    }
}