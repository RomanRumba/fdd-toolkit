using Fdd.Core.Abstractions;
using Fdd.Core.Features.WorkItems.Queries.ListSessionStart;

namespace Fdd.Core.Features.People.Queries.GetAgentActivity;

/// <summary>What the project's AI agents do now, what they did in the last days, and what waits for a human.</summary>
public sealed record GetAgentActivityQuery(int Days = 7) : IQuery<AgentActivity>;

public sealed record AgentActivity(
    int Days,
    IReadOnlyList<AgentReport> Agents,
    IReadOnlyList<WaitingItem> WaitingForHumanConfirmation,
    IReadOnlyList<WaitingItem> EscalatedToHumans);

/// <summary>One agent: its claims now, and the status changes it made in the period, newest first.</summary>
public sealed record AgentReport(
    Guid Id,
    string Name,
    IReadOnlyList<string> Roles,
    IReadOnlyList<AgentClaim> WorkingOn,
    IReadOnlyList<AgentStep> Recent);

public sealed record AgentClaim(Guid WorkItemId, string Ref, string Title, string? Job, string Status, DateTime ClaimExpiresAt);

public sealed record AgentStep(Guid WorkItemId, string Ref, string Title, string? From, string To, DateTime At);
