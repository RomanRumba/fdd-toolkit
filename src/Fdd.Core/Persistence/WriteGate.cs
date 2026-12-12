using System.Collections.Concurrent;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Fdd.Core.Persistence;

/// <summary>
/// Lets one SaveChanges at a time through, per process. SQLite has a single writer: when two saves collide, the
/// driver blocks a thread and retries every 150 ms, which shows as second-long stalls on a busy team server. Waiting
/// here instead costs no thread and no polling, and the save then never finds the database busy. Reads are not
/// gated (in WAL mode they never block a writer). Other processes (the CLI, a second agent) still rely on SQLite's
/// own retry, which is fine for their rare writes. SQL Server has many writers, so its saves pass straight through.
/// </summary>
public sealed class WriteGate : SaveChangesInterceptor
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly ConcurrentDictionary<DbContext, byte> _holders = new(ReferenceEqualityComparer.Instance);

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        if (eventData.Context is { } context && context.Database.IsSqlite() && !_holders.ContainsKey(context))
        {
            _gate.Wait();
            _holders[context] = 0;
        }
        return result;
    }

    public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        if (eventData.Context is { } context && context.Database.IsSqlite() && !_holders.ContainsKey(context))
        {
            await _gate.WaitAsync(cancellationToken);
            _holders[context] = 0;
        }
        return result;
    }

    public override int SavedChanges(SaveChangesCompletedEventData eventData, int result)
    {
        Release(eventData.Context);
        return result;
    }

    public override ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData eventData, int result, CancellationToken cancellationToken = default)
    {
        Release(eventData.Context);
        return ValueTask.FromResult(result);
    }

    public override void SaveChangesFailed(DbContextErrorEventData eventData) => Release(eventData.Context);

    public override Task SaveChangesFailedAsync(DbContextErrorEventData eventData, CancellationToken cancellationToken = default)
    {
        Release(eventData.Context);
        return Task.CompletedTask;
    }

    public override void SaveChangesCanceled(DbContextEventData eventData) => Release(eventData.Context);

    public override Task SaveChangesCanceledAsync(DbContextEventData eventData, CancellationToken cancellationToken = default)
    {
        Release(eventData.Context);
        return Task.CompletedTask;
    }

    private void Release(DbContext? context)
    {
        if (context is not null && _holders.TryRemove(context, out _))
            _gate.Release();
    }
}
