using Fdd.Core.Abstractions;

namespace Fdd.Core.Features.Classes.Commands.AddEntry;

internal sealed class AddEntryValidator : IValidator<AddEntryCommand>
{
    public IEnumerable<string> Validate(AddEntryCommand command)
    {
        if (string.IsNullOrWhiteSpace(command.Text))
            yield return "The entry has no text.";
        if (command.Kind is EntryKind.Decision or EntryKind.Note && string.IsNullOrWhiteSpace(command.Reason))
            yield return $"A {command.Kind.ToString().ToLowerInvariant()} is written only with its reason.";
    }
}
