using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Fdd.Core.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ClassDefinition : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Definition",
                table: "ClassProfiles",
                type: "TEXT",
                nullable: false,
                defaultValue: "");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Definition",
                table: "ClassProfiles");
        }
    }
}
