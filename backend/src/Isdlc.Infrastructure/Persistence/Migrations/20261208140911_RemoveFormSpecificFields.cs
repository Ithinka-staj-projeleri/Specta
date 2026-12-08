using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Isdlc.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RemoveFormSpecificFields : Migration
    {
        /// <inheritdoc />
        /// <summary>
        /// Fields copied from Ithinka's own forms are dropped: the Talep Ret / Erteleme Formu's reason categories and
        /// "Kararı veren" (the user who decides is already recorded), the minutes' visit and ISDLC stage fields, and the
        /// risk's "Talep Sahibi ile paylaşılır". The eight meeting types become four generic ones.
        /// </summary>
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                UPDATE [Meetings] SET [Type] = CASE [Type]
                    WHEN 'RequestInterview' THEN 'Customer'
                    WHEN 'CustomerVisit' THEN 'Customer'
                    WHEN 'Review' THEN 'Status'
                    WHEN 'ProjectEvaluation' THEN 'Status'
                    WHEN 'Internal' THEN 'Internal'
                    ELSE 'General' END;
                """);

            migrationBuilder.DropColumn(
                name: "IsSharedWithRequester",
                table: "Risks");

            migrationBuilder.DropColumn(
                name: "DecidedBy",
                table: "RequestDecisions");

            migrationBuilder.DropColumn(
                name: "ReasonOther",
                table: "RequestDecisions");

            migrationBuilder.DropColumn(
                name: "Reasons",
                table: "RequestDecisions");

            migrationBuilder.DropColumn(
                name: "CompletedActivities",
                table: "Meetings");

            migrationBuilder.DropColumn(
                name: "CompletedStages",
                table: "Meetings");

            migrationBuilder.DropColumn(
                name: "OngoingStages",
                table: "Meetings");

            migrationBuilder.DropColumn(
                name: "PlannedActivities",
                table: "Meetings");

            migrationBuilder.DropColumn(
                name: "ReturnDate",
                table: "Meetings");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "IsSharedWithRequester",
                table: "Risks",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "DecidedBy",
                table: "RequestDecisions",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "ReasonOther",
                table: "RequestDecisions",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Reasons",
                table: "RequestDecisions",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: false,
                defaultValue: "[]");

            migrationBuilder.AddColumn<string>(
                name: "CompletedActivities",
                table: "Meetings",
                type: "nvarchar(4000)",
                maxLength: 4000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CompletedStages",
                table: "Meetings",
                type: "nvarchar(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "OngoingStages",
                table: "Meetings",
                type: "nvarchar(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PlannedActivities",
                table: "Meetings",
                type: "nvarchar(4000)",
                maxLength: 4000,
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "ReturnDate",
                table: "Meetings",
                type: "date",
                nullable: true);

            // The four types back to the closest earlier ones.
            migrationBuilder.Sql("""
                UPDATE [Meetings] SET [Type] = CASE [Type]
                    WHEN 'Customer' THEN 'RequestInterview'
                    WHEN 'Status' THEN 'Review'
                    WHEN 'Internal' THEN 'Internal'
                    ELSE 'AnalysisSession' END;
                """);
        }
    }
}
