using Fdd.Core.Abstractions;
using Fdd.Core.Persistence;

namespace Fdd.Core.Features.WorkItems.Commands.RequestClarification;

internal sealed class RequestClarificationHandler(FddDbContext db, ICurrentUser user)
    : ICommandHandler<RequestClarificationCommand, Result<FileToRemove>>
{
    public async Task<Result<FileToRemove>> Handle(RequestClarificationCommand command, CancellationToken ct)
    {
        var item = await db.LoadWorkItemForChangeAsync(command.WorkItemId, user.ProjectId, ct);
        if (item is null)
            return Error.NotFound($"No work item {command.WorkItemId} in this project.");

        var file = item.FeatureFilePath;
        var result = item.RequestClarification(user.PersonId, command.Comment, command.CurrentFileContent);
        return result.IsSuccess ? new FileToRemove(file) : result.Error;
    }
}
