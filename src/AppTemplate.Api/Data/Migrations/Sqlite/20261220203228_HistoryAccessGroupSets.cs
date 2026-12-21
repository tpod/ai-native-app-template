using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AppTemplate.Api.Data.Migrations.Sqlite
{
    /// <summary>
    /// A record may have several access groups. History keeps them space-separated in the renamed
    /// columns; a stored single group is already a valid list of one, so rows keep their meaning.
    /// SQLite ignores the length limit, so only the names change.
    /// Down does not convert rows with several groups, because picking one would falsify history. The
    /// previous version matches such a list to no group, so only administrators see that history.
    /// </summary>
    public partial class HistoryAccessGroupSets : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameColumn(
                name: "AccessGroup",
                table: "History",
                newName: "AccessGroups");

            migrationBuilder.RenameColumn(
                name: "PreviousAccessGroup",
                table: "History",
                newName: "PreviousAccessGroups");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameColumn(
                name: "AccessGroups",
                table: "History",
                newName: "AccessGroup");

            migrationBuilder.RenameColumn(
                name: "PreviousAccessGroups",
                table: "History",
                newName: "PreviousAccessGroup");
        }
    }
}
