using Fdd.Core.Abstractions;

namespace Fdd.Core.Features.WorkItems.Queries.FindNextJob;

/// <summary>
/// The AI jobs the caller may take now, most urgent first: jobs they already claim, then code reviews, bug fixes,
/// builds, bug assessments, designs and analyses; inside each, critical bugs, then priority, then age. Agents get only
/// the steps the project's agents.* settings allow, and no build that was escalated to a human. Used by next_job,
/// which claims the first one it can.
/// </summary>
/// <param name="Vision">
/// True: only jobs on features of the approved vision. False: an agent gets none of those, because the code of a vision
/// is built on its own branch by `fdd agent loop`. Humans see every job.
/// </param>
/// <param name="HandOff">
/// True: only approved features that are not of a vision, for `fdd agent hand-off`. A feature waits for the ones it
/// builds on, and a build that a human holds is not taken (see get_hand_off).
/// </param>
/// <param name="Feature">With <paramref name="HandOff"/>: only this feature, also when a human started its build.</param>
public sealed record FindNextJobQuery(bool Vision = false, bool HandOff = false, Guid? Feature = null) : IQuery<NextJobs>;

public sealed record NextJobs(IReadOnlyList<NextJob> Jobs);

/// <param name="Skill">The skill that does this job, for example "build" for /build.</param>
public sealed record NextJob(Guid WorkItemId, string Title, string Job, string Skill);
