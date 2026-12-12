using Fdd.Core.Abstractions;

namespace Fdd.Core.Features.People.Commands.UpdatePerson;

/// <summary>
/// Changes a person's name, email, notification address or core-feature notification flag. Everyone can change
/// their own details; changing someone else's needs an admin, the CEO or a project owner. Name and email are shared by
/// every project the person is in, so for someone also in another project only they change those. The notification
/// address and flag are this project's own. Null leaves a field as it is.
/// </summary>
public sealed record UpdatePersonCommand(
    Guid PersonId,
    string? Name,
    string? Email,
    string? NotificationAddress,
    bool? NotifyOnCoreFeatures) : ICommand<Result>;
