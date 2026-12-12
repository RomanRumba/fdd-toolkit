using System.Text.RegularExpressions;
using Fdd.Core.Abstractions;
using Fdd.Core.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Fdd.Core.Features.Classes.Queries.SearchClasses;

/// <summary>
/// A name hit counts most, then a hit in the members or summary. Class names are split at capitals and
/// underscores, so "order line" finds OrderLine and order_lines.
/// </summary>
internal sealed partial class SearchClassesHandler(FddDbContext db, ICurrentUser user)
    : IQueryHandler<SearchClassesQuery, IReadOnlyList<ClassMatch>>
{
    private const int SummaryPreview = 200;

    public async Task<IReadOnlyList<ClassMatch>> Handle(SearchClassesQuery query, CancellationToken ct)
    {
        var classes = await db.ClassProfiles.AsNoTracking()
            .Where(c => c.ProjectId == user.ProjectId && c.MergedIntoId == null && c.RetiredAt == null)
            .Select(c => new { c.Id, c.Name, c.Origin, c.Summary, c.Definition })
            .ToListAsync(ct);
        var limit = Math.Clamp(query.Limit, 1, 50);

        var words = Words(query.Text ?? "");
        if (words.Count == 0)
            return classes.OrderBy(c => c.Name).Take(limit)
                .Select(c => new ClassMatch(c.Id, c.Name, c.Origin, Preview(c.Summary), 0)).ToList();

        return classes
            .Select(c =>
            {
                var name = Words(c.Name);
                var body = Words(c.Summary + " " + c.Definition);
                var score = words.Sum(w => name.Contains(w) ? 3 : body.Contains(w) ? 1 : 0) / (3.0 * words.Count);
                return new ClassMatch(c.Id, c.Name, c.Origin, Preview(c.Summary), Math.Round(score, 3));
            })
            .Where(m => m.Score > 0)
            .OrderByDescending(m => m.Score).ThenBy(m => m.Name)
            .Take(limit)
            .ToList();
    }

    private static HashSet<string> Words(string text) =>
        Word().Matches(CamelBreak().Replace(text, " "))
            .Select(m => m.Value.ToLowerInvariant())
            .Select(w => w.Length > 3 && w.EndsWith('s') && !w.EndsWith("ss", StringComparison.Ordinal) ? w[..^1] : w)
            .Where(w => w.Length >= 2)
            .ToHashSet();

    private static string Preview(string text) => text.Length <= SummaryPreview ? text : text[..SummaryPreview] + "…";

    [GeneratedRegex(@"(?<=[a-z0-9])(?=[A-Z])")]
    private static partial Regex CamelBreak();

    [GeneratedRegex(@"[\p{L}\p{N}]+")]
    private static partial Regex Word();
}
