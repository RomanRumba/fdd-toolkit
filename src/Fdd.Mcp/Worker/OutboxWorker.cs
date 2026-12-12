using Fdd.Core.Outbox;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Fdd.Mcp.Worker;

/// <summary>
/// Runs the outbox (external sync, later notifications) without an AI session: when the server starts, every few
/// minutes while it runs, and once more when it stops. In local mode the server lives as long as the agent's
/// session, so this is the design's "at the start and end of a session".
/// </summary>
internal sealed class OutboxWorker(OutboxProcessor outbox, ILogger<OutboxWorker> log) : BackgroundService
{
    public static readonly TimeSpan Interval = TimeSpan.FromMinutes(2);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);
        do
        {
            await RunOnce(stoppingToken);
        }
        while (await WaitForNext(timer, stoppingToken));
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        await base.StopAsync(cancellationToken);
        await RunOnce(cancellationToken); // the end of the session
    }

    private async Task RunOnce(CancellationToken ct)
    {
        try
        {
            var run = await outbox.ProcessPendingAsync(ct);
            if (run.Failed > 0)
                log.LogWarning("Outbox: {Processed} sent, {Failed} failed and will be retried, {GaveUp} given up.", run.Processed, run.Failed, run.GaveUp);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception e)
        {
            // Never take the server down over sync; the next run tries again.
            log.LogError(e, "Outbox run failed.");
        }
    }

    private static async Task<bool> WaitForNext(PeriodicTimer timer, CancellationToken ct)
    {
        try
        {
            return await timer.WaitForNextTickAsync(ct);
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }
}
