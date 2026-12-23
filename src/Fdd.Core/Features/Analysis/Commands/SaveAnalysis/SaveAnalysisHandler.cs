using Fdd.Core.Abstractions;
using Fdd.Core.Domain.Schema;
using Fdd.Core.Domain.WorkItems;
using Fdd.Core.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Fdd.Core.Features.Analysis.Commands.SaveAnalysis;

internal sealed class SaveAnalysisHandler(FddDbContext db, ICurrentUser user, TimeProvider clock, Security.AgentGuard guard)
    : ICommandHandler<SaveAnalysisCommand, Result<AnalysisOutcome>>
{
    public async Task<Result<AnalysisOutcome>> Handle(SaveAnalysisCommand command, CancellationToken ct)
    {
        // The core-system decision is part of confirming an analysis, which the project may keep for humans.
        if (command.TouchesCoreSystem is not null
            && await guard.CheckAsync(Fdd.Core.Settings.SettingKeys.AgentsConfirmAnalysis, ct) is not null)
            return Error.Invalid(
                $"Agents may not decide whether a feature touches the core system in this project ({Fdd.Core.Settings.SettingKeys.AgentsConfirmAnalysis} is false). Leave touchesCoreSystem out; a human decides.");

        var item = await db.WorkItems
            .AsSplitQuery() // one query per collection: rows do not multiply
            .Include(w => w.Requirements)
            .Include(w => w.Classes)
            .Include(w => w.Dependencies)
            .SingleOrDefaultAsync(w => w.Id == command.WorkItemId && w.ProjectId == user.ProjectId, ct);
        if (item is null)
            return Error.NotFound($"No work item {command.WorkItemId} in this project.");

        var classIds = command.TouchedClassIds
            .Concat(command.SchemaChanges.Where(s => s.ClassId is not null).Select(s => s.ClassId!.Value))
            .Append(command.OwnerClassId)
            .Distinct()
            .ToList();
        var knownClasses = await db.ClassProfiles.Where(c => c.ProjectId == user.ProjectId && classIds.Contains(c.Id)).Select(c => c.Id).ToListAsync(ct);
        if (classIds.Except(knownClasses).ToList() is { Count: > 0 } unknownClasses)
            return Error.Invalid($"Not a class in this project: {string.Join(", ", unknownClasses)}. Find ids with search_classes.");

        var dependencyIds = command.DependsOn.Select(d => d.WorkItemId).Distinct().ToList();
        var knownItems = await db.WorkItems.Where(w => w.ProjectId == user.ProjectId && dependencyIds.Contains(w.Id)).Select(w => w.Id).ToListAsync(ct);
        if (dependencyIds.Except(knownItems).ToList() is { Count: > 0 } unknownItems)
            return Error.Invalid($"Not a work item in this project: {string.Join(", ", unknownItems)}.");

        var now = clock.GetUtcNow().UtcDateTime;
        var settings = await db.LoadSettingsAsync(user.ProjectId, ct);
        var input = new AnalysisInput(
            command.Requirements, command.OwnerClassId, command.TouchedClassIds, command.DependsOn,
            command.SchemaChanges.Select(s => s.Impact).ToList(), command.Difficulty, command.CoreLikelihood, command.CoreReasons ?? "",
            command.TouchesCoreSystem);

        var outcome = item.SaveAnalysis(user.PersonId, input, settings, now, await guard.IsAgentAsync(ct));
        if (!outcome.IsSuccess)
            return outcome;

        // The new analysis replaces the earlier one's unapplied schema changes.
        foreach (var earlier in await db.SchemaChanges.Where(s => s.WorkItemId == item.Id).ToListAsync(ct))
            earlier.Discard();
        foreach (var proposed in command.SchemaChanges)
        {
            var change = new SchemaChange(user.ProjectId, item.Id, proposed.ClassId, proposed.Description.Trim(), proposed.Impact);
            if (!outcome.Value.AwaitingConfirmation)
                change.Confirm(user.PersonId, now);
            db.SchemaChanges.Add(change);
        }

        return outcome;
    }
}
