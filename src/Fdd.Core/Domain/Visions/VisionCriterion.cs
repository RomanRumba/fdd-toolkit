namespace Fdd.Core.Domain.Visions;

/// <summary>One numbered result that must be true in the finished app, and what the last check found.</summary>
public sealed class VisionCriterion : Entity
{
    private VisionCriterion() { }

    internal VisionCriterion(Guid visionId, int number, string text)
    {
        VisionId = visionId;
        Number = number;
        Text = text.Trim();
    }

    public Guid VisionId { get; private set; }
    public int Number { get; private set; }
    public string Text { get; private set; } = "";
    public bool IsMet { get; private set; }
    public string? Evidence { get; private set; }
    public Guid? CheckedById { get; private set; }
    public DateTime? CheckedAt { get; private set; }

    internal void Rewrite(string text)
    {
        Text = text.Trim();
        IsMet = false;
        Evidence = null;
        CheckedById = null;
        CheckedAt = null;
    }

    internal void Check(bool met, string evidence, Guid by, DateTime at)
    {
        IsMet = met;
        Evidence = evidence.Trim();
        CheckedById = by;
        CheckedAt = at;
    }
}
