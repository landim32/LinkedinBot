using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LinkedinBot.Infra.Sqlite.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddExternalApplyColumns : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ExternalUrl",
                table: "job_history",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "FieldsFilled",
                table: "job_history",
                type: "INTEGER",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ExternalUrl",
                table: "job_history");

            migrationBuilder.DropColumn(
                name: "FieldsFilled",
                table: "job_history");
        }
    }
}
