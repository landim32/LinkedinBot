using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace LinkedinBot.Infra.Saas.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddBotQueue : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "bot_runs",
                schema: "saas",
                columns: table => new
                {
                    bot_run_id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    user_id = table.Column<long>(type: "bigint", nullable: false),
                    search_preference_id = table.Column<long>(type: "bigint", nullable: true),
                    status = table.Column<int>(type: "integer", nullable: false, defaultValue: 1),
                    attempts = table.Column<int>(type: "integer", nullable: false),
                    job_id = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    reason = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    queued_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    started_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    finished_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("bot_runs_pkey", x => x.bot_run_id);
                    table.ForeignKey(
                        name: "fk_search_preference_bot_run",
                        column: x => x.search_preference_id,
                        principalSchema: "saas",
                        principalTable: "search_preferences",
                        principalColumn: "search_preference_id");
                    table.ForeignKey(
                        name: "fk_user_bot_run",
                        column: x => x.user_id,
                        principalSchema: "saas",
                        principalTable: "users",
                        principalColumn: "user_id");
                });

            migrationBuilder.CreateTable(
                name: "bot_states",
                schema: "saas",
                columns: table => new
                {
                    bot_state_id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    user_id = table.Column<long>(type: "bigint", nullable: false),
                    paused = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    paused_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    updated_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("bot_states_pkey", x => x.bot_state_id);
                    table.ForeignKey(
                        name: "fk_user_bot_state",
                        column: x => x.user_id,
                        principalSchema: "saas",
                        principalTable: "users",
                        principalColumn: "user_id");
                });

            migrationBuilder.CreateIndex(
                name: "ix_bot_runs_search_preference_id",
                schema: "saas",
                table: "bot_runs",
                column: "search_preference_id");

            migrationBuilder.CreateIndex(
                name: "ix_bot_runs_status",
                schema: "saas",
                table: "bot_runs",
                column: "status");

            migrationBuilder.CreateIndex(
                name: "ix_bot_runs_user_id_active",
                schema: "saas",
                table: "bot_runs",
                column: "user_id",
                unique: true,
                filter: "status IN (1, 2, 3)");

            migrationBuilder.CreateIndex(
                name: "ix_bot_runs_user_id_queued_at",
                schema: "saas",
                table: "bot_runs",
                columns: new[] { "user_id", "queued_at" });

            migrationBuilder.CreateIndex(
                name: "ix_bot_states_user_id",
                schema: "saas",
                table: "bot_states",
                column: "user_id",
                unique: true);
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
        }
    }
}
