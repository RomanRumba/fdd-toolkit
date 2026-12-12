using Fdd.Core.Abstractions;

namespace Fdd.Core.Features.Classes.Commands.MergeClasses;

internal sealed class MergeClassesValidator : IValidator<MergeClassesCommand>
{
    public IEnumerable<string> Validate(MergeClassesCommand command)
    {
        if (string.IsNullOrWhiteSpace(command.Reason))
            yield return "Say why the classes are merged, e.g. \"The table Customers was renamed to Clients.\"";
    }
}
