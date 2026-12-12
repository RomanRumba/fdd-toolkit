using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Fdd.Persistence.Postgres.Migrations
{
    /// <inheritdoc />
    public partial class BugReporterQuestion : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ReporterQuestion",
                table: "WorkItems",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ReporterQuestionAt",
                table: "WorkItems",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ReporterQuestionById",
                table: "WorkItems",
                type: "uuid",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ReporterQuestion",
                table: "WorkItems");

            migrationBuilder.DropColumn(
                name: "ReporterQuestionAt",
                table: "WorkItems");

            migrationBuilder.DropColumn(
                name: "ReporterQuestionById",
                table: "WorkItems");
        }
    }
}
