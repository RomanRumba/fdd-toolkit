using Fdd.Core.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Fdd.Core.Outbox;

/// <summary>Handles one kind of outbox message (notifications, external sync).</summary>
public interface IOutboxHandler
{
    bool Handles(string messageType);

    /// <summary>Throws to have the message retried. Changes made before throwing (such as a recorded failure) are kept.</summary>
    Task HandleAsync(OutboxMessage message, CancellationToken ct);
}

public sealed record OutboxRun(int Processed, int Failed, int GaveUp, int Remaining);

internal sealed class OutboxHandlerException(string message) : Exception(message);

/// <summary>
/// Works through the outbox: each message in its own scope and transaction, so one failure never holds up the
/// others. A failed message is retried on the next run, up to <see cref="MaxAttempts"/> times. Infrastructure, not a
/// command: the MCP server's worker runs it at start, periodically and at stop (local mode's session start and end),
/// and the sync_now tool runs it on demand.
/// </summary>
public sealed class OutboxProcessor(IServiceScopeFactory scopes, TimeProvider clock)
{
    public const int MaxAttempts = 5;
    private const int BatchSize = 100;
    private readonly SemaphoreSlim _running = new(1, 1);

    public async Task<OutboxRun> ProcessPendingAsync(CancellationToken ct)
    {
        // One run at a time: the worker and sync_now may overlap.
        await _running.WaitAsync(ct);
        try
        {
            return await RunOnce(ct);
        }
        finally
        {
            _running.Release();
        }
    }

    private async Task<OutboxRun> RunOnce(CancellationToken ct)
    {
        List<Guid> pending;
        await using (var scope = scopes.CreateAsyncScope())
        {
            pending = await scope.ServiceProvider.GetRequiredService<FddDbContext>().OutboxMessages
                .Where(m => m.ProcessedAt == null)
                .OrderBy(m => m.CreatedAt).ThenBy(m => m.Id)
                .Select(m => m.Id)
                .Take(BatchSize)
                .ToListAsync(ct);
        }

        int processed = 0, failed = 0, gaveUp = 0;
        foreach (var id in pending)
        {
            await using var scope = scopes.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<FddDbContext>();
            var message = await db.OutboxMessages.SingleAsync(m => m.Id == id, ct);
            var handlers = scope.ServiceProvider.GetServices<IOutboxHandler>().Where(h => h.Handles(message.Type)).ToList();
            var now = clock.GetUtcNow().UtcDateTime;

            string? error = null;
            try
            {
                // Every handler gets its turn, even when another fails, so one failing integration never holds up the rest.
                var failures = new List<string>();
                foreach (var handler in handlers)
                {
                    try
                    {
                        await handler.HandleAsync(message, ct);
                    }
                    catch (Exception e) when (e is not (OperationCanceledException or DbUpdateException))
                    {
                        failures.Add($"{e.GetType().Name}: {e.Message}");
                    }
                }
                if (failures.Count > 0)
                    throw new OutboxHandlerException(string.Join(" ", failures));

                message.MarkProcessed(now);
                await db.SaveChangesAsync(ct);
                processed++;
                continue;
            }
            catch (DbUpdateException e)
            {
                // What the handler recorded cannot be saved; drop it and record the failure on the message alone.
                db.ChangeTracker.Clear();
                message = await db.OutboxMessages.SingleAsync(m => m.Id == id, ct);
                error = $"Saving the result failed: {e.InnerException?.Message ?? e.Message}";
            }
            catch (OutboxHandlerException e)
            {
                error = e.Message;
            }

            failed++;
            if (message.RecordFailure(error, now, MaxAttempts))
                gaveUp++;
            await db.SaveChangesAsync(ct);
        }

        await using (var scope = scopes.CreateAsyncScope())
        {
            var remaining = await scope.ServiceProvider.GetRequiredService<FddDbContext>().OutboxMessages.CountAsync(m => m.ProcessedAt == null, ct);
            return new OutboxRun(processed, failed, gaveUp, remaining);
        }
    }
}
