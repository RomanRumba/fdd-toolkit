using Fdd.Core.Settings;
using Fdd.Core.Abstractions;

namespace Fdd.Core.Features.Bugs.Commands.AnswerReporterQuestion;

/// <summary>
/// Answers the open question on a bug, and the bug is back in the work queue. The reporter answers; a developer may
/// answer for them (e.g. after a call) or withdraw the question by saying why.
/// </summary>
[AgentStep(SettingKeys.AgentsBugs)]
public sealed record AnswerReporterQuestionCommand(Guid WorkItemId, string Answer) : ICommand<Result>;
