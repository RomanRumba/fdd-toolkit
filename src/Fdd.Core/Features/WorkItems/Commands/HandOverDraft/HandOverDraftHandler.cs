using Fdd.Core.Abstractions;
using Fdd.Core.Domain.People;
using Fdd.Core.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Fdd.Core.Features.WorkItems.Commands.HandOverDraft;

internal sealed class HandOverDraftHandler(FddDbContext db, ICurrentUser user) : ICommandHandler<HandOverDraftCommand, Result>
{
    /// <summary>The roles that may create features, and so own one.</summary>
    private static readonly string[] Authors = [BuiltInRoles.Stakeholder, BuiltInRoles.ProjectOwner, BuiltInRoles.SeniorDeveloper];

    public async Task<Result> Handle(HandOverDraftCommand command, CancellationToken ct)
    {
        var feature = await db.WorkItems.SingleOrDefaultAsync(w => w.Id == command.WorkItemId && w.ProjectId == user.ProjectId, ct);
        if (feature is null)
            return Error.NotFound($"No work item {command.WorkItemId} in this project.");

        var authorRoles = BuiltInRoles.All.Where(r => Authors.Contains(r.Name)).Select(r => r.Id).ToList();
        if (!await db.PersonRoles.AnyAsync(pr => pr.PersonId == command.ToPersonId && pr.ProjectId == user.ProjectId && authorRoles.Contains(pr.RoleId), ct))
            return Error.Invalid("The new author must be a stakeholder, project owner or senior developer in this project; list_people shows who.");

        return feature.HandOver(user.PersonId, user.HasRole(BuiltInRoles.ProjectOwner), command.ToPersonId);
    }
}
