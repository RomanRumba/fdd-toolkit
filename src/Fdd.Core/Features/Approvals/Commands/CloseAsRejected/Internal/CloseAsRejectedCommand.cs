using Fdd.Core.Settings;
using Fdd.Core.Abstractions;

namespace Fdd.Core.Features.Approvals.Commands.CloseAsRejected;

/// <summary>
/// Makes a blocking rejection final. Only the author or a project owner, and only while a rejection stands.
/// The draft stays in the database, so the full record stays available.
/// </summary>
[AgentStep(SettingKeys.AgentsApproveFeature)]
public sealed record CloseAsRejectedCommand(Guid WorkItemId, string Reason) : ICommand<Result>;
