namespace Fdd.Core.Domain.Integrations;

public enum ConnectionAuthType
{
    None,
    UsernamePassword,
    PersonalAccessToken,
    ApiKey,
    OAuthClient,
}

/// <summary>
/// A connection to an external service: issue tracker, notification channel, or the attachments share.
/// Credentials are encrypted with a key kept outside the database, are used only by the server,
/// and are never returned to the AI agent or written to logs.
/// </summary>
public sealed class ExternalConnection : AggregateRoot
{
    private ExternalConnection() { }

    public ExternalConnection(
        Guid projectId, string name, string serviceType, string baseUrl, ConnectionAuthType authType, string encryptedCredentials)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(serviceType);
        ProjectId = projectId;
        Name = name.Trim();
        ServiceType = serviceType.Trim();
        BaseUrl = baseUrl?.Trim() ?? "";
        AuthType = authType;
        EncryptedCredentials = encryptedCredentials ?? "";
    }

    public Guid ProjectId { get; private set; }
    public string Name { get; private set; } = "";

    /// <summary>For example AzureDevOps, Slack, Zendesk or FileShare.</summary>
    public string ServiceType { get; private set; } = "";

    public string BaseUrl { get; private set; } = "";
    public ConnectionAuthType AuthType { get; private set; }

    /// <summary>Ciphertext only. Decrypted by Security/CredentialProtector inside the server.</summary>
    public string EncryptedCredentials { get; private set; } = "";

    /// <summary>How work items map to the external system's items and fields (JSON), for issue trackers. Null: no sync.</summary>
    public string? SyncMapping { get; private set; }

    public void ReplaceCredentials(string encryptedCredentials) => EncryptedCredentials = encryptedCredentials;

    public void SetSyncMapping(string? json) => SyncMapping = string.IsNullOrWhiteSpace(json) ? null : json;

    /// <summary>
    /// Which events send a message on this channel, and the message templates (JSON). Set on at most one connection
    /// per project: the project's active notification channel. Null: not the active channel.
    /// </summary>
    public string? NotificationRules { get; private set; }

    public void SetNotificationRules(string? json) => NotificationRules = string.IsNullOrWhiteSpace(json) ? null : json;
}

/// <summary>Service types the toolkit knows. Only issue trackers sync work items.</summary>
public static class ServiceTypes
{
    public const string AzureDevOps = "azure-devops";
    public const string GitHub = "github";
    public const string Jira = "jira";
    public const string Slack = "slack";
    public const string FileShare = "file-share";

    public static readonly IReadOnlyList<string> All = [AzureDevOps, GitHub, Jira, Slack, FileShare];

    public static readonly IReadOnlySet<string> Trackers = new HashSet<string> { AzureDevOps, GitHub, Jira };

    public static readonly IReadOnlySet<string> Channels = new HashSet<string> { Slack };
}
