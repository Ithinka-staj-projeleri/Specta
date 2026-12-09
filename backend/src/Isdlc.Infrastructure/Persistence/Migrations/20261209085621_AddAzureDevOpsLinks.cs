using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Isdlc.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddAzureDevOpsLinks : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "AzureDevOpsProjectLinks",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<int>(type: "int", nullable: false),
                    ProjectId = table.Column<int>(type: "int", nullable: false),
                    AzureProjectId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AzureProjectName = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    WorkItemType = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                    AreaPath = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    LastSyncedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedById = table.Column<int>(type: "int", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    UpdatedById = table.Column<int>(type: "int", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AzureDevOpsProjectLinks", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AzureDevOpsProjectLinks_Projects_ProjectId",
                        column: x => x.ProjectId,
                        principalTable: "Projects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AzureDevOpsProjectLinks_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AzureDevOpsProjectLinks_Users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AzureDevOpsProjectLinks_Users_UpdatedById",
                        column: x => x.UpdatedById,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "AzureDevOpsWorkItemLinks",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<int>(type: "int", nullable: false),
                    ProjectId = table.Column<int>(type: "int", nullable: false),
                    WorkItemId = table.Column<int>(type: "int", nullable: false),
                    AzureProjectId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ExternalId = table.Column<int>(type: "int", nullable: true),
                    ExternalUrl = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    ExternalRevision = table.Column<int>(type: "int", nullable: true),
                    ExternalState = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                    ChangeCount = table.Column<int>(type: "int", nullable: false),
                    PushedChangeCount = table.Column<int>(type: "int", nullable: false),
                    IsFailed = table.Column<bool>(type: "bit", nullable: false),
                    Attempts = table.Column<int>(type: "int", nullable: false),
                    LastSyncedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    LastError = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedById = table.Column<int>(type: "int", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    UpdatedById = table.Column<int>(type: "int", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AzureDevOpsWorkItemLinks", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AzureDevOpsWorkItemLinks_Projects_ProjectId",
                        column: x => x.ProjectId,
                        principalTable: "Projects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AzureDevOpsWorkItemLinks_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AzureDevOpsWorkItemLinks_Users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AzureDevOpsWorkItemLinks_Users_UpdatedById",
                        column: x => x.UpdatedById,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AzureDevOpsWorkItemLinks_WorkItems_WorkItemId",
                        column: x => x.WorkItemId,
                        principalTable: "WorkItems",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AzureDevOpsProjectLinks_CreatedById",
                table: "AzureDevOpsProjectLinks",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_AzureDevOpsProjectLinks_ProjectId",
                table: "AzureDevOpsProjectLinks",
                column: "ProjectId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AzureDevOpsProjectLinks_TenantId",
                table: "AzureDevOpsProjectLinks",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_AzureDevOpsProjectLinks_UpdatedById",
                table: "AzureDevOpsProjectLinks",
                column: "UpdatedById");

            migrationBuilder.CreateIndex(
                name: "IX_AzureDevOpsWorkItemLinks_CreatedById",
                table: "AzureDevOpsWorkItemLinks",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_AzureDevOpsWorkItemLinks_ProjectId",
                table: "AzureDevOpsWorkItemLinks",
                column: "ProjectId");

            migrationBuilder.CreateIndex(
                name: "IX_AzureDevOpsWorkItemLinks_TenantId_ExternalId",
                table: "AzureDevOpsWorkItemLinks",
                columns: new[] { "TenantId", "ExternalId" },
                unique: true,
                filter: "[ExternalId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_AzureDevOpsWorkItemLinks_UpdatedById",
                table: "AzureDevOpsWorkItemLinks",
                column: "UpdatedById");

            migrationBuilder.CreateIndex(
                name: "IX_AzureDevOpsWorkItemLinks_WorkItemId",
                table: "AzureDevOpsWorkItemLinks",
                column: "WorkItemId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AzureDevOpsProjectLinks");

            migrationBuilder.DropTable(
                name: "AzureDevOpsWorkItemLinks");
        }
    }
}
