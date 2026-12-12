using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Fdd.Core.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class BuildState : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "BuildStartedAt",
                table: "WorkItems",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "BuildStartedById",
                table: "WorkItems",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "CompletedAt",
                table: "WorkItems",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "CompletedById",
                table: "WorkItems",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ReviewSummary",
                table: "WorkItems",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "SubmittedForReviewAt",
                table: "WorkItems",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "SubmittedForReviewById",
                table: "WorkItems",
                type: "TEXT",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "BuildStartedAt",
                table: "WorkItems");

            migrationBuilder.DropColumn(
                name: "BuildStartedById",
                table: "WorkItems");

            migrationBuilder.DropColumn(
                name: "CompletedAt",
                table: "WorkItems");

            migrationBuilder.DropColumn(
                name: "CompletedById",
                table: "WorkItems");

            migrationBuilder.DropColumn(
                name: "ReviewSummary",
                table: "WorkItems");

            migrationBuilder.DropColumn(
                name: "SubmittedForReviewAt",
                table: "WorkItems");

            migrationBuilder.DropColumn(
                name: "SubmittedForReviewById",
                table: "WorkItems");
        }
    }
}
