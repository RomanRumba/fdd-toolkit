using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Fdd.Core.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class MemberSettings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {

            migrationBuilder.CreateTable(
                name: "MemberSettings",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    ProjectId = table.Column<Guid>(type: "TEXT", nullable: false),
                    PersonId = table.Column<Guid>(type: "TEXT", nullable: false),
                    NotificationAddress = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true),
                    NotifyOnCoreFeatures = table.Column<bool>(type: "INTEGER", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MemberSettings", x => x.Id);
                    table.ForeignKey(
                        name: "FK_MemberSettings_People_PersonId",
                        column: x => x.PersonId,
                        principalTable: "People",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_MemberSettings_Projects_ProjectId",
                        column: x => x.ProjectId,
                        principalTable: "Projects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_MemberSettings_PersonId",
                table: "MemberSettings",
                column: "PersonId");

            migrationBuilder.CreateIndex(
                name: "IX_MemberSettings_ProjectId_PersonId",
                table: "MemberSettings",
                columns: new[] { "ProjectId", "PersonId" },
                unique: true);

            // Each person's address and core flag were on People, shared by every project; copy them to each project the
            // person is in, then drop the old columns.
            migrationBuilder.Sql("INSERT INTO \"MemberSettings\" (\"Id\", \"ProjectId\", \"PersonId\", \"NotificationAddress\", \"NotifyOnCoreFeatures\", \"CreatedAt\", \"UpdatedAt\") SELECT upper(hex(randomblob(4)) || '-' || hex(randomblob(2)) || '-' || hex(randomblob(2)) || '-' || hex(randomblob(2)) || '-' || hex(randomblob(6))), m.\"ProjectId\", p.\"Id\", p.\"NotificationAddress\", p.\"NotifyOnCoreFeatures\", p.\"CreatedAt\", p.\"UpdatedAt\" FROM \"People\" p JOIN (SELECT DISTINCT \"ProjectId\", \"PersonId\" FROM \"PersonRoles\") m ON m.\"PersonId\" = p.\"Id\" WHERE p.\"NotificationAddress\" IS NOT NULL OR p.\"NotifyOnCoreFeatures\" = 1");

            migrationBuilder.DropColumn(
                name: "NotificationAddress",
                table: "People");

            migrationBuilder.DropColumn(
                name: "NotifyOnCoreFeatures",
                table: "People");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "MemberSettings");

            migrationBuilder.AddColumn<string>(
                name: "NotificationAddress",
                table: "People",
                type: "TEXT",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "NotifyOnCoreFeatures",
                table: "People",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);
        }
    }
}
