using Fdd.Core.Abstractions;

namespace Fdd.Core.Features.WorkItems.Commands.CreateFeature;

internal sealed class CreateFeatureValidator : IValidator<CreateFeatureCommand>
{
    public const int MaxTitleLength = 200;

    public IEnumerable<string> Validate(CreateFeatureCommand command)
    {
        if (string.IsNullOrWhiteSpace(command.Title))
            yield return "A title is required, named as an action, a result and an object, such as \"calculate the total of a sale\".";
        else if (command.Title.Trim().Length > MaxTitleLength)
            yield return $"The title is longer than {MaxTitleLength} characters.";
    }
}
