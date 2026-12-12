using Fdd.Core.Abstractions;

namespace Fdd.Core.Features.Analysis.Commands.SaveAnalysis;

internal sealed class SaveAnalysisValidator : IValidator<SaveAnalysisCommand>
{
    public IEnumerable<string> Validate(SaveAnalysisCommand command)
    {
        if (command.Requirements is null || command.Requirements.Count == 0)
            yield return "Record the requirements.";
        if (command.TouchedClassIds is null || command.TouchedClassIds.Count == 0)
            yield return "Name the classes the feature touches; create one by hand for code with no table.";
        if (command.SchemaChanges?.Any(s => string.IsNullOrWhiteSpace(s.Description)) == true)
            yield return "A schema change has no description.";
        if (string.IsNullOrWhiteSpace(command.CoreReasons))
            yield return "Give the reasons for the core likelihood.";
    }
}
