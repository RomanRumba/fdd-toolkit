using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Fdd.Persistence.SqlServer.Migrations
{
    /// <inheritdoc />
    public partial class QuotedApprovalCheck : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_WorkItemApprovals_PersonOrRole",
                table: "WorkItemApprovals");

            migrationBuilder.AddCheckConstraint(
                name: "CK_WorkItemApprovals_PersonOrRole",
                table: "WorkItemApprovals",
                sql: "(\"ApproverPersonId\" IS NOT NULL AND \"ApproverRoleId\" IS NULL) OR (\"ApproverPersonId\" IS NULL AND \"ApproverRoleId\" IS NOT NULL)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_WorkItemApprovals_PersonOrRole",
                table: "WorkItemApprovals");

            migrationBuilder.AddCheckConstraint(
                name: "CK_WorkItemApprovals_PersonOrRole",
                table: "WorkItemApprovals",
                sql: "(ApproverPersonId IS NOT NULL AND ApproverRoleId IS NULL) OR (ApproverPersonId IS NULL AND ApproverRoleId IS NOT NULL)");
        }
    }
}
