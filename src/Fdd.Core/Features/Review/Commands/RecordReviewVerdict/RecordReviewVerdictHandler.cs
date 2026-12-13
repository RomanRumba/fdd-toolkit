using Fdd.Core.Abstractions;
using Fdd.Core.Persistence;

namespace Fdd.Core.Features.Review.Commands.RecordReviewVerdict;

internal sealed class RecordReviewVerdictHandler(FddDbContext db, ICurrentUser user, TimeProvider clock)
    : ICommandHandler<RecordReviewVerdictCommand, Result>
{
    public async Task<Result> Handle(RecordReviewVerdictCommand command, CancellationToken ct)
    {
        var item = await db.LoadWorkItemForBuildAsync(command.WorkItemId, user.ProjectId, ct);
        if (item is null)
            return Error.NotFound($"No work item {command.WorkItemId} in this project.");
        var settings = await db.LoadSettingsAsync(user.ProjectId, ct);
        var builderMayReview = item.SubmittedForReviewById == user.PersonId
            && await db.IsOnlyDeveloperAsync(user.PersonId, user.ProjectId, ct);
        return item.RecordReviewVerdict(user.PersonId, command.Passed, command.Reason, settings, clock.GetUtcNow().UtcDateTime,
            builderMayReview);
    }
}
