using Fdd.Core.Abstractions;
using Fdd.Core.Domain.WorkItems;
using Fdd.Core.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Fdd.Core.Features.Planning.Commands.SetPriorities;

internal sealed class SetPrioritiesHandler(FddDbContext db, ICurrentUser user) : ICommandHandler<SetPrioritiesCommand, Result>
{
    public async Task<Result> Handle(SetPrioritiesCommand command, CancellationToken ct)
    {
        if (command.Priorities.Count == 0)
            return Error.Invalid("Give at least one feature and its priority.");
        if (command.Priorities.Select(p => p.WorkItemId).Distinct().Count() != command.Priorities.Count)
            return Error.Invalid("A feature is listed twice.");

        var ids = command.Priorities.Select(p => p.WorkItemId).ToList();
        var items = await db.WorkItems
            .Where(w => w.ProjectId == user.ProjectId && ids.Contains(w.Id))
            .ToDictionaryAsync(w => w.Id, ct);
        if (ids.FirstOrDefault(id => !items.ContainsKey(id)) is var missing && missing != Guid.Empty)
            return Error.NotFound($"No work item {missing} in this project.");

        var settings = await db.LoadSettingsAsync(user.ProjectId, ct);
        foreach (var input in command.Priorities)
        {
            var set = items[input.WorkItemId].SetPriority(user.PersonId, input.Priority, settings);
            if (!set.IsSuccess)
                return set; // nothing is saved: the transaction behavior discards the whole command
        }
        return Result.Ok();
    }
}
