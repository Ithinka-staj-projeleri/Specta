using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Isdlc.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Ek geliştirme is removed: new work on a project is a new milestone in the same project, like a new Epic in Azure
    /// DevOps. Existing add-ons stay as projects of their own and keep their codes ("14 / EG-01"), work items and records;
    /// only the link to their project goes.
    /// </summary>
    public partial class RemoveAddOns : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Projects_Projects_ParentProjectId",
                table: "Projects");

            migrationBuilder.DropIndex(
                name: "IX_Projects_ParentProjectId",
                table: "Projects");

            migrationBuilder.DropColumn(
                name: "ParentProjectId",
                table: "Projects");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "ParentProjectId",
                table: "Projects",
                type: "int",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Projects_ParentProjectId",
                table: "Projects",
                column: "ParentProjectId");

            migrationBuilder.AddForeignKey(
                name: "FK_Projects_Projects_ParentProjectId",
                table: "Projects",
                column: "ParentProjectId",
                principalTable: "Projects",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            // Codes still tell which project an add-on belonged to: "14 / EG-01" → the company's project "14".
            migrationBuilder.Sql(@"
UPDATE a SET a.[ParentProjectId] = p.[Id]
FROM [Projects] a
JOIN [Projects] p ON p.[TenantId] = a.[TenantId]
    AND p.[Code] = LEFT(a.[Code], CHARINDEX(' / EG-', a.[Code]) - 1)
WHERE CHARINDEX(' / EG-', a.[Code]) > 1;");
        }
    }
}
