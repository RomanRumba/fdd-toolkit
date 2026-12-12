using Fdd.Core.Features.Classes.Commands.RetireClass;
using Fdd.Core.Features.Classes.Commands.MergeClasses;
using Fdd.Core.Abstractions;
using Fdd.Core.Domain.Classes;
using Fdd.Core.Domain.People;
using Fdd.Core.Domain.WorkItems;
using Fdd.Core.Features.Classes.Commands.AddEntry;
using Fdd.Core.Features.Classes.Commands.CreateClass;
using Fdd.Core.Features.Classes.Commands.ImportDomainModel;
using Fdd.Core.Features.Classes.Commands.PinEntry;
using Fdd.Core.Features.Classes.Commands.SupersedeDecision;
using Fdd.Core.Features.Classes.Commands.UpdateSummary;
using Fdd.Core.Features.Classes.Queries.GetModelSlice;
using Fdd.Core.Features.Classes.Queries.GetOwnerKnowledge;
using Fdd.Core.Features.Classes.Queries.SearchClasses;
using Fdd.Core.Features.WorkItems.Commands.CreateFeature;
using Microsoft.EntityFrameworkCore;

namespace Fdd.Core.Tests.Features.Classes;

public sealed class ClassTests : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private const string Shop =
        """
        classDiagram
          class Customer {
            +int Id PK
            +string Name
          }
          class Order {
            +int Id PK
            +int CustomerId FK
          }
          class OrderLine {
            +int OrderId FK
            +decimal Price
          }
          class Product
          class Supplier
          Customer "1" --> "*" Order : places
          Order *-- OrderLine
          OrderLine --> Product
          Supplier --> Product : supplies
        """;

    private CoreTestHost _host = null!;
    private Guid _dev, _stakeholder;

    public async ValueTask InitializeAsync()
    {
        _host = await CoreTestHost.Start();
        _dev = await _host.AddPerson("Dana Developer", BuiltInRoles.Developer, BuiltInRoles.Stakeholder);
        _stakeholder = await _host.AddPerson("Sam Stakeholder", BuiltInRoles.Stakeholder);
        _host.ActAs(_dev);
    }

    public async ValueTask DisposeAsync() => await _host.DisposeAsync();

    // ---- Merge ----

    [Fact]
    public async Task A_renamed_table_is_merged_and_its_knowledge_moves_to_the_new_name()
    {
        await _host.Send(new ImportDomainModelCommand(Shop));
        var customer = await ClassId("Customer");
        var note = await AddNote(customer, "Names are not unique.");

        var renamed = Shop.Replace("Customer", "Client");
        var report = (await _host.Send(new ImportDomainModelCommand(renamed))).Value;
        Assert.Equal(["Customer"], report.MissingFromDiagram.Select(c => c.Name));
        var client = await ClassId("Client");

        var merged = await _host.Send(new MergeClassesCommand(customer, client, "The table Customer was renamed to Client."));

        Assert.True(merged.IsSuccess, merged.ToString());
        Assert.Equal(("Customer", "Client", 1), (merged.Value.From, merged.Value.Into, merged.Value.EntriesMoved));
        Assert.Equal(client, await _host.Db(db => db.ClassNotes.Where(n => n.Id == note).Select(n => n.ClassProfileId).SingleAsync(Ct)));
        Assert.Contains(await _host.Db(db => db.ClassChanges.Where(c => c.ClassProfileId == client).Select(c => c.Text).ToListAsync(Ct)),
            t => t.Contains("renamed to Client"));
        Assert.Empty((await _host.Send(new ImportDomainModelCommand(renamed))).Value.MissingFromDiagram);
        Assert.DoesNotContain(await _host.Query(new SearchClassesQuery(null, 50)), c => c.Name == "Customer");

        Assert.Equal(ErrorKind.Conflict, (await _host.Send(new MergeClassesCommand(customer, client, "Again."))).Error?.Kind);
        Assert.Equal(ErrorKind.Invalid, (await _host.Send(new MergeClassesCommand(client, client, "Self."))).Error?.Kind);
        Assert.Equal(ErrorKind.Invalid, (await _host.Send(new MergeClassesCommand(await ClassId("Order"), client, " "))).Error?.Kind);
    }

    [Fact]
    public async Task A_dropped_table_is_retired_and_comes_back_when_the_table_does()
    {
        await _host.Send(new ImportDomainModelCommand(Shop));
        var supplier = await ClassId("Supplier");
        await AddNote(supplier, "Suppliers are paid monthly.");
        var dropped = Shop.ReplaceLineEndings("\n").Replace("  class Supplier\n", "").Replace("\n  Supplier --> Product : supplies", "");

        var missing = Assert.Single((await _host.Send(new ImportDomainModelCommand(dropped))).Value.MissingFromDiagram);
        Assert.Equal(("Supplier", supplier), (missing.Name, missing.Id));

        Assert.Equal(ErrorKind.Invalid, (await _host.Send(new RetireClassCommand(supplier, " "))).Error?.Kind);
        Assert.True((await _host.Send(new RetireClassCommand(supplier, "The table was dropped; suppliers are kept elsewhere."))).IsSuccess);
        Assert.Empty((await _host.Send(new ImportDomainModelCommand(dropped))).Value.MissingFromDiagram);
        Assert.DoesNotContain(await _host.Query(new SearchClassesQuery(null, 50)), c => c.Name == "Supplier");
        Assert.Equal(ErrorKind.Conflict, (await _host.Send(new RetireClassCommand(supplier, "Again."))).Error?.Kind);

        var back = (await _host.Send(new ImportDomainModelCommand(Shop))).Value;
        Assert.Contains("Supplier", back.Updated);
        Assert.Contains(await _host.Query(new SearchClassesQuery(null, 50)), c => c.Name == "Supplier");
        Assert.Equal(1, await _host.Db(db => db.ClassNotes.CountAsync(n => n.ClassProfileId == supplier, Ct)));
    }

    [Fact]
    public async Task The_model_slice_keeps_the_multiplicities()
    {
        await _host.Send(new ImportDomainModelCommand(Shop));

        var slice = await _host.Query(new GetModelSliceQuery(["Customer"], 1));

        var places = Assert.Single(slice.Relationships, r => r.Label == "places");
        Assert.Equal(("1", "*"), (places.FromMultiplicity, places.ToMultiplicity));
        Assert.Contains("Customer \"1\" --> \"*\" Order : places", slice.Mermaid);
    }

    // ---- Import ----

    [Fact]
    public async Task Importing_creates_classes_with_members_and_relationships()
    {
        var report = await _host.Send(new ImportDomainModelCommand(Shop));

        Assert.True(report.IsSuccess, report.ToString());
        Assert.Equal(["Customer", "Order", "OrderLine", "Product", "Supplier"], report.Value.Added.Order());
        Assert.Equal(4, report.Value.Relationships);
        var order = await _host.Db(db => db.ClassProfiles.SingleAsync(c => c.Name == "Order", Ct));
        Assert.Equal((ClassOrigin.FromDiagram, "+int Id PK\n+int CustomerId FK"), (order.Origin, order.Definition));
        Assert.Equal((order.Id, order.Version), report.Value.Classes.Where(c => c.Name == "Order").Select(c => (c.Id, c.Version)).Single());
    }

    [Fact]
    public async Task The_import_reports_each_class_with_the_version_it_has_after_the_save()
    {
        await _host.Send(new ImportDomainModelCommand(Shop));
        var changed = Shop.ReplaceLineEndings("\n").Replace("+string Name", "+string Name\n    +string Email");

        var report = (await _host.Send(new ImportDomainModelCommand(changed))).Value;

        var stored = await _host.Db(db => db.ClassProfiles.ToDictionaryAsync(c => c.Name, c => c.Version, Ct));
        Assert.All(report.Classes, c => Assert.Equal(stored[c.Name], c.Version));
        Assert.Equal(1, report.Classes.Single(c => c.Name == "Customer").Version);
    }

    [Fact]
    public async Task An_entry_can_be_pinned_when_it_is_added()
    {
        await _host.Send(new ImportDomainModelCommand(Shop));
        var order = await ClassId("Order");

        var pinned = (await _host.Send(new AddEntryCommand(order, EntryKind.Note, "Totals never go below zero.", "The owner's rule.", null, EntryAuthor.OwnerAgent, Pinned: true))).Value;
        var plain = (await _host.Send(new AddEntryCommand(order, EntryKind.Note, "Totals are in euro.", "One shop.", null, EntryAuthor.OwnerAgent))).Value;

        var entries = await _host.Db(db => db.ClassNotes.ToDictionaryAsync(n => n.Id, n => n.IsPinned, Ct));
        Assert.True(entries[pinned]);
        Assert.False(entries[plain]);
    }

    [Fact]
    public async Task Importing_again_updates_members_keeps_knowledge_and_reports_missing_classes()
    {
        await _host.Send(new ImportDomainModelCommand(Shop));
        var customer = await ClassId("Customer");
        await _host.Send(new AddEntryCommand(customer, EntryKind.Note, "Names are not unique.", "Families share accounts.", null, EntryAuthor.Developer));

        var changed = Shop.ReplaceLineEndings("\n").Replace("+string Name", "+string Name\n    +string Email").Replace("  class Supplier\n", "")
            .Replace("\n  Supplier --> Product : supplies", "");
        var report = (await _host.Send(new ImportDomainModelCommand(changed))).Value;

        Assert.Empty(report.Added);
        Assert.Equal(["Customer"], report.Updated);
        Assert.Equal(3, report.Unchanged);
        Assert.Equal(["Supplier"], report.MissingFromDiagram.Select(c => c.Name));
        Assert.Equal(3, report.Relationships);
        Assert.Equal(customer, await ClassId("Customer"));
        Assert.Equal(1, await _host.Db(db => db.ClassNotes.CountAsync(Ct)));
        Assert.Equal(3, await _host.Db(db => db.ClassRelationships.CountAsync(Ct)));
    }

    [Fact]
    public async Task A_diagram_without_classes_is_refused()
    {
        var result = await _host.Send(new ImportDomainModelCommand("erDiagram\n CUSTOMER ||--o{ ORDER : places"));

        Assert.Equal(ErrorKind.Invalid, result.Error?.Kind);
        Assert.Contains("classDiagram", result.Error!.Message);
    }

    [Fact]
    public async Task Only_developers_and_dba_admins_import()
    {
        _host.ActAs(_stakeholder);

        Assert.Equal(ErrorKind.Denied, (await _host.Send(new ImportDomainModelCommand(Shop))).Error?.Kind);
    }

    [Fact]
    public async Task A_class_can_be_created_by_hand_once()
    {
        var created = await _host.Send(new CreateClassCommand("PaymentService", "Talks to the card provider."));
        Assert.True(created.IsSuccess, created.ToString());

        Assert.Equal(ErrorKind.Conflict, (await _host.Send(new CreateClassCommand("PaymentService", null))).Error?.Kind);
        Assert.Equal(ErrorKind.Invalid, (await _host.Send(new CreateClassCommand("payment service", null))).Error?.Kind);
    }

    // ---- Search and slice ----

    [Fact]
    public async Task Search_ranks_name_hits_above_member_hits()
    {
        await _host.Send(new ImportDomainModelCommand(Shop));

        var matches = await _host.Query(new SearchClassesQuery("order"));

        Assert.Equal(["Order", "OrderLine"], matches.Select(m => m.Name).Take(2).Order());
        Assert.Contains(matches, m => m.Name == "OrderLine"); // member OrderId also matches
        Assert.DoesNotContain(matches, m => m.Name == "Supplier");
    }

    [Fact]
    public async Task A_model_slice_follows_relationships_both_ways()
    {
        await _host.Send(new ImportDomainModelCommand(Shop));

        var one = await _host.Query(new GetModelSliceQuery(["order"], Hops: 1));
        var two = await _host.Query(new GetModelSliceQuery(["Order", "Nope"], Hops: 2));

        Assert.Equal(["Customer", "Order", "OrderLine"], one.Classes.Select(c => c.Name).Order());
        Assert.Equal(2, one.Relationships.Count);
        Assert.Contains("Customer \"1\" --> \"*\" Order : places", one.Mermaid);
        Assert.Equal(["Customer", "Order", "OrderLine", "Product"], two.Classes.Select(c => c.Name).Order());
        Assert.Equal(["Nope"], two.UnknownNames);
        Assert.Equal(2, two.Classes.Single(c => c.Name == "Product").Distance);
    }

    // ---- Knowledge ----

    [Fact]
    public async Task Knowledge_holds_pinned_and_recent_entries_and_falls_back_when_the_window_is_empty()
    {
        await _host.Send(new ImportDomainModelCommand(Shop));
        var order = await ClassId("Order");
        var old = await AddNote(order, "Totals are rounded per line.");
        var pinned = await AddNote(order, "Never delete orders; cancel them.");
        var version = (await Knowledge(order)).Version;
        Assert.True((await _host.Send(new PinEntryCommand(pinned, true, version))).IsSuccess);

        _host.Clock.Now = _host.Clock.Now.AddDays(30);
        var later = await Knowledge(order);
        Assert.True(later.FellBackToMostRecent);
        Assert.Equal([pinned], later.Pinned.Select(e => e.Id));
        Assert.Equal([old], later.Recent.Select(e => e.Id));

        var fresh = await AddNote(order, "Discounts apply before tax.");
        var now = await Knowledge(order);
        Assert.False(now.FellBackToMostRecent);
        Assert.Equal([fresh], now.Recent.Select(e => e.Id));
    }

    [Fact]
    public async Task Knowledge_includes_older_entries_from_work_on_the_same_classes_and_in_flight_work()
    {
        await _host.Send(new ImportDomainModelCommand(Shop));
        var order = await ClassId("Order");
        var earlier = await Feature("Calculate the total of a sale");
        var current = await Feature("Apply a discount to an order");
        await TouchClass(earlier, order);
        await TouchClass(current, order);
        var decision = await _host.Send(new AddEntryCommand(order, EntryKind.Decision, "Totals are stored, not computed.", "Reports need speed.", earlier, EntryAuthor.OwnerAgent));

        _host.Clock.Now = _host.Clock.Now.AddDays(30);
        await AddNote(order, "Recent note.");
        var knowledge = (await _host.Query(new GetOwnerKnowledgeQuery(order, current))).Value;

        Assert.Equal([decision.Value], knowledge.Related.Select(e => e.Id));
        var inFlight = Assert.Single(knowledge.InFlight);
        Assert.Equal(earlier, inFlight.WorkItemId);
        Assert.Equal(["Totals are stored, not computed."], inFlight.ProposedDecisions);
    }

    [Fact]
    public async Task A_superseded_decision_leaves_the_knowledge_and_points_to_its_replacement()
    {
        var order = (await _host.Send(new CreateClassCommand("Order", null))).Value;
        var first = (await _host.Send(new AddEntryCommand(order, EntryKind.Decision, "Totals are computed.", "Simple.", null, EntryAuthor.Developer))).Value;

        var second = await _host.Send(new SupersedeDecisionCommand(first, "Totals are stored.", "Reports are too slow.", null));

        Assert.True(second.IsSuccess, second.ToString());
        var knowledge = await Knowledge(order);
        Assert.Equal([second.Value], knowledge.Recent.Select(e => e.Id));
        var old = await _host.Db(db => db.ClassDecisions.SingleAsync(d => d.Id == first, Ct));
        Assert.Equal((EntryStatus.Superseded, second.Value), (old.Status, old.SupersededById));
        Assert.Equal(ErrorKind.Conflict, (await _host.Send(new SupersedeDecisionCommand(first, "Again.", "Why.", null))).Error?.Kind);
    }

    [Fact]
    public async Task Decisions_and_notes_need_a_reason_but_changes_do_not()
    {
        var order = (await _host.Send(new CreateClassCommand("Order", null))).Value;

        Assert.Equal(ErrorKind.Invalid, (await _host.Send(new AddEntryCommand(order, EntryKind.Decision, "X", null, null, EntryAuthor.Developer))).Error?.Kind);
        Assert.Equal(ErrorKind.Invalid, (await _host.Send(new AddEntryCommand(order, EntryKind.Note, "X", " ", null, EntryAuthor.Developer))).Error?.Kind);
        Assert.True((await _host.Send(new AddEntryCommand(order, EntryKind.Change, "Added Email column.", null, null, EntryAuthor.Developer))).IsSuccess);
    }

    [Fact]
    public async Task Summary_and_pins_from_stale_data_are_refused()
    {
        var order = (await _host.Send(new CreateClassCommand("Order", null))).Value;
        var note = await AddNote(order, "A note.");

        Assert.True((await _host.Send(new UpdateSummaryCommand(order, "Orders placed by customers.", 0))).IsSuccess);
        Assert.Equal(1, (await Knowledge(order)).Version);

        Assert.Equal(ErrorKind.Conflict, (await _host.Send(new UpdateSummaryCommand(order, "Stale write.", 0))).Error?.Kind);
        Assert.Equal(ErrorKind.Conflict, (await _host.Send(new PinEntryCommand(note, true, 0))).Error?.Kind);
        Assert.True((await _host.Send(new PinEntryCommand(note, true, 1))).IsSuccess);
        Assert.Equal(2, (await Knowledge(order)).Version);
    }

    [Fact]
    public async Task Entries_cannot_point_to_work_items_or_classes_of_another_project()
    {
        var result = await _host.Send(new AddEntryCommand(Guid.CreateVersion7(), EntryKind.Change, "X", null, null, EntryAuthor.Developer));

        Assert.Equal(ErrorKind.NotFound, result.Error?.Kind);
    }

    // ---- Helpers ----

    private Task<Guid> ClassId(string name) => _host.Db(db => db.ClassProfiles.Where(c => c.Name == name).Select(c => c.Id).SingleAsync(Ct));

    private async Task<Guid> AddNote(Guid classId, string text) =>
        (await _host.Send(new AddEntryCommand(classId, EntryKind.Note, text, "Because.", null, EntryAuthor.Developer))).Value;

    private async Task<ClassKnowledge> Knowledge(Guid classId) => (await _host.Query(new GetOwnerKnowledgeQuery(classId))).Value;

    private async Task<Guid> Feature(string title) => (await _host.Send(new CreateFeatureCommand(title, ""))).Value;

    /// <summary>Links a work item to a class directly; /analyze will do this through a command.</summary>
    private Task TouchClass(Guid workItemId, Guid classId) => _host.Db(async db =>
    {
        db.WorkItemClasses.Add(new WorkItemClass(workItemId, classId));
        await db.SaveChangesAsync(Ct);
    });
}
