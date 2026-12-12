namespace Fdd.Core.Domain.WorkItems;

/// <summary>
/// FDD's grouping of features (process 2, build a features list): a feature set is a business activity, named like
/// "Selling a product", and belongs to a subject area such as "Sales". In planning (process 3) a set gets a chief
/// programmer, who leads its features through design and build, and a month it is planned to be finished by. The
/// progress report shows one box per set (the "parking lot"), with how far it is and whether it is late.
/// </summary>
public sealed class FeatureSet : AggregateRoot
{
    public const int NameLength = 200;

    private FeatureSet() { }

    public FeatureSet(Guid projectId, string name, string? subjectArea)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ProjectId = projectId;
        Name = name.Trim();
        SubjectArea = Clean(subjectArea);
    }

    public Guid ProjectId { get; private set; }
    public string Name { get; private set; } = "";

    /// <summary>The larger area the set belongs to, e.g. "Sales"; null when the project does not use areas.</summary>
    public string? SubjectArea { get; private set; }

    /// <summary>The developer who leads the set's features through design and build.</summary>
    public Guid? ChiefProgrammerId { get; private set; }

    /// <summary>The month the set is planned to be finished by, as its first day; null when not planned.</summary>
    public DateOnly? PlannedFinish { get; private set; }

    public void Rename(string name, string? subjectArea)
    {
        if (!string.IsNullOrWhiteSpace(name))
            Name = name.Trim();
        if (subjectArea is not null)
            SubjectArea = Clean(subjectArea);
    }

    public void Plan(Guid? chiefProgrammerId, DateOnly? plannedFinish)
    {
        ChiefProgrammerId = chiefProgrammerId;
        PlannedFinish = plannedFinish is { } month ? new DateOnly(month.Year, month.Month, 1) : null;
    }

    /// <summary>Late when the planned month is over and the set is not finished.</summary>
    public bool IsLate(int percent, DateOnly today) =>
        PlannedFinish is { } month && percent < 100 && today > month.AddMonths(1).AddDays(-1);

    private static string? Clean(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
}
