using Fdd.Core.Abstractions;
using Fdd.Core.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Fdd.Core.Behaviors;

/// <summary>
/// Saves once, after the handler succeeds. A failed command saves nothing, so a half-done change never reaches the
/// database. When someone else saved the same item in between (a concurrency conflict), the command runs again on
/// fresh data, as if it had come just after theirs: the second of two approvers then sees the first approval, and the
/// second of two developers claiming a job is told it is taken. Handlers only read and change the database, so
/// running one again is safe.
/// </summary>
internal sealed class TransactionBehavior<TCommand, TResult>(FddDbContext db) : IPipelineBehavior<TCommand, TResult>
    where TCommand : ICommand<TResult>
    where TResult : Result, IFailable<TResult>
{
    internal const int MaxAttempts = 3;

    public async Task<TResult> Handle(TCommand command, HandlerDelegate<TResult> next, CancellationToken ct)
    {
        for (var attempt = 1; ; attempt++)
        {
            var result = await next();
            if (!result.IsSuccess)
            {
                db.ChangeTracker.Clear();
                return result;
            }

            try
            {
                await db.SaveChangesAsync(ct);
                return result;
            }
            catch (DbUpdateConcurrencyException)
            {
                db.ChangeTracker.Clear();
                if (attempt == MaxAttempts)
                    return TResult.Failure(Error.Conflict("Others kept changing this while it was saved. Read it again and retry."));
            }
        }
    }
}
