using Fdd.Core.Abstractions;
using Fdd.Core.Domain.People;
using Fdd.Core.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Fdd.Core.Features.Attachments.Commands.RemoveAttachment;

internal sealed class RemoveAttachmentHandler(FddDbContext db, ICurrentUser user)
    : ICommandHandler<RemoveAttachmentCommand, Result<RemovedAttachment>>
{
    private static readonly string[] MayRemoveAny = [BuiltInRoles.Developer, BuiltInRoles.SeniorDeveloper, BuiltInRoles.ProjectOwner];

    public async Task<Result<RemovedAttachment>> Handle(RemoveAttachmentCommand command, CancellationToken ct)
    {
        var found = await (
                from a in db.Attachments
                join w in db.WorkItems on a.WorkItemId equals w.Id
                join c in db.ExternalConnections on a.ConnectionId equals c.Id
                where a.Id == command.AttachmentId && w.ProjectId == user.ProjectId
                select new { Attachment = a, w.Status, c.BaseUrl })
            .SingleOrDefaultAsync(ct);
        if (found is null)
            return Error.NotFound($"No attachment {command.AttachmentId} in this project.");
        if (AttachmentStore.Closed.Contains(found.Status))
            return Error.Conflict($"The work item is {found.Status}; its record is archived and keeps its attachments.");
        if (found.Attachment.AddedById != user.PersonId && !MayRemoveAny.Any(user.HasRole))
            return Error.Denied("Only the person who added it, a developer or the project owner can remove an attachment.");

        db.Attachments.Remove(found.Attachment);
        return new RemovedAttachment(found.Attachment.Id, found.Attachment.FileName,
            AttachmentStore.FullPath(found.BaseUrl, found.Attachment.Location));
    }
}
