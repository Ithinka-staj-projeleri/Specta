using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Isdlc.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Kaybedildi (Lost) and Yönlendirildi (Redirected) came from one company's sales flow and are removed; such projects
    /// become Reddedildi (Rejected). Their reason stays in the rejection decision and the old status in the record history.
    /// The status is stored as text, so only the data changes.
    /// </summary>
    public partial class RemoveLostAndRedirectedStatuses : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("UPDATE [Projects] SET [Status] = 'Rejected' WHERE [Status] IN ('Lost', 'Redirected');");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Nothing to undo: which rejected projects were lost or redirected is only in the record history.
        }
    }
}
