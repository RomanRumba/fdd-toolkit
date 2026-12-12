using Fdd.Core.Abstractions;
using Fdd.Core.Domain.People;
using Fdd.Core.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Fdd.Core.Features.Bugs.Commands.AnswerReporterQuestion;

internal sealed class AnswerReporterQuestionHandler(FddDbContext db, ICurrentUser user)
    : ICommandHandler<AnswerReporterQuestionCommand, Result>
{
    public async Task<Result> Handle(AnswerReporterQuestionCommand command, CancellationToken ct)
    {
        var bug = await db.WorkItems.SingleOrDefaultAsync(w => w.Id == command.WorkItemId && w.ProjectId == user.ProjectId, ct);
        if (bug is null)
            return Error.NotFound($"No work item {command.WorkItemId} in this project.");
        var developer = user.HasRole(BuiltInRoles.Developer) || user.HasRole(BuiltInRoles.SeniorDeveloper);
        return bug.AnswerReporterQuestion(user.PersonId, developer, command.Answer ?? "");
    }
}
