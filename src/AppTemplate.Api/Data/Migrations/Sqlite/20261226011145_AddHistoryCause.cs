using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AppTemplate.Api.Data.Migrations.Sqlite
{
    /// <inheritdoc />
    public partial class AddHistoryCause : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "CausationId",
                table: "History",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CauseKind",
                table: "History",
                type: "TEXT",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CauseName",
                table: "History",
                type: "TEXT",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CauseReference",
                table: "History",
                type: "TEXT",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "CorrelationId",
                table: "History",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Step",
                table: "History",
                type: "TEXT",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "SettingUses",
                columns: table => new
                {
                    Id = table.Column<long>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    ExecutionId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Name = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                    Value = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                    Unit = table.Column<string>(type: "TEXT", maxLength: 50, nullable: false),
                    Level = table.Column<string>(type: "TEXT", maxLength: 50, nullable: false),
                    ScopeId = table.Column<Guid>(type: "TEXT", nullable: true),
                    EntryId = table.Column<Guid>(type: "TEXT", nullable: true),
                    StartsAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: true),
                    IsDefault = table.Column<bool>(type: "INTEGER", nullable: false),
                    Clamped = table.Column<bool>(type: "INTEGER", nullable: false),
                    OccurredAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SettingUses", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_History_CorrelationId",
                table: "History",
                column: "CorrelationId");

            migrationBuilder.CreateIndex(
                name: "IX_History_ExecutionId",
                table: "History",
                column: "ExecutionId");

            migrationBuilder.CreateIndex(
                name: "IX_SettingUses_ExecutionId",
                table: "SettingUses",
                column: "ExecutionId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "SettingUses");

            migrationBuilder.DropIndex(
                name: "IX_History_CorrelationId",
                table: "History");

            migrationBuilder.DropIndex(
                name: "IX_History_ExecutionId",
                table: "History");

            migrationBuilder.DropColumn(
                name: "CausationId",
                table: "History");

            migrationBuilder.DropColumn(
                name: "CauseKind",
                table: "History");

            migrationBuilder.DropColumn(
                name: "CauseName",
                table: "History");

            migrationBuilder.DropColumn(
                name: "CauseReference",
                table: "History");

            migrationBuilder.DropColumn(
                name: "CorrelationId",
                table: "History");

            migrationBuilder.DropColumn(
                name: "Step",
                table: "History");
        }
    }
}
