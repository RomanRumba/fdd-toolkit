using System.Text.RegularExpressions;
using Fdd.Core.Abstractions;

namespace Fdd.Core.Features.Classes.Commands.CreateClass;

internal sealed partial class CreateClassValidator : IValidator<CreateClassCommand>
{
    public IEnumerable<string> Validate(CreateClassCommand command)
    {
        if (!ClassName().IsMatch(command.Name?.Trim() ?? ""))
            yield return "A class name is one word of letters, digits and underscores, e.g. CheckoutPage or PaymentService.";
    }

    [GeneratedRegex(@"^[A-Za-z_][A-Za-z0-9_]{0,199}$")]
    private static partial Regex ClassName();
}
