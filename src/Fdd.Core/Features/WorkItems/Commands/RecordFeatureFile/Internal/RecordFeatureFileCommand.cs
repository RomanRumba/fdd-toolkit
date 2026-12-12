using Fdd.Core.Abstractions;

namespace Fdd.Core.Features.WorkItems.Commands.RecordFeatureFile;

/// <summary>
/// The agent reports where it wrote the feature file in the repo. The server never writes files itself;
/// it keeps the path so it can tell agents where the file is.
/// </summary>
public sealed record RecordFeatureFileCommand(Guid WorkItemId, string Path) : ICommand<Result>;
