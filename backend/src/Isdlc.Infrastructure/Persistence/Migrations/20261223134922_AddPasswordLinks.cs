using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Isdlc.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddPasswordLinks : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "IsInvitationPending",
                table: "Users",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTime>(
                name: "PasswordLinkExpiresAt",
                table: "Users",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PasswordLinkHash",
                table: "Users",
                type: "nvarchar(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "PasswordLinkSentAt",
                table: "Users",
                type: "datetime2",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Users_PasswordLinkHash",
                table: "Users",
                column: "PasswordLinkHash",
                unique: true,
                filter: "[PasswordLinkHash] IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Users_PasswordLinkHash",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "IsInvitationPending",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "PasswordLinkExpiresAt",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "PasswordLinkHash",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "PasswordLinkSentAt",
                table: "Users");
        }
    }
}
