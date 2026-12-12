namespace Fdd.Core.Abstractions;

/// <summary>
/// Checks the shape of a command's input (required fields, lengths, ranges) before the handler runs.
/// Rules that depend on stored data belong in the domain, not here.
/// Put validators next to their handler, in the use case's Internal/ folder; they are registered automatically.
/// </summary>
public interface IValidator<in TCommand>
{
    IEnumerable<string> Validate(TCommand command);
}
