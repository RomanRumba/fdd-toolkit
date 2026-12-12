using Fdd.Core.Abstractions;
using Fdd.Core.Domain.People;
using Fdd.Core.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Fdd.Core.Features.FeatureSets.Commands.PlanFeatureSet;

internal sealed class PlanFeatureSetHandler(FddDbContext db, ICurrentUser user) : ICommandHandler<PlanFeatureSetCommand, Result>
{
    public async Task<Result> Handle(PlanFeatureSetCommand command, CancellationToken ct)
    {
        var set = await db.FeatureSets.SingleOrDefaultAsync(s => s.Id == command.FeatureSetId && s.ProjectId == user.ProjectId, ct);
        if (set is null)
            return Error.NotFound($"No feature set {command.FeatureSetId} in this project.");

        if (command.ChiefProgrammerId is { } chief)
        {
            var developerRoles = BuiltInRoles.All.Where(r => r.Name is BuiltInRoles.Developer or BuiltInRoles.SeniorDeveloper).Select(r => r.Id).ToList();
            if (!await db.PersonRoles.AnyAsync(pr => pr.PersonId == chief && pr.ProjectId == user.ProjectId && developerRoles.Contains(pr.RoleId), ct))
                return Error.Invalid("A chief programmer is a developer or senior developer in this project; list_people shows who.");
        }

        set.Plan(command.ChiefProgrammerId, command.PlannedFinish);
        return Result.Ok();
    }
}
