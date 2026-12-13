using Fdd.Core.Settings;
using Fdd.Core.Abstractions;
using Fdd.Core.Domain.WorkItems;

namespace Fdd.Core.Features.WorkItems.Commands.SubmitFeature;

/// <summary>
/// Sends a draft feature for approval and names the required approvers, people or roles.
/// Only the author can submit; the domain checks that.
/// </summary>
[HumanOnly("agents never add new features.")]
public sealed record SubmitFeatureCommand(Guid WorkItemId, IReadOnlyList<ApproverRef> Approvers) : ICommand<Result>;
