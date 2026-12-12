using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Fdd.Core.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AnalysisState : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "AnalysisAwaitingConfirmation",
                table: "WorkItems",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTime>(
                name: "AnalyzedAt",
                table: "WorkItems",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "AnalyzedById",
                table: "WorkItems",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "CoreNeedsConfirmation",
                table: "WorkItems",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "AnalysisAwaitingConfirmation",
                table: "WorkItems");

            migrationBuilder.DropColumn(
                name: "AnalyzedAt",
                table: "WorkItems");

            migrationBuilder.DropColumn(
                name: "AnalyzedById",
                table: "WorkItems");

            migrationBuilder.DropColumn(
                name: "CoreNeedsConfirmation",
                table: "WorkItems");
        }
    }
}
