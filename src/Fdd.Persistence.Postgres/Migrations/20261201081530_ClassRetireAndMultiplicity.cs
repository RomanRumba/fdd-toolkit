using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Fdd.Persistence.Postgres.Migrations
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
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ToMultiplicity",
                table: "ClassRelationships",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "RetiredAt",
                table: "ClassProfiles",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RetiredReason",
                table: "ClassProfiles",
                type: "character varying(2000)",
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
