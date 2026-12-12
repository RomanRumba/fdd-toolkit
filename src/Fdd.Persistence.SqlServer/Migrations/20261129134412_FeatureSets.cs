using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Fdd.Persistence.SqlServer.Migrations
{
    /// <inheritdoc />
    public partial class FeatureSets : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "FeatureSetId",
                table: "WorkItems",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "FeatureSets",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ProjectId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    SubjectArea = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    ChiefProgrammerId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    PlannedFinish = table.Column<DateOnly>(type: "date", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FeatureSets", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FeatureSets_People_ChiefProgrammerId",
                        column: x => x.ChiefProgrammerId,
                        principalTable: "People",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FeatureSets_Projects_ProjectId",
                        column: x => x.ProjectId,
                        principalTable: "Projects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_WorkItems_FeatureSetId",
                table: "WorkItems",
                column: "FeatureSetId");

            migrationBuilder.CreateIndex(
                name: "IX_FeatureSets_ChiefProgrammerId",
                table: "FeatureSets",
                column: "ChiefProgrammerId");

            migrationBuilder.CreateIndex(
                name: "IX_FeatureSets_ProjectId_Name",
                table: "FeatureSets",
                columns: new[] { "ProjectId", "Name" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_WorkItems_FeatureSets_FeatureSetId",
                table: "WorkItems",
                column: "FeatureSetId",
                principalTable: "FeatureSets",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_WorkItems_FeatureSets_FeatureSetId",
                table: "WorkItems");

            migrationBuilder.DropTable(
                name: "FeatureSets");

            migrationBuilder.DropIndex(
                name: "IX_WorkItems_FeatureSetId",
                table: "WorkItems");

            migrationBuilder.DropColumn(
                name: "FeatureSetId",
                table: "WorkItems");
        }
    }
}
