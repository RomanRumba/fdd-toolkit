using Fdd.Core.Abstractions;
using static System.FormattableString;

namespace Fdd.Core.Domain.Visions;

public enum VisionStatus
{
    /// <summary>Written, or changed since it was approved. Agents do not work on it.</summary>
    Draft,
    /// <summary>A human approved it: agents may add features for it, inside its limits.</summary>
    Approved,
    /// <summary>A check found every criterion met. A human tests the result and merges it.</summary>
    Achieved,
}

/// <summary>What one check found for one criterion.</summary>
public sealed record CriterionResult(int Number, bool Met, string? Evidence);

/// <summary>
/// The end state a human wants for the app: what it is for, what is in and out of scope, and numbered criteria that can
/// be checked. Agents loop over it: add the features that are missing, build them, check the criteria, and again. Only
/// a human writes and approves it; any change makes it a draft again.
/// </summary>
public sealed class Vision : AggregateRoot, IVersioned
{
    public const int TitleLength = 200;
    public const int DefaultMaxFeatures = 20;
    public const int MaxMaxFeatures = 500;
    public const int MaxCriteria = 50;

    private readonly List<VisionCriterion> _criteria = [];

    private Vision() { }

    public Vision(Guid projectId, Guid by)
    {
        ProjectId = projectId;
        CreatedById = by;
    }

    public long Version { get; private set; }
    public Guid ProjectId { get; private set; }
    public string Title { get; private set; } = "";
    public string Content { get; private set; } = "";
    public VisionStatus Status { get; private set; } = VisionStatus.Draft;

    /// <summary>Agents add no more than this many features to the vision.</summary>
    public int MaxFeatures { get; private set; } = DefaultMaxFeatures;

    public Guid CreatedById { get; private set; }
    public Guid? ApprovedById { get; private set; }
    public DateTime? ApprovedAt { get; private set; }
    public DateTime? AchievedAt { get; private set; }

    /// <summary>How many rounds (check, then plan) were started.</summary>
    public int Rounds { get; private set; }

    /// <summary>Who runs the current round, so two runners never plan the same features.</summary>
    public Guid? ClaimedById { get; private set; }
    public DateTime? ClaimExpiresAt { get; private set; }

    public IReadOnlyCollection<VisionCriterion> Criteria => _criteria;

    /// <summary>VIS-1a2b3c4d; the branch that holds the vision's code carries it.</summary>
    public string Ref => "VIS-" + Id.ToString("N")[^8..];

    /// <summary>Writes the vision. It is a draft again, and every criterion must be checked again. Needs criteria loaded.</summary>
    public Result Save(string title, string content, IReadOnlyList<string> criteria, int maxFeatures)
    {
        if (string.IsNullOrWhiteSpace(title) || title.Trim().Length > TitleLength)
            return Error.Invalid($"A vision needs a title of at most {TitleLength} characters.");
        if (string.IsNullOrWhiteSpace(content))
            return Error.Invalid("The vision is empty.");
        if (criteria.Count > MaxCriteria || criteria.Any(string.IsNullOrWhiteSpace))
            return Error.Invalid($"Give at most {MaxCriteria} criteria, each a result that someone can check in the app.");
        if (maxFeatures is < 1 or > MaxMaxFeatures)
            return Error.Invalid($"The most features agents may add is 1 to {MaxMaxFeatures}.");

        Title = title.Trim();
        Content = content.Trim();
        MaxFeatures = maxFeatures;
        foreach (var extra in _criteria.Where(c => c.Number > criteria.Count).ToList())
            _criteria.Remove(extra);
        for (var i = 0; i < criteria.Count; i++)
        {
            if (_criteria.FirstOrDefault(c => c.Number == i + 1) is { } existing)
                existing.Rewrite(criteria[i]);
            else
                _criteria.Add(new VisionCriterion(Id, i + 1, criteria[i]));
        }
        Status = VisionStatus.Draft;
        ApprovedById = null;
        ApprovedAt = null;
        ClearClaim();
        return Result.Ok();
    }

    public Result Approve(Guid by, DateTime now)
    {
        if (Status != VisionStatus.Draft)
            return Error.Conflict($"Only a draft vision is approved; this one is {Status}.");
        if (_criteria.Count == 0)
            return Error.Conflict("The vision has no criteria yet: agents would not know when they are done.");
        if (OpenQuestions(Content) is { Count: > 0 } open)
            return Error.Conflict($"The vision has {open.Count} open question(s), and no agent can ask the user while it works: "
                + $"{string.Join("; ", open)}. Answer them with /vision, then approve.");
        Status = VisionStatus.Approved;
        ApprovedById = by;
        ApprovedAt = now;
        return Result.Ok();
    }

    /// <summary>
    /// The lines under "## Open questions" in the text, except "None": the interview records what the user could not
    /// answer there, and agents must not guess it.
    /// </summary>
    public static IReadOnlyList<string> OpenQuestions(string content)
    {
        var open = new List<string>();
        var inside = false;
        foreach (var raw in content.Split('\n'))
        {
            var line = raw.Trim();
            if (line.StartsWith('#'))
            {
                inside = line.TrimStart('#').Trim().Equals("Open questions", StringComparison.OrdinalIgnoreCase);
                continue;
            }
            var text = line.TrimStart('-', '*', ' ').Trim().TrimEnd('.');
            if (inside && text.Length > 0 && !text.Equals("None", StringComparison.OrdinalIgnoreCase)
                && !text.StartsWith("<!--", StringComparison.Ordinal))
                open.Add(text);
        }
        return open;
    }

    /// <summary>Starts a round: one agent checks the criteria and adds what is missing. The same agent may start it again.</summary>
    public Result StartRound(Guid by, DateTime now, TimeSpan duration)
    {
        if (Status != VisionStatus.Approved)
            return Error.Conflict($"Agents work only on an approved vision; this one is {Status}.");
        if (IsClaimedByOther(by, now))
            return Error.Conflict(Invariant($"Another agent runs a round of this vision until {ClaimExpiresAt:yyyy-MM-dd HH:mm} UTC."));
        Rounds++;
        ClaimedById = by;
        ClaimExpiresAt = now + duration;
        return Result.Ok();
    }

    /// <summary>
    /// Records what a check found, for every criterion, and ends the round. When all are met and no feature of the
    /// vision is open, the vision is achieved. Needs criteria loaded.
    /// </summary>
    public Result RecordCheck(Guid by, IReadOnlyList<CriterionResult> results, int openFeatures, DateTime now)
    {
        if (Status != VisionStatus.Approved)
            return Error.Conflict($"Only an approved vision is checked; this one is {Status}.");
        if (IsClaimedByOther(by, now))
            return Error.Conflict("Another agent runs the current round of this vision.");
        if (!results.Select(r => r.Number).Order().SequenceEqual(_criteria.Select(c => c.Number).Order()))
            return Error.Invalid($"Give one result for each criterion, 1 to {_criteria.Count}.");
        if (results.FirstOrDefault(r => string.IsNullOrWhiteSpace(r.Evidence)) is { } unproven)
            return Error.Invalid($"Criterion {unproven.Number} has no evidence. Say what you ran and what you saw, or what is missing.");
        if (openFeatures > 0 && results.All(r => r.Met))
            return Error.Conflict($"{openFeatures} feature(s) of this vision are still open. The vision is achieved when they are done or cancelled.");

        foreach (var result in results)
            _criteria.Single(c => c.Number == result.Number).Check(result.Met, result.Evidence!, by, now);
        ClearClaim();
        if (results.All(r => r.Met))
        {
            Status = VisionStatus.Achieved;
            AchievedAt = now;
        }
        return Result.Ok();
    }

    private bool IsClaimedByOther(Guid by, DateTime now) => ClaimedById is not null && ClaimedById != by && ClaimExpiresAt > now;

    private void ClearClaim()
    {
        ClaimedById = null;
        ClaimExpiresAt = null;
    }
}
