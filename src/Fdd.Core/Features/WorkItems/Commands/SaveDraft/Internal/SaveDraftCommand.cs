using Fdd.Core.Settings;
using Fdd.Core.Abstractions;

namespace Fdd.Core.Features.WorkItems.Commands.SaveDraft;

/// <summary>
/// Saves the interview write-up of a draft feature as a new version in the database. Saving after each
/// block of answers lets an interview be paused and resumed. Returns the version number.
/// </summary>
[AgentStep(SettingKeys.AgentsAddFeature)]
public sealed record SaveDraftCommand(Guid WorkItemId, string Content) : ICommand<Result<int>>;
