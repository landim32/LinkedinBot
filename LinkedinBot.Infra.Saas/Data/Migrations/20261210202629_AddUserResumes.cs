using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace LinkedinBot.Infra.Saas.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddUserResumes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "data_protection_keys",
                schema: "saas",
                columns: table => new
                {
                    data_protection_key_id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    friendly_name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    xml = table.Column<string>(type: "character varying(20000)", maxLength: 20000, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("data_protection_keys_pkey", x => x.data_protection_key_id);
                });

            migrationBuilder.CreateTable(
                name: "resumes",
                schema: "saas",
                columns: table => new
                {
                    resume_id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    user_id = table.Column<long>(type: "bigint", nullable: false),
                    encrypted_file_name = table.Column<string>(type: "character varying(1192)", maxLength: 1192, nullable: false),
                    storage_key = table.Column<string>(type: "character varying(260)", maxLength: 260, nullable: false),
                    size_bytes = table.Column<long>(type: "bigint", nullable: false),
                    encrypted_extracted_text = table.Column<string>(type: "character varying(400172)", maxLength: 400172, nullable: false),
                    encrypted_markdown = table.Column<string>(type: "character varying(200172)", maxLength: 200172, nullable: false),
                    markdown_generated_by_ai = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true),
                    markdown_edited_by_user = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    uploaded_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("resumes_pkey", x => x.resume_id);
                    table.ForeignKey(
                        name: "fk_user_resume",
                        column: x => x.user_id,
                        principalSchema: "saas",
                        principalTable: "users",
                        principalColumn: "user_id");
                });

            migrationBuilder.CreateIndex(
                name: "ix_resumes_user_id",
                schema: "saas",
                table: "resumes",
                column: "user_id",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "data_protection_keys",
                schema: "saas");

            migrationBuilder.DropTable(
                name: "resumes",
                schema: "saas");
        }
    }
}
