using Fdd.Core.Abstractions;

namespace Fdd.Core.Features.WorkItems.Commands.SaveDraft;

internal sealed class SaveDraftValidator : IValidator<SaveDraftCommand>
{
    /// <summary>A feature fits in about two weeks of work; a write-up far beyond this is a sign it should be split.</summary>
    public const int MaxLength = 100_000;

    public IEnumerable<string> Validate(SaveDraftCommand command)
    {
        if (string.IsNullOrWhiteSpace(command.Content))
            yield return "The draft is empty.";
        else if (command.Content.Length > MaxLength)
            yield return FormattableString.Invariant($"The draft is longer than {MaxLength:N0} characters. Consider splitting the feature.");
    }
}
