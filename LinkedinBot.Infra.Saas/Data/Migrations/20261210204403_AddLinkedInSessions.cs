using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace LinkedinBot.Infra.Saas.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddLinkedInSessions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "linkedin_sessions",
                schema: "saas",
                columns: table => new
                {
                    linkedin_session_id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    user_id = table.Column<long>(type: "bigint", nullable: false),
                    encrypted_storage_state = table.Column<string>(type: "character varying(1048748)", maxLength: 1048748, nullable: true),
                    storage_state_expires_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    cookie_count = table.Column<int>(type: "integer", nullable: false),
                    encrypted_email = table.Column<string>(type: "character varying(1188)", maxLength: 1188, nullable: true),
                    encrypted_password = table.Column<string>(type: "character varying(972)", maxLength: 972, nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("linkedin_sessions_pkey", x => x.linkedin_session_id);
                    table.ForeignKey(
                        name: "fk_user_linkedin_session",
                        column: x => x.user_id,
                        principalSchema: "saas",
                        principalTable: "users",
                        principalColumn: "user_id");
                });

            migrationBuilder.CreateIndex(
                name: "ix_linkedin_sessions_user_id",
                schema: "saas",
                table: "linkedin_sessions",
                column: "user_id",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "linkedin_sessions",
                schema: "saas");
        }
    }
}
