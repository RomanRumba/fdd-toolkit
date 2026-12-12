using Fdd.Core.Abstractions;
using Fdd.Core.Domain.Classes;
using Fdd.Core.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Fdd.Core.Features.Classes.Commands.SupersedeDecision;

internal sealed class SupersedeDecisionHandler(FddDbContext db, ICurrentUser user)
    : ICommandHandler<SupersedeDecisionCommand, Result<Guid>>
{
    public async Task<Result<Guid>> Handle(SupersedeDecisionCommand command, CancellationToken ct)
    {
        var old = await (
                from d in db.ClassDecisions
                join c in db.ClassProfiles on d.ClassProfileId equals c.Id
                where d.Id == command.DecisionId && c.ProjectId == user.ProjectId
                select d)
            .SingleOrDefaultAsync(ct);
        if (old is null)
            return Error.NotFound($"No decision {command.DecisionId} in this project.");
        if (string.IsNullOrWhiteSpace(command.Text) || string.IsNullOrWhiteSpace(command.Reason))
            return Error.Invalid("The new decision needs its text and its reason.");

        var replacement = new ClassDecision(old.ClassProfileId, command.WorkItemId, command.Text.Trim(), command.Reason.Trim(), EntryAuthor.Developer);
        var superseded = old.SupersedeWith(replacement);
        if (!superseded.IsSuccess)
            return superseded.Error;

        db.ClassDecisions.Add(replacement);
        return replacement.Id;
    }
}
