using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Fdd.Persistence.Postgres.Migrations
{
    /// <inheritdoc />
    public partial class PanelReview : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "PanelDone",
                table: "WorkItems",
                type: "character varying(40)",
                maxLength: 40,
                nullable: false,
                defaultValue: "None");

            migrationBuilder.AddColumn<bool>(
                name: "PanelEscalated",
                table: "WorkItems",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "PanelFailedRounds",
                table: "WorkItems",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "PanelGate",
                table: "WorkItems",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PanelRound",
                table: "WorkItems",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "PanelSubject",
                table: "WorkItems",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PanelWorst",
                table: "WorkItems",
                type: "character varying(40)",
                maxLength: 40,
                nullable: false,
                defaultValue: "Clear");

            migrationBuilder.AddColumn<bool>(
                name: "ReanalysisRequested",
                table: "WorkItems",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "Stage",
                table: "WorkItemComments",
                type: "character varying(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "PanelVerdicts",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    WorkItemId = table.Column<Guid>(type: "uuid", nullable: false),
                    Gate = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Round = table.Column<int>(type: "integer", nullable: false),
                    Expert = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    ReviewerId = table.Column<Guid>(type: "uuid", nullable: false),
                    Outcome = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Reason = table.Column<string>(type: "character varying(8000)", maxLength: 8000, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PanelVerdicts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PanelVerdicts_People_ReviewerId",
                        column: x => x.ReviewerId,
                        principalTable: "People",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PanelVerdicts_WorkItems_WorkItemId",
                        column: x => x.WorkItemId,
                        principalTable: "WorkItems",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PanelVerdicts_ReviewerId",
                table: "PanelVerdicts",
                column: "ReviewerId");

            migrationBuilder.CreateIndex(
                name: "IX_PanelVerdicts_WorkItemId_Round_Expert",
                table: "PanelVerdicts",
                columns: new[] { "WorkItemId", "Round", "Expert" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PanelVerdicts");

            migrationBuilder.DropColumn(
                name: "PanelDone",
                table: "WorkItems");

            migrationBuilder.DropColumn(
                name: "PanelEscalated",
                table: "WorkItems");

            migrationBuilder.DropColumn(
                name: "PanelFailedRounds",
                table: "WorkItems");

            migrationBuilder.DropColumn(
                name: "PanelGate",
                table: "WorkItems");

            migrationBuilder.DropColumn(
                name: "PanelRound",
                table: "WorkItems");

            migrationBuilder.DropColumn(
                name: "PanelSubject",
                table: "WorkItems");

            migrationBuilder.DropColumn(
                name: "PanelWorst",
                table: "WorkItems");

            migrationBuilder.DropColumn(
                name: "ReanalysisRequested",
                table: "WorkItems");

            migrationBuilder.DropColumn(
                name: "Stage",
                table: "WorkItemComments");
        }
    }
}
