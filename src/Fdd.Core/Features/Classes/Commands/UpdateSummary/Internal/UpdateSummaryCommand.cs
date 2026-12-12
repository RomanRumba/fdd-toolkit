using Fdd.Core.Abstractions;
using Fdd.Core.Domain.People;

namespace Fdd.Core.Features.Classes.Commands.UpdateSummary;

/// <summary>
/// Replaces a class's rolling summary, which an owner agent always loads first. Pass the class version you read:
/// a write from stale data is refused, and you must re-read first.
/// </summary>
[RequiresRole(BuiltInRoles.Developer, BuiltInRoles.SeniorDeveloper)]
public sealed record UpdateSummaryCommand(Guid ClassId, string Summary, long ExpectedVersion) : ICommand<Result>;
