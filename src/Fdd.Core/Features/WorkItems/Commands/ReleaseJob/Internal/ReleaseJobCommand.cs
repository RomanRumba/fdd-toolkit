using Fdd.Core.Abstractions;

namespace Fdd.Core.Features.WorkItems.Commands.ReleaseJob;

/// <summary>Gives up a claim, so another developer can take the job. The claimant or a project owner.</summary>
public sealed record ReleaseJobCommand(Guid WorkItemId) : ICommand<Result>;
