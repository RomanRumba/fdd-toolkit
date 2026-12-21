using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Fdd.Persistence.Postgres.Migrations
{
    /// <inheritdoc />
    public partial class Visions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "VisionCriterion",
                table: "WorkItems",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "VisionId",
                table: "WorkItems",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "Visions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false),
                    ProjectId = table.Column<Guid>(type: "uuid", nullable: false),
                    Title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Content = table.Column<string>(type: "text", nullable: false),
                    Status = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    MaxFeatures = table.Column<int>(type: "integer", nullable: false),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: false),
                    ApprovedById = table.Column<Guid>(type: "uuid", nullable: true),
                    ApprovedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    AchievedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Rounds = table.Column<int>(type: "integer", nullable: false),
                    ClaimedById = table.Column<Guid>(type: "uuid", nullable: true),
                    ClaimExpiresAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Visions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Visions_People_ApprovedById",
                        column: x => x.ApprovedById,
                        principalTable: "People",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Visions_People_ClaimedById",
                        column: x => x.ClaimedById,
                        principalTable: "People",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Visions_People_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "People",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Visions_Projects_ProjectId",
                        column: x => x.ProjectId,
                        principalTable: "Projects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "VisionCriteria",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    VisionId = table.Column<Guid>(type: "uuid", nullable: false),
                    Number = table.Column<int>(type: "integer", nullable: false),
                    Text = table.Column<string>(type: "text", nullable: false),
                    IsMet = table.Column<bool>(type: "boolean", nullable: false),
                    Evidence = table.Column<string>(type: "text", nullable: true),
                    CheckedById = table.Column<Guid>(type: "uuid", nullable: true),
                    CheckedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_VisionCriteria", x => x.Id);
                    table.ForeignKey(
                        name: "FK_VisionCriteria_People_CheckedById",
                        column: x => x.CheckedById,
                        principalTable: "People",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_VisionCriteria_Visions_VisionId",
                        column: x => x.VisionId,
                        principalTable: "Visions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_WorkItems_VisionId",
                table: "WorkItems",
                column: "VisionId");

            migrationBuilder.CreateIndex(
                name: "IX_VisionCriteria_CheckedById",
                table: "VisionCriteria",
                column: "CheckedById");

            migrationBuilder.CreateIndex(
                name: "IX_VisionCriteria_VisionId_Number",
                table: "VisionCriteria",
                columns: new[] { "VisionId", "Number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Visions_ApprovedById",
                table: "Visions",
                column: "ApprovedById");

            migrationBuilder.CreateIndex(
                name: "IX_Visions_ClaimedById",
                table: "Visions",
                column: "ClaimedById");

            migrationBuilder.CreateIndex(
                name: "IX_Visions_CreatedById",
                table: "Visions",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_Visions_ProjectId",
                table: "Visions",
                column: "ProjectId");

            migrationBuilder.AddForeignKey(
                name: "FK_WorkItems_Visions_VisionId",
                table: "WorkItems",
                column: "VisionId",
                principalTable: "Visions",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_WorkItems_Visions_VisionId",
                table: "WorkItems");

            migrationBuilder.DropTable(
                name: "VisionCriteria");

            migrationBuilder.DropTable(
                name: "Visions");

            migrationBuilder.DropIndex(
                name: "IX_WorkItems_VisionId",
                table: "WorkItems");

            migrationBuilder.DropColumn(
                name: "VisionCriterion",
                table: "WorkItems");

            migrationBuilder.DropColumn(
                name: "VisionId",
                table: "WorkItems");
        }
    }
}
