using Fdd.Core.Abstractions;

namespace Fdd.Core.Domain.Classes;

/// <summary>
/// One class: a table from the imported schema, or a hand-made class for code with no table.
/// Holds the rolling summary an owner agent always loads first.
/// </summary>
public sealed class ClassProfile : AggregateRoot, IVersioned
{
    private ClassProfile() { }

    public Guid ProjectId { get; private set; }
    public string Name { get; private set; } = "";
    public ClassOrigin Origin { get; private set; }

    /// <summary>The table it came from, for imported classes.</summary>
    public string? SourceTable { get; private set; }

    public string Summary { get; private set; } = "";

    /// <summary>The class's members as written in the domain model (one per line), for imported classes.</summary>
    public string Definition { get; private set; } = "";

    /// <summary>Set when developers merge this class into another.</summary>
    public Guid? MergedIntoId { get; private set; }

    public long Version { get; private set; }

    public static ClassProfile FromDiagram(Guid projectId, string name) =>
        New(projectId, name, ClassOrigin.FromDiagram, sourceTable: name);

    public static ClassProfile Manual(Guid projectId, string name) =>
        New(projectId, name, ClassOrigin.Manual, sourceTable: null);

    private static ClassProfile New(Guid projectId, string name, ClassOrigin origin, string? sourceTable)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        return new ClassProfile
        {
            ProjectId = projectId,
            Name = name.Trim(),
            Origin = origin,
            SourceTable = sourceTable,
        };
    }

    /// <summary>
    /// Replaces the summary. The caller passes the version it read; a write from stale data is refused,
    /// so the agent must re-read first.
    /// </summary>
    public Result UpdateSummary(string summary, long expectedVersion)
    {
        if (expectedVersion != Version)
            return Error.Conflict($"Class {Name} changed since it was read (version {expectedVersion}, now {Version}). Re-read it first.");
        Summary = summary?.Trim() ?? "";
        return Result.Ok();
    }

    /// <summary>Replaces the members from a new import of the domain model. Returns whether they changed.</summary>
    public bool SetDefinition(IEnumerable<string> members)
    {
        var definition = string.Join('\n', members.Select(m => m.Trim()).Where(m => m.Length > 0));
        if (definition == Definition)
            return false;
        Definition = definition;
        return true;
    }

    /// <summary>
    /// Merges this class into another, when a table was renamed or two classes turn out to be one. This class stays
    /// (its history is kept) but is no longer listed or reported missing; its knowledge moves to the other class,
    /// which also takes its summary when it has none yet.
    /// </summary>
    /// <summary>When the class's table was dropped on purpose: kept with its knowledge, but no longer listed.</summary>
    public DateTime? RetiredAt { get; private set; }

    /// <summary>Why it was retired, e.g. "The Discount table was dropped; discounts are not sold any more."</summary>
    public string? RetiredReason { get; private set; }

    public bool IsRetired => RetiredAt is not null;

    /// <summary>
    /// Retires a class whose table was dropped on purpose, so agents no longer choose it as an owner and the import
    /// no longer reports it missing. Its knowledge is kept; if the table comes back, the next import revives it.
    /// </summary>
    public Result Retire(string reason, DateTime at)
    {
        if (MergedIntoId is not null)
            return Error.Conflict($"Class {Name} was merged into another class; it is not listed already.");
        if (IsRetired)
            return Error.Conflict($"Class {Name} is retired already.");
        if (string.IsNullOrWhiteSpace(reason))
            return Error.Invalid("Say why the class is retired, e.g. that its table was dropped and why.");
        RetiredAt = at;
        RetiredReason = reason.Trim();
        return Result.Ok();
    }

    /// <summary>Its table is in the diagram again: the class is live again.</summary>
    internal bool Revive()
    {
        if (!IsRetired)
            return false;
        RetiredAt = null;
        RetiredReason = null;
        return true;
    }

    public Result MergeInto(ClassProfile into)
    {
        if (into.Id == Id)
            return Error.Invalid("A class cannot be merged into itself.");
        if (into.ProjectId != ProjectId)
            return Error.NotFound($"No class {into.Id} in this project.");
        if (MergedIntoId is not null)
            return Error.Conflict($"Class {Name} was merged already.");
        if (into.MergedIntoId is not null)
            return Error.Conflict($"Class {into.Name} was merged into another class; merge into that one.");

        MergedIntoId = into.Id;
        if (string.IsNullOrWhiteSpace(into.Summary))
            into.Summary = Summary;
        return Result.Ok();
    }

    /// <summary>
    /// Pins or unpins one of this class's entries. Pinned entries are always loaded by the owner agent.
    /// Protected by the same version check as the summary, so a stale agent cannot undo someone's pin.
    /// </summary>
    public Result Pin(ClassEntry entry, bool pinned, long expectedVersion)
    {
        if (entry.ClassProfileId != Id)
            return Error.Invalid($"That entry belongs to another class, not {Name}.");
        if (expectedVersion != Version)
            return Error.Conflict($"Class {Name} changed since it was read (version {expectedVersion}, now {Version}). Re-read it first.");
        if (entry.IsPinned == pinned)
            return Result.Ok();

        entry.SetPinned(pinned);
        Version++; // marks the profile changed, so the save checks and bumps its version
        return Result.Ok();
    }
}
