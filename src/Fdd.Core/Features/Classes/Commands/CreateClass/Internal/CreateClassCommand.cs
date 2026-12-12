using Fdd.Core.Abstractions;
using Fdd.Core.Domain.People;

namespace Fdd.Core.Features.Classes.Commands.CreateClass;

/// <summary>
/// Creates a class by hand for code with no table, such as a UI component or a service, so every feature has an
/// owner. Returns the new class id.
/// </summary>
[RequiresRole(BuiltInRoles.Developer, BuiltInRoles.SeniorDeveloper)]
public sealed record CreateClassCommand(string Name, string? Summary) : ICommand<Result<Guid>>;
