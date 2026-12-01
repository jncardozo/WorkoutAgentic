using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WorkoutAgentic.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddInvitationsAndCaptureBudgets : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "AccessExpiresUtc",
                table: "AspNetUsers",
                type: "TEXT",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "CaptureUsage",
                columns: table => new
                {
                    Scope = table.Column<string>(type: "TEXT", maxLength: 80, nullable: false),
                    DayUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                    Requests = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CaptureUsage", x => new { x.Scope, x.DayUtc });
                });

            migrationBuilder.CreateTable(
                name: "StudentInvitations",
                columns: table => new
                {
                    TokenHash = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                    NormalizedEmail = table.Column<string>(type: "TEXT", maxLength: 180, nullable: false),
                    ExpiresUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                    ConsumedUtc = table.Column<DateTime>(type: "TEXT", nullable: true),
                    AccessDays = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StudentInvitations", x => x.TokenHash);
                });

            migrationBuilder.CreateIndex(
                name: "IX_CaptureUsage_DayUtc",
                table: "CaptureUsage",
                column: "DayUtc");

            migrationBuilder.CreateIndex(
                name: "IX_StudentInvitations_NormalizedEmail",
                table: "StudentInvitations",
                column: "NormalizedEmail");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CaptureUsage");

            migrationBuilder.DropTable(
                name: "StudentInvitations");

            migrationBuilder.DropColumn(
                name: "AccessExpiresUtc",
                table: "AspNetUsers");
        }
    }
}
