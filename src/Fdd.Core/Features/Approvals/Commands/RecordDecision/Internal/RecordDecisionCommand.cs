using Fdd.Core.Settings;
using Fdd.Core.Abstractions;
using Fdd.Core.Domain.WorkItems;

namespace Fdd.Core.Features.Approvals.Commands.RecordDecision;

/// <summary>
/// An approver approves or rejects a feature waiting for approval. A rejection needs a reason.
/// When the approval rules are met, the feature is accepted in the same step.
/// </summary>
[AgentStep(SettingKeys.AgentsApproveFeature)]
[DecidesGate]
public sealed record RecordDecisionCommand(Guid WorkItemId, ApprovalDecision Decision, string? Reason) : ICommand<Result>;
