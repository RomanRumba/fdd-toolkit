using Fdd.Core.Abstractions;
using Fdd.Core.Domain.WorkItems;

namespace Fdd.Core.Features.HandOff.Queries.GetHandOff;

/// <summary>
/// What `fdd agent hand-off` can take now: the approved features that are not finished, and for each one whether an
/// agent can go on with it, or what it waits for. Features of a vision are not in the list.
/// </summary>
/// <param name="Feature">Only this feature, whatever its status: a work item id or a ref (FDD-1a2b3c4d).</param>
public sealed record GetHandOffQuery(string? Feature = null) : IQuery<Result<HandOffView>>;

/// <param name="Blockers">Settings that stop agents from finishing a feature on their own.</param>
/// <param name="Pauses">Steps that wait for a human while agents work.</param>
public sealed record HandOffView(IReadOnlyList<HandOffFeature> Features, IReadOnlyList<string> Blockers, IReadOnlyList<string> Pauses, HandOffSettings Settings);

/// <summary>The project settings that a runner needs. The commands are empty when the project did not save them.</summary>
/// <param name="AgentsComplete">Agents decide that a feature is complete, and then merge it. False: a human approves each result.</param>
/// <param name="PauseWhenWaiting">The number of built features waiting for approval at which a hand-off pauses; 0 is never.</param>
public sealed record HandOffSettings(
    string TestCommand, string StyleCommand, string MainBranch, bool FeatureBranches, bool AgentsComplete, int PauseWhenWaiting);

/// <param name="IsBuilt">Finished, or built with a passed review.</param>
/// <param name="IsFromOutside">Built outside the toolkit, so no commit carries its ref.</param>
public sealed record NeededFeature(string Ref, string Title, bool IsBuilt, bool IsFromOutside);

/// <param name="Version">Changes with every change to the feature, so a runner sees when somebody acted on it.</param>
/// <param name="Job">The job an agent does next, when there is one.</param>
/// <param name="Reason">Why no agent goes on with it now; null when it is ready.</param>
/// <param name="IsClaimed">Somebody holds the job now.</param>
/// <param name="IsBuilt">The code is built and its review passed; the completion is left.</param>
/// <param name="AsBuilt">How the code differs from the design.</param>
/// <param name="Needs">The features it builds on.</param>
public sealed record HandOffFeature(
    Guid Id, string Ref, string Title, WorkItemStatus Status, long Version, HandOffState State, string? Job, string? Reason, bool IsClaimed,
    bool IsBuilt = false, string? AsBuilt = null, IReadOnlyList<NeededFeature>? Needs = null);

public enum HandOffState
{
    /// <summary>An agent can take the next job.</summary>
    Ready,
    /// <summary>Somebody holds the job now.</summary>
    AtWork,
    WaitsForHuman,
    /// <summary>It is built and reviewed, and a human approves the result.</summary>
    WaitsForApproval,
    /// <summary>It builds on a feature that is not built.</summary>
    WaitsForFeature,
    NotApproved,
    Finished,
}
