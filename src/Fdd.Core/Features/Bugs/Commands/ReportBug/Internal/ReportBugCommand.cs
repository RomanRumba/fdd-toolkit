using Fdd.Core.Settings;
using Fdd.Core.Abstractions;
using Fdd.Core.Domain.WorkItems;

namespace Fdd.Core.Features.Bugs.Commands.ReportBug;

/// <summary>
/// /new-bug: reports a bug with its title, a short summary, the full report from the interview, and the severity the
/// reporter confirmed. Optionally linked to the one feature it concerns, and to the tracker item it came from (the link
/// is stored like other external links; it does not make the tracker the bug's source). Anyone in the project.
/// Bug fixes need no approval. Returns the bug's id.
/// </summary>
[AgentStep(SettingKeys.AgentsBugs)]
public sealed record ReportBugCommand(
    string Title,
    string Summary,
    string Report,
    Severity Severity,
    Guid? RelatedFeatureId = null,
    Guid? ExternalConnectionId = null,
    string? ExternalId = null) : ICommand<Result<Guid>>;
