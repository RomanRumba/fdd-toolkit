using Fdd.Core.Abstractions;

namespace Fdd.Core.Features.Connections.Commands.SendTestNotification;

/// <summary>
/// Sends a test message to the caller through the project's notification channel, to check the channel and their
/// address. Returns where it was sent.
/// </summary>
public sealed record SendTestNotificationCommand : ICommand<Result<string>>;
