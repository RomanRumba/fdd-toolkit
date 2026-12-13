using Fdd.Core.Abstractions;

namespace Fdd.Core.Features.WorkItems.Queries.FindNextJob;

/// <summary>
/// The AI jobs the caller may take now, most urgent first: jobs they already claim, then code reviews, bug fixes,
/// builds, bug assessments, designs and analyses; inside each, critical bugs, then priority, then age. Agents get only
/// the steps the project's agents.* settings allow, and no build that was escalated to a human. Used by next_job,
/// which claims the first one it can.
/// </summary>
public sealed record FindNextJobQuery : IQuery<NextJobs>;

public sealed record NextJobs(IReadOnlyList<NextJob> Jobs);

/// <param name="Skill">The skill that does this job, for example "build" for /build.</param>
public sealed record NextJob(Guid WorkItemId, string Title, string Job, string Skill);
