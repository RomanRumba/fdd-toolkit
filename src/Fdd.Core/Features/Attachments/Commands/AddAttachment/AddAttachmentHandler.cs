using Fdd.Core.Abstractions;
using Fdd.Core.Domain.Integrations;
using Fdd.Core.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Fdd.Core.Features.Attachments.Commands.AddAttachment;

internal sealed class AddAttachmentHandler(FddDbContext db, ICurrentUser user)
    : ICommandHandler<AddAttachmentCommand, Result<AddedAttachment>>
{
    public async Task<Result<AddedAttachment>> Handle(AddAttachmentCommand command, CancellationToken ct)
    {
        var item = await db.WorkItems.AsNoTracking()
            .Where(w => w.Id == command.WorkItemId && w.ProjectId == user.ProjectId)
            .Select(w => new { w.Id, w.Status })
            .SingleOrDefaultAsync(ct);
        if (item is null)
            return Error.NotFound($"No work item {command.WorkItemId} in this project.");
        if (AttachmentStore.Closed.Contains(item.Status))
            return Error.Conflict($"The work item is {item.Status}; its record is archived. Attach to a new feature or bug linked to it.");

        var share = await AttachmentStore.ConnectionAsync(db, user.ProjectId, command.Connection, ct);
        if (!share.IsSuccess)
            return share.Error;

        var fileName = AttachmentStore.SafeFileName(command.FileName);
        var contentType = string.IsNullOrWhiteSpace(command.ContentType)
            ? AttachmentStore.GuessContentType(fileName)
            : command.ContentType.Trim().ToLowerInvariant();
        var attachment = new Attachment(item.Id, share.Value.Id, fileName, contentType, command.Description, user.PersonId);
        db.Attachments.Add(attachment);

        return new AddedAttachment(attachment.Id, fileName, contentType, attachment.Location,
            AttachmentStore.FullPath(share.Value.BaseUrl, attachment.Location), share.Value.Name);
    }
}
