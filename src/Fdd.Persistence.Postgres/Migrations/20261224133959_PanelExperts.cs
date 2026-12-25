using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Fdd.Persistence.Postgres.Migrations
{
    /// <inheritdoc />
    public partial class PanelExperts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<string>(
                name: "PanelDone",
                table: "WorkItems",
                type: "character varying(200)",
                maxLength: 200,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(40)",
                oldMaxLength: 40);

            migrationBuilder.AddColumn<string>(
                name: "PanelRoundExperts",
                table: "WorkItems",
                type: "character varying(200)",
                maxLength: 200,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<int>(
                name: "RoundSize",
                table: "PanelVerdicts",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "PanelExperts",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ProjectId = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Instructions = table.Column<string>(type: "character varying(8000)", maxLength: 8000, nullable: false),
                    ChangedById = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PanelExperts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PanelExperts_People_ChangedById",
                        column: x => x.ChangedById,
                        principalTable: "People",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PanelExperts_Projects_ProjectId",
                        column: x => x.ProjectId,
                        principalTable: "Projects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PanelExperts_ChangedById",
                table: "PanelExperts",
                column: "ChangedById");

            migrationBuilder.CreateIndex(
                name: "IX_PanelExperts_ProjectId_Name",
                table: "PanelExperts",
                columns: new[] { "ProjectId", "Name" },
                unique: true);

            // Until now each round had the same three experts, saved as the names of an enum.
            migrationBuilder.Sql("""
                UPDATE "PanelVerdicts" SET "Expert" = LOWER("Expert"), "RoundSize" = 3;
                """);
            migrationBuilder.Sql("""
                UPDATE "WorkItems" SET "PanelRoundExperts" = 'security,hosting,coding' WHERE "PanelRound" > 0;
                """);
            migrationBuilder.Sql("""
                UPDATE "WorkItems" SET "PanelDone" = CASE "PanelDone" WHEN 'None' THEN '' WHEN 'All' THEN 'security,hosting,coding' ELSE LOWER(REPLACE("PanelDone", ' ', '')) END;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // An older version knows only three experts. A round that is open starts again.
            migrationBuilder.Sql("""
                DELETE FROM "PanelVerdicts" WHERE "Expert" NOT IN ('security', 'hosting', 'coding');
                """);
            migrationBuilder.Sql("""
                UPDATE "PanelVerdicts" SET "Expert" = CASE "Expert" WHEN 'security' THEN 'Security' WHEN 'hosting' THEN 'Hosting' ELSE 'Coding' END;
                """);
            migrationBuilder.Sql("""
                UPDATE "WorkItems" SET "PanelSubject" = NULL WHERE "PanelEscalated" = FALSE;
                """);
            migrationBuilder.Sql("""
                UPDATE "WorkItems" SET "PanelDone" = 'None';
                """);

            migrationBuilder.DropTable(
                name: "PanelExperts");

            migrationBuilder.DropColumn(
                name: "PanelRoundExperts",
                table: "WorkItems");

            migrationBuilder.DropColumn(
                name: "RoundSize",
                table: "PanelVerdicts");

            migrationBuilder.AlterColumn<string>(
                name: "PanelDone",
                table: "WorkItems",
                type: "character varying(40)",
                maxLength: 40,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(200)",
                oldMaxLength: 200);
        }
    }
}
