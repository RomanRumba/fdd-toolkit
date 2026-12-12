using Fdd.Core.Abstractions;

namespace Fdd.Core.Features.Bugs.Commands.ReportBug;

internal sealed class ReportBugValidator : IValidator<ReportBugCommand>
{
    public IEnumerable<string> Validate(ReportBugCommand command)
    {
        if (string.IsNullOrWhiteSpace(command.Title))
            yield return "The bug needs a short title saying what goes wrong, e.g. \"Total ignores the discount on refunds\".";
        else if (command.Title.Trim().Length > 200)
            yield return "The title is longer than 200 characters.";
        if (string.IsNullOrWhiteSpace(command.Report))
            yield return "Send the bug report: what happens, the steps, and what is known.";
        if ((command.ExternalConnectionId is null) != string.IsNullOrWhiteSpace(command.ExternalId))
            yield return "A tracker link needs both the connection and the item id.";
    }
}
