using Fdd.Core.Abstractions;

namespace Fdd.Core.Features.Panel.Queries.ListPanelExperts;

/// <summary>The experts that an agent panel can have in this project, and the experts of each review gate.</summary>
public sealed record ListPanelExpertsQuery : IQuery<PanelSetup>;

public sealed record PanelSetup(IReadOnlyList<GateExperts> Gates, IReadOnlyList<ExpertInfo> Experts);

/// <summary>The experts of one gate, and the setting that names them.</summary>
public sealed record GateExperts(Domain.WorkItems.ReviewGate Gate, string Setting, IReadOnlyList<string> Experts);

/// <summary>One expert. Instructions are null for a built-in one: the panel-review skill has them.</summary>
public sealed record ExpertInfo(string Name, bool BuiltIn, string? Instructions);
