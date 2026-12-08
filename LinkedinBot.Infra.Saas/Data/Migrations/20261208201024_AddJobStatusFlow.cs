using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace LinkedinBot.Infra.Saas.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddJobStatusFlow : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "FoundAt",
                schema: "saas",
                table: "job_history",
                type: "timestamp with time zone",
                nullable: false,
                defaultValue: new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified));

            migrationBuilder.AddColumn<bool>(
                name: "IsCompatibleByAi",
                schema: "saas",
                table: "job_history",
                type: "boolean",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "SearchPreferenceId",
                schema: "saas",
                table: "job_history",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "UpdatedAt",
                schema: "saas",
                table: "job_history",
                type: "timestamp with time zone",
                nullable: false,
                defaultValue: new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified));

            migrationBuilder.CreateTable(
                name: "job_status_transitions",
                schema: "saas",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    JobId = table.Column<int>(type: "integer", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    FromStatus = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    ToStatus = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    Score = table.Column<double>(type: "double precision", nullable: true),
                    At = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_job_status_transitions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_job_status_transitions_job_history_JobId",
                        column: x => x.JobId,
                        principalSchema: "saas",
                        principalTable: "job_history",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_job_history_SearchPreferenceId",
                schema: "saas",
                table: "job_history",
                column: "SearchPreferenceId");

            migrationBuilder.CreateIndex(
                name: "IX_job_history_UserId_Status",
                schema: "saas",
                table: "job_history",
                columns: new[] { "UserId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_job_status_transitions_JobId",
                schema: "saas",
                table: "job_status_transitions",
                column: "JobId");

            // Existing rows: dates from AnalyzedAt (not -infinity), the local "Skipped" (not Easy Apply) is now
            // ManualPending, and each job gets its first transition.
            migrationBuilder.Sql("""
                UPDATE saas.job_history SET "FoundAt" = "AnalyzedAt", "UpdatedAt" = COALESCE("AppliedAt", "AnalyzedAt");
                UPDATE saas.job_history SET "Status" = 'ManualPending' WHERE "Status" = 'Skipped';
                INSERT INTO saas.job_status_transitions ("JobId", "UserId", "FromStatus", "ToStatus", "Reason", "Score", "At")
                SELECT "Id", "UserId", NULL, "Status", LEFT("Reason", 1000), "ConfidenceScore", "AnalyzedAt" FROM saas.job_history;
                """);

            migrationBuilder.AddForeignKey(
                name: "FK_job_history_search_preferences_SearchPreferenceId",
                schema: "saas",
                table: "job_history",
                column: "SearchPreferenceId",
                principalSchema: "saas",
                principalTable: "search_preferences",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Back to the local bot's status names (new statuses have no equivalent: kept as text).
            migrationBuilder.Sql("""UPDATE saas.job_history SET "Status" = 'Skipped' WHERE "Status" = 'ManualPending';""");

            migrationBuilder.DropForeignKey(
                name: "FK_job_history_search_preferences_SearchPreferenceId",
                schema: "saas",
                table: "job_history");

            migrationBuilder.DropTable(
                name: "job_status_transitions",
                schema: "saas");

            migrationBuilder.DropIndex(
                name: "IX_job_history_SearchPreferenceId",
                schema: "saas",
                table: "job_history");

            migrationBuilder.DropIndex(
                name: "IX_job_history_UserId_Status",
                schema: "saas",
                table: "job_history");

            migrationBuilder.DropColumn(
                name: "FoundAt",
                schema: "saas",
                table: "job_history");

            migrationBuilder.DropColumn(
                name: "IsCompatibleByAi",
                schema: "saas",
                table: "job_history");

            migrationBuilder.DropColumn(
                name: "SearchPreferenceId",
                schema: "saas",
                table: "job_history");

            migrationBuilder.DropColumn(
                name: "UpdatedAt",
                schema: "saas",
                table: "job_history");
        }
    }
}
