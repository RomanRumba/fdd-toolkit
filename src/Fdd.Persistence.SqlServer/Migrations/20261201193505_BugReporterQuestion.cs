using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Fdd.Persistence.SqlServer.Migrations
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
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ReporterQuestionAt",
                table: "WorkItems",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ReporterQuestionById",
                table: "WorkItems",
                type: "uniqueidentifier",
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
