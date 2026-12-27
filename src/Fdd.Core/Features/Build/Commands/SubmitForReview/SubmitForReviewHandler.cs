using Fdd.Core.Abstractions;
using Fdd.Core.Persistence;
using Fdd.Core.Security;

namespace Fdd.Core.Features.Build.Commands.SubmitForReview;

internal sealed class SubmitForReviewHandler(FddDbContext db, ICurrentUser user, TimeProvider clock, AgentGuard guard) : ICommandHandler<SubmitForReviewCommand, Result>
{
    public async Task<Result> Handle(SubmitForReviewCommand command, CancellationToken ct)
    {
        var item = await db.LoadWorkItemForBuildAsync(command.WorkItemId, user.ProjectId, ct);
        if (item is null)
            return Error.NotFound($"No work item {command.WorkItemId} in this project.");
        if (command.SchemaChanges is { } proposed && await db.CheckSchemaChangesAsync(proposed, user.ProjectId, ct) is { } invalid)
            return invalid;

        if (item.FeatureFilePath is not null && string.IsNullOrWhiteSpace(command.FeatureFile) && await guard.IsAgentAsync(ct))
            return Error.Invalid($"Send the content of {item.FeatureFilePath} as it is now (featureFile): the reviewers get what changed since the approval.");

        var now = clock.GetUtcNow().UtcDateTime;
        var settings = await db.LoadSettingsAsync(user.ProjectId, ct);
        var submitted = item.SubmitForReview(user.PersonId, command.Summary ?? "", command.AsBuilt ?? "", settings, now, command.FeatureFile);
        if (submitted.IsSuccess && command.SchemaChanges is { } changes)
            await db.ReplaceSchemaChangesAsync(item.Id, changes, user.ProjectId, user.PersonId, now, ct); // the code review covers them
        return submitted;
    }
}
