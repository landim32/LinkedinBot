using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace LinkedinBot.Infra.Saas.Data.Migrations
{
    /// <inheritdoc />
    public partial class InitialSaas : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "saas");

            migrationBuilder.CreateTable(
                name: "users",
                schema: "saas",
                columns: table => new
                {
                    user_id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    name = table.Column<string>(type: "character varying(240)", maxLength: 240, nullable: false),
                    email = table.Column<string>(type: "character varying(260)", maxLength: 260, nullable: false),
                    password_hash = table.Column<string>(type: "character varying(260)", maxLength: 260, nullable: true),
                    is_active = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true),
                    created_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("users_pkey", x => x.user_id);
                });

            migrationBuilder.CreateTable(
                name: "user_jobs",
                schema: "saas",
                columns: table => new
                {
                    user_job_id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    user_id = table.Column<long>(type: "bigint", nullable: false),
                    job_url = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: false),
                    title = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    company = table.Column<string>(type: "character varying(260)", maxLength: 260, nullable: false),
                    location = table.Column<string>(type: "character varying(260)", maxLength: 260, nullable: false),
                    description = table.Column<string>(type: "character varying(20000)", maxLength: 20000, nullable: true),
                    status = table.Column<int>(type: "integer", nullable: false),
                    reason = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    confidence_score = table.Column<double>(type: "double precision", nullable: true),
                    ai_message = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    key_matching_skills = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    missing_requirements = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    analyzed_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    applied_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("user_jobs_pkey", x => x.user_job_id);
                    table.ForeignKey(
                        name: "fk_user_user_job",
                        column: x => x.user_id,
                        principalSchema: "saas",
                        principalTable: "users",
                        principalColumn: "user_id");
                });

            migrationBuilder.CreateIndex(
                name: "ix_user_jobs_user_id_job_url",
                schema: "saas",
                table: "user_jobs",
                columns: new[] { "user_id", "job_url" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_users_email",
                schema: "saas",
                table: "users",
                column: "email",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "user_jobs",
                schema: "saas");

            migrationBuilder.DropTable(
                name: "users",
                schema: "saas");
        }
    }
}
