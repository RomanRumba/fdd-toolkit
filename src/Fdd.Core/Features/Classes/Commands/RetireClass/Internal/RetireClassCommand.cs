using Fdd.Core.Abstractions;
using Fdd.Core.Domain.People;

namespace Fdd.Core.Features.Classes.Commands.RetireClass;

/// <summary>
/// Retires a class whose table was dropped on purpose (the import reports it missing from the diagram), so agents no
/// longer find it or choose it as an owner, and the import stops reporting it. Its knowledge is kept and still read
/// by id; if the table comes back, the next import revives the class.
/// </summary>
[RequiresRole(BuiltInRoles.Developer, BuiltInRoles.SeniorDeveloper, BuiltInRoles.DbaAdmin)]
public sealed record RetireClassCommand(Guid ClassId, string Reason) : ICommand<Result>;
