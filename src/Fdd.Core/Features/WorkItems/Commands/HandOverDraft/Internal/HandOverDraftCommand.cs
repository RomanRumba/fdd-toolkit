using Fdd.Core.Settings;
using Fdd.Core.Abstractions;

namespace Fdd.Core.Features.WorkItems.Commands.HandOverDraft;

/// <summary>
/// Gives a draft feature to another author, who then completes, submits and answers for it: for example a feature a
/// senior developer derived from the domain model, handed to a stakeholder. The author or a project owner; the new
/// author must be someone who may create features (a stakeholder, project owner or senior developer).
/// </summary>
[HumanOnly("agents never add new features.")]
public sealed record HandOverDraftCommand(Guid WorkItemId, Guid ToPersonId) : ICommand<Result>;
