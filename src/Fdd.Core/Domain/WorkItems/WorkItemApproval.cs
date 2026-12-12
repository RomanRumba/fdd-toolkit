namespace Fdd.Core.Domain.WorkItems;

/// <summary>
/// One required approval: from a named person or from anyone holding a role.
/// Each approver records their own decision. A new round starts on a full update.
/// </summary>
public sealed class WorkItemApproval : Entity, IWorkItemPart
{
    private WorkItemApproval() { }

    internal WorkItemApproval(Guid workItemId, ApprovalStage stage, int round, Guid? personId, Guid? roleId)
    {
        if (personId is null == roleId is null)
            throw new ArgumentException("An approval is requested from exactly one person or one role.");
        WorkItemId = workItemId;
        Stage = stage;
        Round = round;
        ApproverPersonId = personId;
        ApproverRoleId = roleId;
    }

    public Guid WorkItemId { get; private set; }
    public ApprovalStage Stage { get; private set; }
    public int Round { get; private set; }

    public Guid? ApproverPersonId { get; private set; }
    public Guid? ApproverRoleId { get; private set; }

    public ApprovalDecision Decision { get; private set; } = ApprovalDecision.Pending;
    public Guid? DecidedById { get; private set; }
    public DateTime? DecidedAt { get; private set; }
    public string? Reason { get; private set; }

    public bool IsFor(ApproverRef approver) =>
        ApproverPersonId == approver.PersonId && ApproverRoleId == approver.RoleId;

    /// <summary>Whether this request can be answered by the person: named directly, or through a role they hold.</summary>
    public bool CanBeDecidedBy(Approver approver) =>
        ApproverPersonId == approver.PersonId ||
        (ApproverRoleId is { } role && approver.RoleIds.Contains(role));

    /// <summary>Records or changes a decision. A reviewer may change their vote while the round is open.</summary>
    internal void Decide(Guid personId, ApprovalDecision decision, string? reason, DateTime at)
    {
        if (decision == ApprovalDecision.Pending)
            throw new ArgumentException("A decision is approved or rejected.", nameof(decision));
        Decision = decision;
        DecidedById = personId;
        DecidedAt = at;
        Reason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
    }
}
