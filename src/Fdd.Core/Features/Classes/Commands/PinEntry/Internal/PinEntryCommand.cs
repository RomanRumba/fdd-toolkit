using Fdd.Core.Abstractions;
using Fdd.Core.Domain.People;

namespace Fdd.Core.Features.Classes.Commands.PinEntry;

/// <summary>
/// Pins or unpins a class entry; pinned entries are always loaded, regardless of age. Pass the class version you
/// read: a pin from stale data is refused.
/// </summary>
[RequiresRole(BuiltInRoles.Developer, BuiltInRoles.SeniorDeveloper)]
public sealed record PinEntryCommand(Guid EntryId, bool Pinned, long ExpectedClassVersion) : ICommand<Result>;
