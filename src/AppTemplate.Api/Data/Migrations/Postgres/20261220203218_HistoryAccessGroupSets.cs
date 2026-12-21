using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AppTemplate.Api.Data.Migrations.Postgres
{
    /// <summary>
    /// A record may have several access groups. History keeps them space-separated in the renamed
    /// columns; a stored single group is already a valid list of one, so rows keep their meaning.
    /// Down does not convert rows with several groups, because picking one would falsify history. It fails
    /// on a list longer than 100 characters. The previous version matches a shorter list to no group, so
    /// only administrators see that history and members may miss its live updates. Nobody gains access.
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

            migrationBuilder.AlterColumn<string>(
                name: "AccessGroups",
                table: "History",
                type: "text",
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(100)",
                oldMaxLength: 100,
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "PreviousAccessGroups",
                table: "History",
                type: "text",
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(100)",
                oldMaxLength: 100,
                oldNullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<string>(
                name: "AccessGroups",
                table: "History",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "text",
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "PreviousAccessGroups",
                table: "History",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "text",
                oldNullable: true);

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
