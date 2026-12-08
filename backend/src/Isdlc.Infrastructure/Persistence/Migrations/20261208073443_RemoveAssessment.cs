using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Isdlc.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RemoveAssessment : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // The level form and the customer fit survey go with the Assessment module, and so does a question's own option
            // list, which only they used. Their questions, options, filled-in forms and answers go too: there is no real
            // data, only samples (docs/data-model.md). An open issue taken from one of those answers keeps its text.
            migrationBuilder.Sql("""
                UPDATE oi SET oi.[SourceQuestionAnswerId] = NULL
                FROM [OpenIssues] oi
                JOIN [QuestionAnswers] a ON a.[Id] = oi.[SourceQuestionAnswerId]
                JOIN [Questions] q ON q.[Id] = a.[QuestionId]
                JOIN [QuestionSets] s ON s.[Id] = q.[QuestionSetId]
                WHERE s.[Code] IN ('level', 'customer-fit');

                DELETE a
                FROM [QuestionAnswers] a
                JOIN [Questions] q ON q.[Id] = a.[QuestionId]
                JOIN [QuestionSets] s ON s.[Id] = q.[QuestionSetId]
                WHERE s.[Code] IN ('level', 'customer-fit');

                DELETE f
                FROM [Questionnaires] f
                JOIN [QuestionSets] s ON s.[Id] = f.[QuestionSetId]
                WHERE s.[Code] IN ('level', 'customer-fit');

                DELETE o
                FROM [QuestionOptions] o
                JOIN [QuestionSets] s ON s.[Id] = o.[QuestionSetId]
                WHERE s.[Code] IN ('level', 'customer-fit') OR o.[QuestionId] IS NOT NULL;

                DELETE q
                FROM [Questions] q
                JOIN [QuestionSets] s ON s.[Id] = q.[QuestionSetId]
                WHERE s.[Code] IN ('level', 'customer-fit');

                DELETE FROM [QuestionSets] WHERE [Code] IN ('level', 'customer-fit');
                """);

            migrationBuilder.DropForeignKey(
                name: "FK_QuestionOptions_Questions_QuestionId",
                table: "QuestionOptions");

            migrationBuilder.DropIndex(
                name: "IX_QuestionOptions_QuestionId",
                table: "QuestionOptions");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Projects_Level",
                table: "Projects");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Projects_ResearchDays",
                table: "Projects");

            migrationBuilder.DropColumn(
                name: "AnswerMode",
                table: "QuestionSets");

            migrationBuilder.DropColumn(
                name: "Points",
                table: "QuestionOptions");

            migrationBuilder.DropColumn(
                name: "QuestionId",
                table: "QuestionOptions");

            migrationBuilder.DropColumn(
                name: "Level",
                table: "Projects");

            migrationBuilder.DropColumn(
                name: "ResearchDays",
                table: "Projects");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // The columns come back; the deleted sets, levels and answers do not. Every remaining set has shared options.
            migrationBuilder.AddColumn<string>(
                name: "AnswerMode",
                table: "QuestionSets",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: false,
                defaultValue: "SharedOptions");

            migrationBuilder.AddColumn<int>(
                name: "Points",
                table: "QuestionOptions",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "QuestionId",
                table: "QuestionOptions",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Level",
                table: "Projects",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ResearchDays",
                table: "Projects",
                type: "int",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_QuestionOptions_QuestionId",
                table: "QuestionOptions",
                column: "QuestionId");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Projects_Level",
                table: "Projects",
                sql: "[Level] BETWEEN 1 AND 3");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Projects_ResearchDays",
                table: "Projects",
                sql: "[ResearchDays] BETWEEN 1 AND 30");

            migrationBuilder.AddForeignKey(
                name: "FK_QuestionOptions_Questions_QuestionId",
                table: "QuestionOptions",
                column: "QuestionId",
                principalTable: "Questions",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }
    }
}
