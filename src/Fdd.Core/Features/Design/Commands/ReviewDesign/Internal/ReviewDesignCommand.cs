using Fdd.Core.Settings;
using Fdd.Core.Abstractions;
using Fdd.Core.Domain.People;
using Fdd.Core.Domain.WorkItems;

namespace Fdd.Core.Features.Design.Commands.ReviewDesign;

/// <summary>
/// A senior developer approves a design, or asks for changes with a reason. An approved design (or one that needs no
/// review) is ready for /build; asking for changes sends it back to the designer.
/// </summary>
[RequiresRole(BuiltInRoles.SeniorDeveloper)]
[AgentStep(SettingKeys.AgentsDesignReview)]
[DecidesGate]
public sealed record ReviewDesignCommand(Guid WorkItemId, ApprovalDecision Decision, string? Reason) : ICommand<Result<DesignState>>;
