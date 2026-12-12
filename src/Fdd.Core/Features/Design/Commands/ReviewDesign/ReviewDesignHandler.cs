using Fdd.Core.Abstractions;
using Fdd.Core.Domain.WorkItems;
using Fdd.Core.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Fdd.Core.Features.Design.Commands.ReviewDesign;

internal sealed class ReviewDesignHandler(FddDbContext db, ICurrentUser user, TimeProvider clock)
    : ICommandHandler<ReviewDesignCommand, Result<DesignState>>
{
    public async Task<Result<DesignState>> Handle(ReviewDesignCommand command, CancellationToken ct)
    {
        var item = await db.WorkItems
            .Include(w => w.Approvals)
            .SingleOrDefaultAsync(w => w.Id == command.WorkItemId && w.ProjectId == user.ProjectId, ct);
        if (item is null)
            return Error.NotFound($"No work item {command.WorkItemId} in this project.");

        var settings = await db.LoadSettingsAsync(user.ProjectId, ct);
        var reviewer = new Approver(user.PersonId, await db.LoadRoleIdsAsync(user.PersonId, user.ProjectId, ct));
        var reviewed = item.ReviewDesign(reviewer, command.Decision, command.Reason, settings, clock.GetUtcNow().UtcDateTime);
        return reviewed.IsSuccess ? item.DesignState(settings) : reviewed.Error;
    }
}
