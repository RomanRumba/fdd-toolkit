using Fdd.Core.Settings;
using Fdd.Core.Abstractions;
using Fdd.Core.Domain.People;

namespace Fdd.Core.Features.Build.Commands.SubmitForReview;

/// <summary>
/// Sends the built code for review by a fresh agent, when the project reviews code before completion. Every task must
/// be done or skipped. The summary tells the reviewer what changed and where.
/// </summary>
[RequiresRole(BuiltInRoles.Developer, BuiltInRoles.SeniorDeveloper)]
[AgentStep(SettingKeys.AgentsBuild)]
[EndsStage]
public sealed record SubmitForReviewCommand(Guid WorkItemId, string Summary) : ICommand<Result>;
