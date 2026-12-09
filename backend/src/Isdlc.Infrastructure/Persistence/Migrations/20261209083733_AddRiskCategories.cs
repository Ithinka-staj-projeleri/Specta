using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Isdlc.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Risk categories are the company's own list (RiskCategories, managed like requirement types) instead of the fixed
    /// Technical / Scope / ... list from the Risk Analysis Form. A risk's category is optional.
    /// </summary>
    public partial class AddRiskCategories : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "CategoryId",
                table: "Risks",
                type: "int",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "RiskCategories",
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
                    table.PrimaryKey("PK_RiskCategories", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RiskCategories_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RiskCategories_Users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RiskCategories_Users_UpdatedById",
                        column: x => x.UpdatedById,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Risks_CategoryId",
                table: "Risks",
                column: "CategoryId");

            migrationBuilder.CreateIndex(
                name: "IX_RiskCategories_CreatedById",
                table: "RiskCategories",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_RiskCategories_TenantId_Name",
                table: "RiskCategories",
                columns: new[] { "TenantId", "Name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_RiskCategories_UpdatedById",
                table: "RiskCategories",
                column: "UpdatedById");

            migrationBuilder.AddForeignKey(
                name: "FK_Risks_RiskCategories_CategoryId",
                table: "Risks",
                column: "CategoryId",
                principalTable: "RiskCategories",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            // The fixed categories become each company's own categories, only in companies that used them, with the
            // names the screens showed; every risk keeps its category. A new company starts with none.
            migrationBuilder.Sql(@"
INSERT INTO [RiskCategories] ([TenantId], [Name], [IsActive], [CreatedAt], [CreatedById])
SELECT r.[TenantId], n.[Name], 1, SYSUTCDATETIME(), MIN(r.[CreatedById])
FROM [Risks] r
JOIN (VALUES ('Technical', N'Teknik'), ('Scope', N'Kapsam'), ('Stakeholder', N'Paydaş'), ('Schedule', N'Takvim'), ('Cost', N'Maliyet'), ('Data', N'Veri'), ('SecurityPrivacy', N'Güvenlik / Gizlilik'), ('Supplier', N'Tedarikçi')) AS n([Code], [Name]) ON n.[Code] = r.[Category]
GROUP BY r.[TenantId], n.[Name];

UPDATE r SET r.[CategoryId] = c.[Id]
FROM [Risks] r
JOIN (VALUES ('Technical', N'Teknik'), ('Scope', N'Kapsam'), ('Stakeholder', N'Paydaş'), ('Schedule', N'Takvim'), ('Cost', N'Maliyet'), ('Data', N'Veri'), ('SecurityPrivacy', N'Güvenlik / Gizlilik'), ('Supplier', N'Tedarikçi')) AS n([Code], [Name]) ON n.[Code] = r.[Category]
JOIN [RiskCategories] c ON c.[TenantId] = r.[TenantId] AND c.[Name] = n.[Name];");

            migrationBuilder.DropColumn(
                name: "Category",
                table: "Risks");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Categories named like the old fixed ones go back to them; any other category, or none, becomes Technical.
            migrationBuilder.AddColumn<string>(
                name: "Category",
                table: "Risks",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: false,
                defaultValue: "Technical");

            migrationBuilder.Sql(@"
UPDATE r SET r.[Category] = n.[Code]
FROM [Risks] r
JOIN [RiskCategories] c ON c.[Id] = r.[CategoryId]
JOIN (VALUES ('Technical', N'Teknik'), ('Scope', N'Kapsam'), ('Stakeholder', N'Paydaş'), ('Schedule', N'Takvim'), ('Cost', N'Maliyet'), ('Data', N'Veri'), ('SecurityPrivacy', N'Güvenlik / Gizlilik'), ('Supplier', N'Tedarikçi')) AS n([Code], [Name]) ON n.[Name] = c.[Name];");

            migrationBuilder.DropForeignKey(
                name: "FK_Risks_RiskCategories_CategoryId",
                table: "Risks");

            migrationBuilder.DropTable(
                name: "RiskCategories");

            migrationBuilder.DropIndex(
                name: "IX_Risks_CategoryId",
                table: "Risks");

            migrationBuilder.DropColumn(
                name: "CategoryId",
                table: "Risks");
        }
    }
}
