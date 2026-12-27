using Fdd.Core.Abstractions;
using Fdd.Core.Persistence;
using Fdd.Core.Security;
using Microsoft.EntityFrameworkCore;

namespace Fdd.Core.Features.WorkItems.Commands.AddComment;

internal sealed class AddCommentHandler(FddDbContext db, ICurrentUser user, AgentGuard guard) : ICommandHandler<AddCommentCommand, Result<Guid>>
{
    public async Task<Result<Guid>> Handle(AddCommentCommand command, CancellationToken ct)
    {
        var item = await db.WorkItems.SingleOrDefaultAsync(w => w.Id == command.WorkItemId && w.ProjectId == user.ProjectId, ct);
        if (item is null)
            return Error.NotFound($"No work item {command.WorkItemId} in this project.");
        var added = item.AddComment(user.PersonId, command.Body);
        if (added.IsSuccess && item.WaitsForHuman is not null && !await guard.IsAgentAsync(ct))
            item.HumanActed(); // the answer that agents wait for
        return added;
    }
}
