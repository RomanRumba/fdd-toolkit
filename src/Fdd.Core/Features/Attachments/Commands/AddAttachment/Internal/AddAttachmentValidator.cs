using Fdd.Core.Abstractions;
using Fdd.Core.Domain.Integrations;

namespace Fdd.Core.Features.Attachments.Commands.AddAttachment;

internal sealed class AddAttachmentValidator : IValidator<AddAttachmentCommand>
{
    public IEnumerable<string> Validate(AddAttachmentCommand command)
    {
        if (string.IsNullOrWhiteSpace(command.FileName) || AttachmentStore.SafeFileName(command.FileName).Length == 0)
            yield return "The file needs a name, e.g. checkout-error.png.";
        if (string.IsNullOrWhiteSpace(command.Description))
            yield return "Describe what the file shows (the screen, the error text, the steps), so the record reads without the file.";
        else if (command.Description.Trim().Length > Attachment.DescriptionLength)
            yield return $"The description is at most {Attachment.DescriptionLength} characters.";
    }
}
