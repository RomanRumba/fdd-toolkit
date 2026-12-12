using Fdd.Core.Abstractions;
using Fdd.Core.Domain.Classes;
using Fdd.Core.DomainModel;
using Fdd.Core.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Fdd.Core.Features.Classes.Commands.ImportDomainModel;

internal sealed class ImportDomainModelHandler(FddDbContext db, ICurrentUser user)
    : ICommandHandler<ImportDomainModelCommand, Result<ImportReport>>
{
    public async Task<Result<ImportReport>> Handle(ImportDomainModelCommand command, CancellationToken ct)
    {
        var model = MermaidParser.Parse(command.Mermaid);
        if (model.Classes.Count == 0)
            return Error.Invalid("The diagram has no classes. " + string.Join(" ", model.Warnings));

        var existing = await db.ClassProfiles.Where(c => c.ProjectId == user.ProjectId).ToListAsync(ct);
        var byName = existing.ToDictionary(c => c.Name, StringComparer.Ordinal);

        var added = new List<string>();
        var updated = new List<string>();
        var unchanged = 0;
        foreach (var parsed in model.Classes)
        {
            if (byName.TryGetValue(parsed.Name, out var profile))
            {
                // A retired class whose table is back is live again.
                var revived = profile.Revive();
                if (profile.SetDefinition(parsed.Members) | revived)
                    updated.Add(parsed.Name);
                else
                    unchanged++;
                continue;
            }

            profile = ClassProfile.FromDiagram(user.ProjectId, parsed.Name);
            profile.SetDefinition(parsed.Members);
            db.ClassProfiles.Add(profile);
            byName[parsed.Name] = profile;
            added.Add(parsed.Name);
        }

        var inDiagram = model.Classes.Select(c => c.Name).ToHashSet(StringComparer.Ordinal);
        var missing = existing
            .Where(c => c.Origin == ClassOrigin.FromDiagram && c.MergedIntoId is null && !c.IsRetired && !inDiagram.Contains(c.Name))
            .OrderBy(c => c.Name, StringComparer.Ordinal)
            .Select(c => new ImportedClass(c.Name, c.Id, c.Version))
            .ToList();

        // Relationships come only from the diagram, so the diagram's set replaces the stored one.
        db.ClassRelationships.RemoveRange(await db.ClassRelationships.Where(r => r.ProjectId == user.ProjectId).ToListAsync(ct));
        var relationships = model.Relationships
            .DistinctBy(r => (r.From, r.To, r.Kind, r.Label))
            .Select(r => new ClassRelationship(user.ProjectId, byName[r.From].Id, byName[r.To].Id, r.Kind, r.Label, r.FromMultiplicity, r.ToMultiplicity))
            .ToList();
        db.ClassRelationships.AddRange(relationships);

        // Ids and versions let the agent write summaries and entries next, without a search and a read per class.
        // The save after this handler adds 1 to the version of each changed class, so report the version after it.
        db.ChangeTracker.DetectChanges();
        var classes = model.Classes
            .Select(c => byName[c.Name])
            .Select(p => new ImportedClass(p.Name, p.Id, p.Version + (db.Entry(p).State == EntityState.Modified ? 1 : 0)))
            .ToList();
        return new ImportReport(added, updated, unchanged, missing, relationships.Count, model.Warnings, classes);
    }
}
