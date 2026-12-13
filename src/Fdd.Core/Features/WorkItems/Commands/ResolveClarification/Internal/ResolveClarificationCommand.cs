using Fdd.Core.Settings;
using Fdd.Core.Abstractions;

namespace Fdd.Core.Features.WorkItems.Commands.ResolveClarification;

/// <summary>
/// Stakeholders answer a clarification request with the revised write-up. If the use case changed materially
/// (judged against the approved version; a stakeholder can override), the feature needs approval again;
/// otherwise it goes straight back to analysis.
/// </summary>
[AgentStep(SettingKeys.AgentsClarifyFeature)]
public sealed record ResolveClarificationCommand(Guid WorkItemId, string Content, bool MaterialChange) : ICommand<Result>;
