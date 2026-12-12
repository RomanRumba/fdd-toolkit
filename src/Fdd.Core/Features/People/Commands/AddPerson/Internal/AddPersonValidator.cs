using Fdd.Core.Abstractions;

namespace Fdd.Core.Features.People.Commands.AddPerson;

internal sealed class AddPersonValidator : IValidator<AddPersonCommand>
{
    public IEnumerable<string> Validate(AddPersonCommand command)
    {
        if (string.IsNullOrWhiteSpace(command.Name))
            yield return "The person needs a name.";
        if (string.IsNullOrWhiteSpace(command.Email) || !command.Email.Contains('@'))
            yield return "The person needs a valid email.";
        if (command.Roles.Count == 0)
            yield return "Give the person at least one role.";
    }
}
