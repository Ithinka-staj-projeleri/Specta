using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Isdlc.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// The request form becomes the same for every company: name, description, owner, due date and the company's own
    /// fields. The fields copied from one company's Talep Kayıt Formu are dropped. Down brings the columns back empty.
    /// </summary>
    public partial class SimplifyRequestForm : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<string>(
                name: "Description",
                table: "Projects",
                type: "nvarchar(4000)",
                maxLength: 4000,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(2000)",
                oldMaxLength: 2000);

            // The requester and the notes are kept at the end of the description; channel, type and request date go
            // (CreatedAt says when the request was recorded).
            migrationBuilder.Sql(@"
UPDATE Projects SET Description = LEFT(Description + ISNULL(CHAR(10) + CHAR(10) + NULLIF(CONCAT_WS(CHAR(10),
    N'Talep sahibi: ' + NULLIF(CustomerName, N''),
    N'Talebi ileten: ' + NULLIF(RequesterName, N'') + ISNULL(N' (' + RequesterContact + N')', N''),
    N'Notlar: ' + Notes), N''), N''), 4000)
WHERE Kind = N'Request';");

            migrationBuilder.DropColumn(
                name: "CustomerName",
                table: "Projects");

            migrationBuilder.DropColumn(
                name: "Notes",
                table: "Projects");

            migrationBuilder.DropColumn(
                name: "RequestChannel",
                table: "Projects");

            migrationBuilder.DropColumn(
                name: "RequestChannelOther",
                table: "Projects");

            migrationBuilder.DropColumn(
                name: "RequestDate",
                table: "Projects");

            migrationBuilder.DropColumn(
                name: "RequestType",
                table: "Projects");

            migrationBuilder.DropColumn(
                name: "RequesterContact",
                table: "Projects");

            migrationBuilder.DropColumn(
                name: "RequesterName",
                table: "Projects");

        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("UPDATE Projects SET Description = LEFT(Description, 2000) WHERE LEN(Description) > 2000;");

            migrationBuilder.AlterColumn<string>(
                name: "Description",
                table: "Projects",
                type: "nvarchar(2000)",
                maxLength: 2000,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(4000)",
                oldMaxLength: 4000);

            migrationBuilder.AddColumn<string>(
                name: "CustomerName",
                table: "Projects",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "Notes",
                table: "Projects",
                type: "nvarchar(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RequestChannel",
                table: "Projects",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "RequestChannelOther",
                table: "Projects",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "RequestDate",
                table: "Projects",
                type: "date",
                nullable: false,
                defaultValue: new DateOnly(1, 1, 1));

            migrationBuilder.AddColumn<string>(
                name: "RequestType",
                table: "Projects",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "RequesterContact",
                table: "Projects",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RequesterName",
                table: "Projects",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: false,
                defaultValue: "");
        }
    }
}
