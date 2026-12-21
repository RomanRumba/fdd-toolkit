using Fdd.Core.Abstractions;
using Fdd.Core.Domain.People;
using Fdd.Core.Domain.Visions;
using Fdd.Core.Settings;

namespace Fdd.Core.Features.Visions.Commands.ApproveVision;

/// <summary>A human approves the vision: agents may now add features for it, inside its limits.</summary>
[RequiresRole(BuiltInRoles.ProjectOwner, BuiltInRoles.Ceo)]
[HumanOnly("a human writes and approves the vision; agents work inside it.")]
public sealed record ApproveVisionCommand : ICommand<Result>;
