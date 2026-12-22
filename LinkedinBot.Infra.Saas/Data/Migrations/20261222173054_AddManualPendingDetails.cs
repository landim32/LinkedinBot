using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace LinkedinBot.Infra.Saas.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddManualPendingDetails : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "discard_unconfirmed",
                schema: "saas",
                table: "user_jobs",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "pending_reason_code",
                schema: "saas",
                table: "user_jobs",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "pending_step",
                schema: "saas",
                table: "user_jobs",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "job_unanswered_questions",
                schema: "saas",
                columns: table => new
                {
                    job_unanswered_question_id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    user_id = table.Column<long>(type: "bigint", nullable: false),
                    user_job_id = table.Column<long>(type: "bigint", nullable: false),
                    position = table.Column<int>(type: "integer", nullable: false),
                    question = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    field_type = table.Column<int>(type: "integer", nullable: false),
                    options = table.Column<string>(type: "character varying(24576)", maxLength: 24576, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("job_unanswered_questions_pkey", x => x.job_unanswered_question_id);
                    table.ForeignKey(
                        name: "fk_user_job_job_unanswered_question",
                        column: x => x.user_job_id,
                        principalSchema: "saas",
                        principalTable: "user_jobs",
                        principalColumn: "user_job_id");
                    table.ForeignKey(
                        name: "fk_user_job_unanswered_question",
                        column: x => x.user_id,
                        principalSchema: "saas",
                        principalTable: "users",
                        principalColumn: "user_id");
                });

            migrationBuilder.CreateIndex(
                name: "ix_job_unanswered_questions_user_id",
                schema: "saas",
                table: "job_unanswered_questions",
                column: "user_id");

            migrationBuilder.CreateIndex(
                name: "ix_job_unanswered_questions_user_job_id_position",
                schema: "saas",
                table: "job_unanswered_questions",
                columns: new[] { "user_job_id", "position" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "job_unanswered_questions",
                schema: "saas");

            migrationBuilder.DropColumn(
                name: "discard_unconfirmed",
                schema: "saas",
                table: "user_jobs");

            migrationBuilder.DropColumn(
                name: "pending_reason_code",
                schema: "saas",
                table: "user_jobs");

            migrationBuilder.DropColumn(
                name: "pending_step",
                schema: "saas",
                table: "user_jobs");
        }
    }
}
