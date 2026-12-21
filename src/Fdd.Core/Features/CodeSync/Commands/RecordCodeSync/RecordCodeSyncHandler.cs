using Fdd.Core.Abstractions;
using Fdd.Core.Domain.Code;
using Fdd.Core.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Fdd.Core.Features.CodeSync.Commands.RecordCodeSync;

internal sealed class RecordCodeSyncHandler(FddDbContext db, ICurrentUser user) : ICommandHandler<RecordCodeSyncCommand, Result>
{
    public async Task<Result> Handle(RecordCodeSyncCommand command, CancellationToken ct)
    {
        var latest = await db.CodeSyncPoints.AsNoTracking().Where(s => s.ProjectId == user.ProjectId)
            .OrderByDescending(s => s.Number).FirstOrDefaultAsync(ct);
        var next = CodeSyncPoint.Next(latest, user.ProjectId, user.PersonId, command.Commit, command.Branch, command.Summary, command.PreviousCommit);
        if (!next.IsSuccess)
            return next.Error;
        db.CodeSyncPoints.Add(next.Value);
        return Result.Ok();
    }
}
