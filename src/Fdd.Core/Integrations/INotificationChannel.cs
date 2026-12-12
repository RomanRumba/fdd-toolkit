namespace Fdd.Core.Integrations;

/// <summary>A channel the server sends short messages through, such as Slack. One implementation per service type.</summary>
public interface INotificationChannel
{
    string ServiceType { get; }

    /// <summary>Sends one message to one address (for Slack, a member or channel id).</summary>
    /// <exception cref="ExternalSyncException">The channel refused or could not be reached. The message never holds a secret.</exception>
    Task SendAsync(TrackerConnection connection, string address, string text, CancellationToken ct);
}
