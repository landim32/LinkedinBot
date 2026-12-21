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
            migrationBuilder.AlterColumn<int>(
                name: "status",
                schema: "saas",
                table: "user_jobs",
                type: "integer",
                nullable: false,
                defaultValue: 1,
                oldClrType: typeof(int),
                oldType: "integer");

            migrationBuilder.AlterColumn<DateTime>(
                name: "analyzed_at",
                schema: "saas",
                table: "user_jobs",
                type: "timestamp without time zone",
                nullable: true,
                oldClrType: typeof(DateTime),
                oldType: "timestamp without time zone");

            migrationBuilder.AddColumn<DateTime>(
                name: "found_at",
                schema: "saas",
                table: "user_jobs",
                type: "timestamp without time zone",
                nullable: false,
                defaultValue: new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified));

            migrationBuilder.AddColumn<int>(
                name: "processing_attempts",
                schema: "saas",
                table: "user_jobs",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<long>(
                name: "search_preference_id",
                schema: "saas",
                table: "user_jobs",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "should_apply",
                schema: "saas",
                table: "user_jobs",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTime>(
                name: "updated_at",
                schema: "saas",
                table: "user_jobs",
                type: "timestamp without time zone",
                nullable: false,
                defaultValue: new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified));

            migrationBuilder.CreateTable(
                name: "job_status_transitions",
                schema: "saas",
                columns: table => new
                {
                    job_status_transition_id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    user_id = table.Column<long>(type: "bigint", nullable: false),
                    user_job_id = table.Column<long>(type: "bigint", nullable: false),
                    from_status = table.Column<int>(type: "integer", nullable: true),
                    to_status = table.Column<int>(type: "integer", nullable: false),
                    reason = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    score = table.Column<double>(type: "double precision", nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("job_status_transitions_pkey", x => x.job_status_transition_id);
                    table.ForeignKey(
                        name: "fk_user_job_job_status_transition",
                        column: x => x.user_job_id,
                        principalSchema: "saas",
                        principalTable: "user_jobs",
                        principalColumn: "user_job_id");
                    table.ForeignKey(
                        name: "fk_user_job_status_transition",
                        column: x => x.user_id,
                        principalSchema: "saas",
                        principalTable: "users",
                        principalColumn: "user_id");
                });

            // Existing jobs (written with the local ApplicationStatus: Applied 0, Skipped 1, Failed 2, Incompatible 3)
            // move to JobStatus (Applied 6, ManualPending 5, Failed 7, Incompatible 3); dates come from the old
            // columns, and each job gets its current status as its first transition.
            migrationBuilder.Sql("""
                UPDATE saas.user_jobs SET
                    status = CASE status WHEN 0 THEN 6 WHEN 1 THEN 5 WHEN 2 THEN 7 ELSE 3 END,
                    should_apply = (status IN (0, 1)),
                    found_at = analyzed_at,
                    updated_at = COALESCE(applied_at, analyzed_at);
                INSERT INTO saas.job_status_transitions (user_id, user_job_id, from_status, to_status, reason, score, created_at)
                SELECT user_id, user_job_id, NULL, status, reason, confidence_score, updated_at FROM saas.user_jobs;
                """);

            migrationBuilder.CreateIndex(
                name: "ix_user_jobs_search_preference_id",
                schema: "saas",
                table: "user_jobs",
                column: "search_preference_id");

            migrationBuilder.CreateIndex(
                name: "ix_user_jobs_user_id_status_updated_at",
                schema: "saas",
                table: "user_jobs",
                columns: new[] { "user_id", "status", "updated_at" });

            migrationBuilder.CreateIndex(
                name: "ix_job_status_transitions_user_id",
                schema: "saas",
                table: "job_status_transitions",
                column: "user_id");

            migrationBuilder.CreateIndex(
                name: "ix_job_status_transitions_user_job_id_created_at",
                schema: "saas",
                table: "job_status_transitions",
                columns: new[] { "user_job_id", "created_at" });

            migrationBuilder.AddForeignKey(
                name: "fk_search_preference_user_job",
                schema: "saas",
                table: "user_jobs",
                column: "search_preference_id",
                principalSchema: "saas",
                principalTable: "search_preferences",
                principalColumn: "search_preference_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // DESTRUCTIVE: back up saas.user_jobs and saas.job_status_transitions first (README, "Rolling back the job
            // status flow migration"). The transitions and the new columns are dropped.
            // Back to ApplicationStatus; the statuses the local bot does not know (Found, Analyzed, AutoApply) were not
            // decided yet and become Skipped. analyzed_at is required again.
            migrationBuilder.Sql("""
                UPDATE saas.user_jobs SET
                    status = CASE status WHEN 6 THEN 0 WHEN 7 THEN 2 WHEN 3 THEN 3 ELSE 1 END,
                    analyzed_at = COALESCE(analyzed_at, found_at);
                """);

            migrationBuilder.DropForeignKey(
                name: "fk_search_preference_user_job",
                schema: "saas",
                table: "user_jobs");

            migrationBuilder.DropTable(
                name: "job_status_transitions",
                schema: "saas");

            migrationBuilder.DropIndex(
                name: "ix_user_jobs_search_preference_id",
                schema: "saas",
                table: "user_jobs");

            migrationBuilder.DropIndex(
                name: "ix_user_jobs_user_id_status_updated_at",
                schema: "saas",
                table: "user_jobs");

            migrationBuilder.DropColumn(
                name: "found_at",
                schema: "saas",
                table: "user_jobs");

            migrationBuilder.DropColumn(
                name: "processing_attempts",
                schema: "saas",
                table: "user_jobs");

            migrationBuilder.DropColumn(
                name: "search_preference_id",
                schema: "saas",
                table: "user_jobs");

            migrationBuilder.DropColumn(
                name: "should_apply",
                schema: "saas",
                table: "user_jobs");

            migrationBuilder.DropColumn(
                name: "updated_at",
                schema: "saas",
                table: "user_jobs");

            migrationBuilder.AlterColumn<int>(
                name: "status",
                schema: "saas",
                table: "user_jobs",
                type: "integer",
                nullable: false,
                oldClrType: typeof(int),
                oldType: "integer",
                oldDefaultValue: 1);

            migrationBuilder.AlterColumn<DateTime>(
                name: "analyzed_at",
                schema: "saas",
                table: "user_jobs",
                type: "timestamp without time zone",
                nullable: false,
                defaultValue: new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified),
                oldClrType: typeof(DateTime),
                oldType: "timestamp without time zone",
                oldNullable: true);
        }
    }
}
