using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace AppTemplate.Api.Data.Migrations.Postgres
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
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CauseKind",
                table: "History",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CauseName",
                table: "History",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CauseReference",
                table: "History",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "CorrelationId",
                table: "History",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Step",
                table: "History",
                type: "text",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "SettingUses",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ExecutionId = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Value = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Unit = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    Level = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    ScopeId = table.Column<Guid>(type: "uuid", nullable: true),
                    EntryId = table.Column<Guid>(type: "uuid", nullable: true),
                    StartsAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    IsDefault = table.Column<bool>(type: "boolean", nullable: false),
                    Clamped = table.Column<bool>(type: "boolean", nullable: false),
                    OccurredAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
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
