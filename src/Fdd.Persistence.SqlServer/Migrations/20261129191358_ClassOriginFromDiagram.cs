using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Fdd.Persistence.SqlServer.Migrations
{
    /// <inheritdoc />
    public partial class ClassOriginFromDiagram : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // The origin is stored as text; classes from the diagram were called ImportedTable before 0.15.
            migrationBuilder.Sql("UPDATE \"ClassProfiles\" SET \"Origin\" = 'FromDiagram' WHERE \"Origin\" = 'ImportedTable';");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("UPDATE \"ClassProfiles\" SET \"Origin\" = 'ImportedTable' WHERE \"Origin\" = 'FromDiagram';");
        }
    }
}
