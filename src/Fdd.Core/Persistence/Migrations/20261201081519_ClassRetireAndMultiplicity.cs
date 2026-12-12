using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Fdd.Core.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ClassRetireAndMultiplicity : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "FromMultiplicity",
                table: "ClassRelationships",
                type: "TEXT",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ToMultiplicity",
                table: "ClassRelationships",
                type: "TEXT",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "RetiredAt",
                table: "ClassProfiles",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RetiredReason",
                table: "ClassProfiles",
                type: "TEXT",
                maxLength: 2000,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "FromMultiplicity",
                table: "ClassRelationships");

            migrationBuilder.DropColumn(
                name: "ToMultiplicity",
                table: "ClassRelationships");

            migrationBuilder.DropColumn(
                name: "RetiredAt",
                table: "ClassProfiles");

            migrationBuilder.DropColumn(
                name: "RetiredReason",
                table: "ClassProfiles");
        }
    }
}
