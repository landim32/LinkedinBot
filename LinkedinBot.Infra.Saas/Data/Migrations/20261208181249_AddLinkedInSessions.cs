using System;
using Microsoft.EntityFrameworkCore.Migrations;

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
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    EncryptedStorageState = table.Column<string>(type: "text", nullable: true),
                    StorageStateExpiresAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CookieCount = table.Column<int>(type: "integer", nullable: false),
                    EncryptedEmail = table.Column<string>(type: "text", nullable: true),
                    EncryptedPassword = table.Column<string>(type: "text", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_linkedin_sessions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_linkedin_sessions_users_UserId",
                        column: x => x.UserId,
                        principalSchema: "saas",
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_linkedin_sessions_UserId",
                schema: "saas",
                table: "linkedin_sessions",
                column: "UserId",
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
