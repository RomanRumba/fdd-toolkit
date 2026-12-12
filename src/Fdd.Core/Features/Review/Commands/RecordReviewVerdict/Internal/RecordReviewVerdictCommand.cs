using Fdd.Core.Abstractions;
using Fdd.Core.Domain.People;

namespace Fdd.Core.Features.Review.Commands.RecordReviewVerdict;

/// <summary>
/// The verdict of /review: pass, or changes requested with what must change, which sends the feature back to /build.
/// Record the findings themselves first, as review findings. Someone other than the builder.
/// </summary>
[RequiresRole(BuiltInRoles.Developer, BuiltInRoles.SeniorDeveloper)]
public sealed record RecordReviewVerdictCommand(Guid WorkItemId, bool Passed, string? Reason) : ICommand<Result>;
