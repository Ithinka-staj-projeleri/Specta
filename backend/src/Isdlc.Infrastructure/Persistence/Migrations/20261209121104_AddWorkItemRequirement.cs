using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Isdlc.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddWorkItemRequirement : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "RequirementId",
                table: "WorkItems",
                type: "int",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_WorkItems_RequirementId",
                table: "WorkItems",
                column: "RequirementId");

            migrationBuilder.AddForeignKey(
                name: "FK_WorkItems_Requirements_RequirementId",
                table: "WorkItems",
                column: "RequirementId",
                principalTable: "Requirements",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_WorkItems_Requirements_RequirementId",
                table: "WorkItems");

            migrationBuilder.DropIndex(
                name: "IX_WorkItems_RequirementId",
                table: "WorkItems");

            migrationBuilder.DropColumn(
                name: "RequirementId",
                table: "WorkItems");
        }
    }
}
