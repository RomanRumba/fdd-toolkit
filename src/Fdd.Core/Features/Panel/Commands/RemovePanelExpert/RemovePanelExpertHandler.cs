using Fdd.Core.Abstractions;
using Fdd.Core.Domain.WorkItems;
using Fdd.Core.Persistence;
using Fdd.Core.Settings;
using Microsoft.EntityFrameworkCore;

namespace Fdd.Core.Features.Panel.Commands.RemovePanelExpert;

internal sealed class RemovePanelExpertHandler(FddDbContext db, ICurrentUser user) : ICommandHandler<RemovePanelExpertCommand, Result>
{
    public async Task<Result> Handle(RemovePanelExpertCommand command, CancellationToken ct)
    {
        var name = command.Name?.Trim().ToLowerInvariant() ?? "";
        if (PanelExperts.BuiltIn.Contains(name))
            return Error.Conflict($"\"{name}\" is a built-in expert. To not use it at a gate, change the setting agents.experts.* of that gate.");
        var expert = await db.ProjectExperts.SingleOrDefaultAsync(e => e.ProjectId == user.ProjectId && e.Name == name, ct);
        if (expert is null)
            return Error.NotFound($"No expert \"{name}\" in this project.");

        var settings = await db.LoadSettingsAsync(user.ProjectId, ct);
        var gates = SettingKeys.ExpertsOfGate.Values.Where(key => PanelExperts.Parse(settings[key]).Contains(name)).ToList();
        if (gates.Count > 0)
            return Error.Conflict($"The expert \"{name}\" is in use. First take it out of: {string.Join(", ", gates)}.");
        // An open round keeps the experts it started with, so its verdict must still be possible.
        var open = await db.WorkItems.AsNoTracking()
            .Where(w => w.ProjectId == user.ProjectId && w.PanelSubject != null && !w.PanelEscalated && w.PanelRoundExperts.Contains(name))
            .Select(w => new { w.Title, w.PanelRoundExperts, w.PanelDone }).ToListAsync(ct);
        if (open.FirstOrDefault(w => PanelExperts.Parse(w.PanelRoundExperts).Contains(name) && !PanelExperts.Parse(w.PanelDone).Contains(name)) is { } waiting)
            return Error.Conflict($"A panel round of \"{waiting.Title}\" still waits for the expert \"{name}\". Remove it after that round.");

        db.ProjectExperts.Remove(expert);
        return Result.Ok();
    }
}
