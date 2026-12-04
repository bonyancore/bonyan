using System.Collections.Concurrent;
using System.Data.Common;

namespace Construction.Platform.Contracts.Audit;

/// <summary>
/// In-memory fake of <see cref="IAuditWriter"/> for module unit tests without a database
/// (Backend ticket list header rule).
/// </summary>
public sealed class InMemoryAuditWriter : IAuditWriter
{
    private readonly ConcurrentQueue<AuditWriteRequest> _entries = new();

    public IReadOnlyList<AuditWriteRequest> Entries => _entries.ToArray();

    public Task WriteAsync(
        DbConnection connection,
        DbTransaction transaction,
        AuditWriteRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        cancellationToken.ThrowIfCancellationRequested();
        _entries.Enqueue(request);
        return Task.CompletedTask;
    }

    public void Clear()
    {
        while (_entries.TryDequeue(out _))
        {
        }
    }
}

