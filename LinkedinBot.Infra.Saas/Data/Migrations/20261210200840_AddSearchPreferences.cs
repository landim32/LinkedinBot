using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace LinkedinBot.Infra.Saas.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddSearchPreferences : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "search_preferences",
                schema: "saas",
                columns: table => new
                {
                    search_preference_id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    user_id = table.Column<long>(type: "bigint", nullable: false),
                    name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    keywords = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    geo_id = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    distance = table.Column<int>(type: "integer", nullable: false),
                    experience_level = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    remote_filter = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    salary_expectation = table.Column<int>(type: "integer", nullable: false),
                    search_interval_minutes = table.Column<int>(type: "integer", nullable: false),
                    compatibility_threshold = table.Column<double>(type: "double precision", nullable: false),
                    enabled = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true),
                    next_run_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("search_preferences_pkey", x => x.search_preference_id);
                    table.ForeignKey(
                        name: "fk_user_search_preference",
                        column: x => x.user_id,
                        principalSchema: "saas",
                        principalTable: "users",
                        principalColumn: "user_id");
                });

            migrationBuilder.CreateIndex(
                name: "ix_search_preferences_user_id",
                schema: "saas",
                table: "search_preferences",
                column: "user_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "search_preferences",
                schema: "saas");
        }
    }
}
