using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LinkedinBot.Infra.Saas.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddAccessLost : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "access_lost_at",
                schema: "saas",
                table: "bot_states",
                type: "timestamp without time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "access_lost_reason",
                schema: "saas",
                table: "bot_states",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "unconfirmed_runs",
                schema: "saas",
                table: "bot_states",
                type: "integer",
                nullable: false,
                defaultValue: 0);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "access_lost_at",
                schema: "saas",
                table: "bot_states");

            migrationBuilder.DropColumn(
                name: "access_lost_reason",
                schema: "saas",
                table: "bot_states");

            migrationBuilder.DropColumn(
                name: "unconfirmed_runs",
                schema: "saas",
                table: "bot_states");
        }
    }
}
