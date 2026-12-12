namespace Fdd.Core.Domain.People;

/// <summary>
/// A person's settings in one project: how that project's notification channel reaches them, and whether they hear
/// about features that touch the core system. Per project, because two projects on one server can use two Slack
/// workspaces, with a different member id in each. A person without a row has no address and no core notices.
/// </summary>
public sealed class MemberSettings : Entity
{
    private MemberSettings() { }

    public MemberSettings(Guid projectId, Guid personId)
    {
        ProjectId = projectId;
        PersonId = personId;
    }

    public Guid ProjectId { get; private set; }
    public Guid PersonId { get; private set; }

    /// <summary>The person's address on this project's notification channel, such as a Slack member id.</summary>
    public string? NotificationAddress { get; private set; }

    /// <summary>Notified when a feature in this project is likely to touch the core system.</summary>
    public bool NotifyOnCoreFeatures { get; private set; }

    /// <summary>Changes the given fields; null leaves a field as it is, and an empty address clears it.</summary>
    public void Update(string? notificationAddress, bool? notifyOnCoreFeatures)
    {
        if (notificationAddress is not null)
            NotificationAddress = notificationAddress.Trim().Length == 0 ? null : notificationAddress.Trim();
        if (notifyOnCoreFeatures is { } notify)
            NotifyOnCoreFeatures = notify;
    }
}
