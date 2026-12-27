using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Fdd.Core.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class HandOffState : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "GivenToAgentsAt",
                table: "WorkItems",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ResultApprovedAt",
                table: "WorkItems",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ResultApprovedById",
                table: "WorkItems",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "WaitsForHuman",
                table: "WorkItems",
                type: "TEXT",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "WaitsForHumanReason",
                table: "WorkItems",
                type: "TEXT",
                maxLength: 2000,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "GivenToAgentsAt",
                table: "WorkItems");

            migrationBuilder.DropColumn(
                name: "ResultApprovedAt",
                table: "WorkItems");

            migrationBuilder.DropColumn(
                name: "ResultApprovedById",
                table: "WorkItems");

            migrationBuilder.DropColumn(
                name: "WaitsForHuman",
                table: "WorkItems");

            migrationBuilder.DropColumn(
                name: "WaitsForHumanReason",
                table: "WorkItems");
        }
    }
}
