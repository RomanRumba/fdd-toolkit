using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Fdd.Persistence.SqlServer.Migrations
{
    /// <inheritdoc />
    public partial class AgentPeople : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Kind",
                table: "People",
                type: "nvarchar(40)",
                maxLength: 40,
                nullable: false,
                defaultValue: "Human");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Kind",
                table: "People");
        }
    }
}
