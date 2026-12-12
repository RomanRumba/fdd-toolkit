using Fdd.Core.Domain.Classes;
using Fdd.Core.DomainModel;

namespace Fdd.Core.Tests.DomainModel;

public sealed class MermaidParserTests
{
    [Fact]
    public void Classes_with_member_blocks_and_colon_members_are_read()
    {
        var model = MermaidParser.Parse(
            """
            classDiagram
              class Customer {
                +int Id PK
                +string Name
              }
              class Order
              Order : +int Id PK
              Order : +int CustomerId FK
            """);

        Assert.Empty(model.Warnings);
        Assert.Equal(["Customer", "Order"], model.Classes.Select(c => c.Name));
        Assert.Equal(["+int Id PK", "+string Name"], model.Classes[0].Members);
        Assert.Equal(["+int Id PK", "+int CustomerId FK"], model.Classes[1].Members);
    }

    [Fact]
    public void Classes_grouped_in_namespace_blocks_for_subject_areas_are_read()
    {
        var model = MermaidParser.Parse(
            """
            classDiagram
              namespace Sales {
                class Sale {
                  +DateTime Time
                }
                class SaleLine
              }
              namespace Inventory {
                class Product
              }
              Sale "1" *-- "*" SaleLine : holds
              SaleLine --> Product : of
            """);

        Assert.Empty(model.Warnings);
        Assert.Equal(["Sale", "SaleLine", "Product"], model.Classes.Select(c => c.Name));
        Assert.Equal(["+DateTime Time"], model.Classes[0].Members);
        Assert.Equal(2, model.Relationships.Count);
    }

    [Fact]
    public void An_unclosed_namespace_is_reported()
    {
        var model = MermaidParser.Parse("classDiagram\n  namespace Sales {\n    class Sale\n");

        Assert.Contains(model.Warnings, w => w.Contains("namespace"));
        Assert.Equal("Sale", Assert.Single(model.Classes).Name);
    }

    [Theory]
    [InlineData("Animal <|-- Dog", "Dog", "Animal", RelationshipKind.Inheritance)]
    [InlineData("Dog --|> Animal", "Dog", "Animal", RelationshipKind.Inheritance)]
    [InlineData("Order *-- OrderLine", "Order", "OrderLine", RelationshipKind.Composition)]
    [InlineData("OrderLine --* Order", "Order", "OrderLine", RelationshipKind.Composition)]
    [InlineData("Team o-- Player", "Team", "Player", RelationshipKind.Aggregation)]
    [InlineData("Customer --> Order", "Customer", "Order", RelationshipKind.Association)]
    [InlineData("Customer -- Order", "Customer", "Order", RelationshipKind.Association)]
    [InlineData("Order <-- Customer", "Customer", "Order", RelationshipKind.Association)]
    [InlineData("Checkout ..> PaymentService", "Checkout", "PaymentService", RelationshipKind.Dependency)]
    [InlineData("CardPayment ..|> IPayment", "CardPayment", "IPayment", RelationshipKind.Realization)]
    public void Relationship_arrows_point_from_the_dependent_class(string line, string from, string to, RelationshipKind kind)
    {
        var model = MermaidParser.Parse("classDiagram\n" + line);

        var relationship = Assert.Single(model.Relationships);
        Assert.Equal((from, to, kind), (relationship.From, relationship.To, relationship.Kind));
        Assert.Empty(model.Warnings);
    }

    [Fact]
    public void Cardinality_labels_comments_and_generics_are_handled()
    {
        var model = MermaidParser.Parse(
            """
            classDiagram
              %% customers place orders
              Customer "1" --> "*" Order : places
              class Repository~T~ {
                +List~T~ All()
              }
            """);

        var relationship = Assert.Single(model.Relationships);
        Assert.Equal(("Customer", "Order", "places"), (relationship.From, relationship.To, relationship.Label));
        Assert.Contains(model.Classes, c => c.Name == "Repository");
        Assert.Empty(model.Warnings);
    }

    [Fact]
    public void The_diagram_is_found_inside_a_markdown_file()
    {
        var model = MermaidParser.Parse(
            """
            # Domain model

            Some text.

            ```mermaid
            classDiagram
              Customer --> Order
            ```

            More text that is not part of the diagram.
            """);

        Assert.Equal(["Customer", "Order"], model.Classes.Select(c => c.Name));
        Assert.Empty(model.Warnings);
    }

    [Fact]
    public void Unknown_lines_become_warnings_and_do_not_stop_the_rest()
    {
        var model = MermaidParser.Parse("classDiagram\n  this is not mermaid\n  Customer --> Order");

        Assert.Single(model.Warnings);
        Assert.Contains("Line 1", model.Warnings[0]);
        Assert.Single(model.Relationships);
    }

    [Fact]
    public void Text_without_a_class_diagram_is_reported()
    {
        var model = MermaidParser.Parse("erDiagram\n  CUSTOMER ||--o{ ORDER : places");

        Assert.Empty(model.Classes);
        Assert.Contains(model.Warnings, w => w.Contains("classDiagram"));
    }

    [Fact]
    public void Rendering_and_parsing_again_gives_the_same_model()
    {
        var original = MermaidParser.Parse(
            """
            classDiagram
              class Customer {
                +int Id PK
              }
              Customer "1" --> "*" Order : places
              Animal <|-- Dog
              Order "1" *-- "1..*" OrderLine
              Checkout ..> PaymentService
              Publisher "0..1" <-- "*" Book : published by
            """);

        var again = MermaidParser.Parse(MermaidParser.Render(original.Classes, original.Relationships));

        Assert.Equal(original.Classes.Select(c => (c.Name, string.Join("|", c.Members))).Order(),
                     again.Classes.Select(c => (c.Name, string.Join("|", c.Members))).Order());
        Assert.Equal(original.Relationships, again.Relationships);
    }

    [Fact]
    public void Multiplicities_belong_to_the_end_they_are_written_next_to()
    {
        var model = MermaidParser.Parse(
            """
            classDiagram
              Customer "1" --> "*" Order : places
              Publisher "0..1" <-- "*" Book
            """);

        Assert.Equal(("Customer", "1", "Order", "*"), Ends(model.Relationships[0]));
        Assert.Equal(("Book", "*", "Publisher", "0..1"), Ends(model.Relationships[1]));
        Assert.Empty(model.Warnings);
    }

    [Fact]
    public void A_member_with_a_database_size_is_kept_with_a_warning()
    {
        var model = MermaidParser.Parse(
            """
            classDiagram
              class Book {
                +decimal(10,2) Price
                +nvarchar(max) Notes
                +Total() decimal
              }
            """);

        Assert.Equal(3, model.Classes[0].Members.Count);
        Assert.Equal(2, model.Warnings.Count);
        Assert.Contains("+decimal(10,2) Price", model.Warnings[0]);
    }

    private static (string, string?, string, string?) Ends(ParsedRelationship r) => (r.From, r.FromMultiplicity, r.To, r.ToMultiplicity);
}
