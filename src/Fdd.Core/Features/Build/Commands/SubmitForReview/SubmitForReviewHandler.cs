using Fdd.Core.Abstractions;
using Fdd.Core.Persistence;

namespace Fdd.Core.Features.Build.Commands.SubmitForReview;

internal sealed class SubmitForReviewHandler(FddDbContext db, ICurrentUser user, TimeProvider clock) : ICommandHandler<SubmitForReviewCommand, Result>
{
    public async Task<Result> Handle(SubmitForReviewCommand command, CancellationToken ct)
    {
        var item = await db.LoadWorkItemForBuildAsync(command.WorkItemId, user.ProjectId, ct);
        if (item is null)
            return Error.NotFound($"No work item {command.WorkItemId} in this project.");
        var settings = await db.LoadSettingsAsync(user.ProjectId, ct);
        return item.SubmitForReview(user.PersonId, command.Summary ?? "", settings, clock.GetUtcNow().UtcDateTime);
    }
}
