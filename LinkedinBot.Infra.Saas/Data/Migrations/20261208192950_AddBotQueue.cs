using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LinkedinBot.Infra.Saas.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddBotQueue : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "NextRunAt",
                schema: "saas",
                table: "search_preferences",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "bot_runs",
                schema: "saas",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    SearchPreferenceId = table.Column<Guid>(type: "uuid", nullable: false),
                    Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Attempts = table.Column<int>(type: "integer", nullable: false),
                    JobId = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    Error = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    QueuedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    StartedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    FinishedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_bot_runs", x => x.Id);
                    table.ForeignKey(
                        name: "FK_bot_runs_search_preferences_SearchPreferenceId",
                        column: x => x.SearchPreferenceId,
                        principalSchema: "saas",
                        principalTable: "search_preferences",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_bot_runs_users_UserId",
                        column: x => x.UserId,
                        principalSchema: "saas",
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "bot_states",
                schema: "saas",
                columns: table => new
                {
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    Paused = table.Column<bool>(type: "boolean", nullable: false),
                    PausedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_bot_states", x => x.UserId);
                    table.ForeignKey(
                        name: "FK_bot_states_users_UserId",
                        column: x => x.UserId,
                        principalSchema: "saas",
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_search_preferences_Enabled_NextRunAt",
                schema: "saas",
                table: "search_preferences",
                columns: new[] { "Enabled", "NextRunAt" });

            migrationBuilder.CreateIndex(
                name: "IX_bot_runs_SearchPreferenceId",
                schema: "saas",
                table: "bot_runs",
                column: "SearchPreferenceId");

            migrationBuilder.CreateIndex(
                name: "IX_bot_runs_Status",
                schema: "saas",
                table: "bot_runs",
                column: "Status");

            migrationBuilder.CreateIndex(
                name: "IX_bot_runs_UserId_QueuedAt",
                schema: "saas",
                table: "bot_runs",
                columns: new[] { "UserId", "QueuedAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "bot_runs",
                schema: "saas");

            migrationBuilder.DropTable(
                name: "bot_states",
                schema: "saas");

            migrationBuilder.DropIndex(
                name: "IX_search_preferences_Enabled_NextRunAt",
                schema: "saas",
                table: "search_preferences");

            migrationBuilder.DropColumn(
                name: "NextRunAt",
                schema: "saas",
                table: "search_preferences");
        }
    }
}
