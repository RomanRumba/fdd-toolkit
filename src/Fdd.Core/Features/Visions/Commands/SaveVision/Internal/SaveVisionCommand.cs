using Fdd.Core.Abstractions;
using Fdd.Core.Domain.People;
using Fdd.Core.Domain.Visions;
using Fdd.Core.Settings;

namespace Fdd.Core.Features.Visions.Commands.SaveVision;

/// <summary>Writes the project's vision, as a draft. When the last vision is achieved, this starts a new one.</summary>
[RequiresRole(BuiltInRoles.Stakeholder, BuiltInRoles.ProjectOwner)]
[HumanOnly("a human writes and approves the vision; agents work inside it.")]
public sealed record SaveVisionCommand(string Title, string Content, IReadOnlyList<string> Criteria, int? MaxFeatures = null) : ICommand<Result>;
