using Fdd.Core.Abstractions;
using Fdd.Core.DomainModel;
using Fdd.Core.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Fdd.Core.Features.Classes.Queries.GetModelSlice;

internal sealed class GetModelSliceHandler(FddDbContext db, ICurrentUser user) : IQueryHandler<GetModelSliceQuery, ModelSlice>
{
    public async Task<ModelSlice> Handle(GetModelSliceQuery query, CancellationToken ct)
    {
        var classes = await db.ClassProfiles.AsNoTracking()
            .Where(c => c.ProjectId == user.ProjectId && c.MergedIntoId == null && c.RetiredAt == null)
            .Select(c => new { c.Id, c.Name, c.Origin, c.Definition })
            .ToListAsync(ct);
        var relationships = await db.ClassRelationships.AsNoTracking()
            .Where(r => r.ProjectId == user.ProjectId)
            .Select(r => new { r.FromClassId, r.ToClassId, r.Kind, r.Label, r.FromMultiplicity, r.ToMultiplicity })
            .ToListAsync(ct);
        // Only relationships between listed classes: a merged or retired class is not part of the model any more.
        var listed = classes.Select(c => c.Id).ToHashSet();
        relationships = relationships.Where(r => listed.Contains(r.FromClassId) && listed.Contains(r.ToClassId)).ToList();

        var byName = classes.ToDictionary(c => c.Name, StringComparer.OrdinalIgnoreCase);
        var unknown = new List<string>();
        var distance = new Dictionary<Guid, int>();
        foreach (var name in query.ClassNames.Select(n => n.Trim()).Where(n => n.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (byName.TryGetValue(name, out var cls))
                distance[cls.Id] = 0;
            else
                unknown.Add(name);
        }

        // Breadth-first over relationships in both directions.
        var hops = Math.Clamp(query.Hops, 0, 2);
        var frontier = distance.Keys.ToList();
        for (var hop = 1; hop <= hops && frontier.Count > 0; hop++)
        {
            var next = new List<Guid>();
            foreach (var r in relationships)
            {
                foreach (var (from, to) in new[] { (r.FromClassId, r.ToClassId), (r.ToClassId, r.FromClassId) })
                {
                    if (frontier.Contains(from) && !distance.ContainsKey(to))
                    {
                        distance[to] = hop;
                        next.Add(to);
                    }
                }
            }
            frontier = next;
        }

        var byId = classes.ToDictionary(c => c.Id);
        var slice = distance
            .OrderBy(d => d.Value).ThenBy(d => byId[d.Key].Name)
            .Select(d => byId[d.Key])
            .Select(c => new SliceClass(c.Id, c.Name, c.Origin, distance[c.Id],
                c.Definition.Length == 0 ? [] : c.Definition.Split('\n')))
            .ToList();
        var sliceRelationships = relationships
            .Where(r => distance.ContainsKey(r.FromClassId) && distance.ContainsKey(r.ToClassId))
            .Select(r => new SliceRelationship(byId[r.FromClassId].Name, byId[r.ToClassId].Name, r.Kind, r.Label, r.FromMultiplicity, r.ToMultiplicity))
            .ToList();

        var mermaid = MermaidParser.Render(
            slice.Select(c => new ParsedClass(c.Name, c.Members)),
            sliceRelationships.Select(r => new ParsedRelationship(r.From, r.To, r.Kind, r.Label, r.FromMultiplicity, r.ToMultiplicity)));

        return new ModelSlice(slice, sliceRelationships, mermaid, unknown);
    }
}
