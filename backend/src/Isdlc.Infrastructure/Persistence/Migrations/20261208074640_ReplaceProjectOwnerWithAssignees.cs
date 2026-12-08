using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Isdlc.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// The request form asks the type, the assignees (none or more) and the priority. The single owner becomes
    /// the project's one assignee; requests without a priority become Normal and every record's type Emin değilim.
    /// </summary>
    public partial class ReplaceProjectOwnerWithAssignees : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Type",
                table: "Projects",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: false,
                defaultValue: "Unsure");

            // Priority is asked on the request form now; requests without one become Normal.
            migrationBuilder.Sql("UPDATE Projects SET Priority = N'Medium' WHERE Priority IS NULL AND Kind = N'Request';");

            migrationBuilder.CreateTable(
                name: "ProjectAssignees",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<int>(type: "int", nullable: false),
                    ProjectId = table.Column<int>(type: "int", nullable: false),
                    UserId = table.Column<int>(type: "int", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedById = table.Column<int>(type: "int", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    UpdatedById = table.Column<int>(type: "int", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProjectAssignees", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ProjectAssignees_Projects_ProjectId",
                        column: x => x.ProjectId,
                        principalTable: "Projects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ProjectAssignees_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ProjectAssignees_Users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ProjectAssignees_Users_UpdatedById",
                        column: x => x.UpdatedById,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ProjectAssignees_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ProjectAssignees_CreatedById",
                table: "ProjectAssignees",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_ProjectAssignees_ProjectId_UserId",
                table: "ProjectAssignees",
                columns: new[] { "ProjectId", "UserId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ProjectAssignees_TenantId",
                table: "ProjectAssignees",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_ProjectAssignees_UpdatedById",
                table: "ProjectAssignees",
                column: "UpdatedById");

            migrationBuilder.CreateIndex(
                name: "IX_ProjectAssignees_UserId",
                table: "ProjectAssignees",
                column: "UserId");

            // The owner becomes the project's one assignee, recorded as of the project's last change.
            migrationBuilder.Sql(@"
INSERT INTO ProjectAssignees (TenantId, ProjectId, UserId, CreatedAt, CreatedById)
SELECT TenantId, Id, OwnerId, ISNULL(UpdatedAt, CreatedAt), ISNULL(UpdatedById, CreatedById)
FROM Projects WHERE OwnerId IS NOT NULL;");

            migrationBuilder.DropForeignKey(
                name: "FK_Projects_Users_OwnerId",
                table: "Projects");

            migrationBuilder.DropIndex(
                name: "IX_Projects_OwnerId",
                table: "Projects");

            migrationBuilder.DropColumn(
                name: "OwnerId",
                table: "Projects");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "OwnerId",
                table: "Projects",
                type: "int",
                nullable: true);

            // The first assignee by name becomes the owner again; Acil had no place before.
            migrationBuilder.Sql(@"
UPDATE p SET OwnerId = (SELECT TOP 1 a.UserId FROM ProjectAssignees a JOIN Users u ON u.Id = a.UserId
                        WHERE a.ProjectId = p.Id ORDER BY u.FullName)
FROM Projects p;
UPDATE Projects SET Priority = N'High' WHERE Priority = N'Urgent';");

            migrationBuilder.DropTable(
                name: "ProjectAssignees");

            migrationBuilder.DropColumn(
                name: "Type",
                table: "Projects");

            migrationBuilder.CreateIndex(
                name: "IX_Projects_OwnerId",
                table: "Projects",
                column: "OwnerId");

            migrationBuilder.AddForeignKey(
                name: "FK_Projects_Users_OwnerId",
                table: "Projects",
                column: "OwnerId",
                principalTable: "Users",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }
    }
}
