using Fdd.Core.Abstractions;
using Fdd.Core.Domain.WorkItems;

namespace Fdd.Core.Features.FeatureSets.Queries.GetProgress;

/// <summary>
/// FDD's progress report. Each feature is as far as the milestones it reached (see <see cref="FeatureProgress"/>).
/// Features are grouped by feature set and the sets by subject area: the "parking lot", one box per set with its
/// percentage, its chief programmer, its planned month, and whether it is late. Like FDD's features list, the report
/// holds approved features: proposals (drafts, and features waiting for approval) are only counted, as
/// <c>Proposed</c>; rejected and cancelled features and bugs are left out. Not started means nothing past the domain
/// walkthrough. With <see cref="Details"/>, or for one set, each feature is listed with its milestones.
/// </summary>
public sealed record GetProgressQuery(Guid? FeatureSetId = null, bool Details = false) : IQuery<Result<ProgressReport>>;

/// <param name="Proposed">Drafts and features waiting for approval: not on the list yet, so in no percentage.</param>
public sealed record ProgressReport(
    int Percent,
    int Features,
    int Completed,
    int InProgress,
    int NotStarted,
    int Proposed,
    int LateSets,
    IReadOnlyList<SubjectAreaProgress> SubjectAreas,
    IReadOnlyList<FeatureProgressView>? FeatureDetails);

/// <param name="Name">Null for sets without a subject area.</param>
public sealed record SubjectAreaProgress(string? Name, int Percent, IReadOnlyList<FeatureSetProgress> Sets);

/// <param name="Id">Null for the features in no set.</param>
/// <param name="PlannedFinish">The planned month, "yyyy-MM".</param>
public sealed record FeatureSetProgress(
    Guid? Id,
    string Name,
    string? ChiefProgrammer,
    string? PlannedFinish,
    int Percent,
    int Features,
    int Completed,
    int InProgress,
    int NotStarted,
    int Proposed,
    ParkingLotState State);

/// <summary>The colour of a set's box in FDD's parking lot report.</summary>
public enum ParkingLotState
{
    /// <summary>No approved features yet (there can be proposals).</summary>
    Empty,
    /// <summary>Approved features, none designed yet.</summary>
    NotStarted,
    InProgress,
    /// <summary>The planned month is over and the set is not finished: needs attention.</summary>
    Late,
    Completed,
}

/// <param name="Next">The next milestone to reach; null when completed.</param>
/// <param name="Reached">The milestones reached, with when (the date can be unknown for data from before this report).</param>
public sealed record FeatureProgressView(
    Guid Id,
    string Ref,
    string Title,
    WorkItemStatus Status,
    int Percent,
    FddMilestone? Next,
    string? FeatureSet,
    int? Priority,
    string? ClaimedBy,
    int TasksDone,
    int TasksTotal,
    IReadOnlyDictionary<FddMilestone, DateTime?> Reached);
