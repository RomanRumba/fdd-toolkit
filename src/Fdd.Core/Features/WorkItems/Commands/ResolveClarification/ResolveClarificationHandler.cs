using Fdd.Core.Abstractions;
using Fdd.Core.Domain.People;
using Fdd.Core.Persistence;

namespace Fdd.Core.Features.WorkItems.Commands.ResolveClarification;

internal sealed class ResolveClarificationHandler(FddDbContext db, ICurrentUser user)
    : ICommandHandler<ResolveClarificationCommand, Result>
{
    public async Task<Result> Handle(ResolveClarificationCommand command, CancellationToken ct)
    {
        var item = await db.LoadWorkItemForChangeAsync(command.WorkItemId, user.ProjectId, ct);
        if (item is null)
            return Error.NotFound($"No work item {command.WorkItemId} in this project.");
        return item.ResolveClarification(user.PersonId, user.HasRole(BuiltInRoles.Stakeholder), command.Content, command.MaterialChange);
    }
}
