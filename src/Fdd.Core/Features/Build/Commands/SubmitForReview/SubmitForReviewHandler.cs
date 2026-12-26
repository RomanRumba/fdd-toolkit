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
        if (command.SchemaChanges is { } proposed && await db.CheckSchemaChangesAsync(proposed, user.ProjectId, ct) is { } invalid)
            return invalid;

        var now = clock.GetUtcNow().UtcDateTime;
        var settings = await db.LoadSettingsAsync(user.ProjectId, ct);
        var submitted = item.SubmitForReview(user.PersonId, command.Summary ?? "", command.AsBuilt ?? "", settings, now);
        if (submitted.IsSuccess && command.SchemaChanges is { } changes)
            await db.ReplaceSchemaChangesAsync(item.Id, changes, user.ProjectId, user.PersonId, now, ct); // the code review covers them
        return submitted;
    }
}
