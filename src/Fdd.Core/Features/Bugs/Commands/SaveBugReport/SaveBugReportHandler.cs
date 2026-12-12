using Fdd.Core.Abstractions;
using Fdd.Core.Domain.People;
using Fdd.Core.Persistence;

namespace Fdd.Core.Features.Bugs.Commands.SaveBugReport;

internal sealed class SaveBugReportHandler(FddDbContext db, ICurrentUser user) : ICommandHandler<SaveBugReportCommand, Result<int>>
{
    public async Task<Result<int>> Handle(SaveBugReportCommand command, CancellationToken ct)
    {
        var bug = await db.LoadWorkItemForChangeAsync(command.WorkItemId, user.ProjectId, ct);
        if (bug is null)
            return Error.NotFound($"No work item {command.WorkItemId} in this project.");
        var developer = user.HasRole(BuiltInRoles.Developer) || user.HasRole(BuiltInRoles.SeniorDeveloper);
        return bug.SaveBugReport(user.PersonId, developer, command.Report);
    }
}
