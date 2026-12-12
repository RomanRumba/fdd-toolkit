using Fdd.Core.Abstractions;

namespace Fdd.Core.Features.WorkItems.Commands.RecordFeatureFile;

internal sealed class RecordFeatureFileValidator : IValidator<RecordFeatureFileCommand>
{
    public IEnumerable<string> Validate(RecordFeatureFileCommand command)
    {
        var path = Normalize(command.Path);
        if (!path.StartsWith("docs/features/", StringComparison.Ordinal) || !path.EndsWith(".md", StringComparison.OrdinalIgnoreCase))
            yield return "The feature file is a .md file under docs/features/, given relative to the repo root.";
        else if (path.Split('/').Any(part => part is "" or "." or ".."))
            yield return "The path must not contain empty, '.' or '..' parts.";
    }

    internal static string Normalize(string? path) => (path ?? "").Trim().Replace('\\', '/');
}
