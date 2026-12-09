using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Isdlc.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Requirement types are the company's own list (RequirementTypes, managed like labels) instead of the fixed
    /// Business / Functional / NonFunctional. A requirement's type is optional.
    /// </summary>
    public partial class AddRequirementTypes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "TypeId",
                table: "Requirements",
                type: "int",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "RequirementTypes",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<int>(type: "int", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedById = table.Column<int>(type: "int", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    UpdatedById = table.Column<int>(type: "int", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RequirementTypes", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RequirementTypes_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RequirementTypes_Users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RequirementTypes_Users_UpdatedById",
                        column: x => x.UpdatedById,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Requirements_TypeId",
                table: "Requirements",
                column: "TypeId");

            migrationBuilder.CreateIndex(
                name: "IX_RequirementTypes_CreatedById",
                table: "RequirementTypes",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_RequirementTypes_TenantId_Name",
                table: "RequirementTypes",
                columns: new[] { "TenantId", "Name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_RequirementTypes_UpdatedById",
                table: "RequirementTypes",
                column: "UpdatedById");

            migrationBuilder.AddForeignKey(
                name: "FK_Requirements_RequirementTypes_TypeId",
                table: "Requirements",
                column: "TypeId",
                principalTable: "RequirementTypes",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            // The fixed types become each company's own types, only in companies that used them, with the names the
            // screens showed; every requirement keeps its type. A new company starts with none.
            migrationBuilder.Sql(@"
INSERT INTO [RequirementTypes] ([TenantId], [Name], [IsActive], [CreatedAt], [CreatedById])
SELECT r.[TenantId], n.[Name], 1, SYSUTCDATETIME(), MIN(r.[CreatedById])
FROM [Requirements] r
JOIN (VALUES ('Business', N'İş gereksinimi'), ('Functional', N'Fonksiyonel'), ('NonFunctional', N'Fonksiyonel olmayan')) AS n([Code], [Name]) ON n.[Code] = r.[Type]
GROUP BY r.[TenantId], n.[Name];

UPDATE r SET r.[TypeId] = t.[Id]
FROM [Requirements] r
JOIN (VALUES ('Business', N'İş gereksinimi'), ('Functional', N'Fonksiyonel'), ('NonFunctional', N'Fonksiyonel olmayan')) AS n([Code], [Name]) ON n.[Code] = r.[Type]
JOIN [RequirementTypes] t ON t.[TenantId] = r.[TenantId] AND t.[Name] = n.[Name];");

            migrationBuilder.DropColumn(
                name: "Type",
                table: "Requirements");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Types named like the old fixed ones go back to them; any other type becomes Functional.
            migrationBuilder.AddColumn<string>(
                name: "Type",
                table: "Requirements",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: false,
                defaultValue: "Functional");

            migrationBuilder.Sql(@"
UPDATE r SET r.[Type] = n.[Code]
FROM [Requirements] r
JOIN [RequirementTypes] t ON t.[Id] = r.[TypeId]
JOIN (VALUES ('Business', N'İş gereksinimi'), ('Functional', N'Fonksiyonel'), ('NonFunctional', N'Fonksiyonel olmayan')) AS n([Code], [Name]) ON n.[Name] = t.[Name];");

            migrationBuilder.DropForeignKey(
                name: "FK_Requirements_RequirementTypes_TypeId",
                table: "Requirements");

            migrationBuilder.DropTable(
                name: "RequirementTypes");

            migrationBuilder.DropIndex(
                name: "IX_Requirements_TypeId",
                table: "Requirements");

            migrationBuilder.DropColumn(
                name: "TypeId",
                table: "Requirements");
        }
    }
}
