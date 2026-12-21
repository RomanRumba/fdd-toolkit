using Fdd.Core.Abstractions;
using Fdd.Core.Domain.WorkItems;

namespace Fdd.Core.Features.CodeSync.Commands.RecordDeliveredFeature;

internal sealed class RecordDeliveredFeatureValidator : IValidator<RecordDeliveredFeatureCommand>
{
    public IEnumerable<string> Validate(RecordDeliveredFeatureCommand command)
    {
        if (string.IsNullOrWhiteSpace(command.DeliveredIn))
            yield return "Name the pull request (its URL) or the commit that delivered the feature.";
        else if (command.DeliveredIn.Trim().Length > WorkItem.DeliveredInLength)
            yield return $"deliveredIn is longer than {WorkItem.DeliveredInLength} characters.";
        if (string.IsNullOrWhiteSpace(command.Content))
            yield return "Send the write-up of what the code does.";
        if (command.WorkItemId is null && string.IsNullOrWhiteSpace(command.Title))
            yield return "A new feature needs a title, named as an action, a result and an object.";
        if (command.Title?.Trim().Length > 200)
            yield return "The title is longer than 200 characters.";
        if ((command.ExternalConnectionId is null) != string.IsNullOrWhiteSpace(command.ExternalId))
            yield return "A tracker link needs both the connection and the item id.";
    }
}
