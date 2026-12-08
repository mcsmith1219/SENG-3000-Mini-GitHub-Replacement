using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MiniGitHub.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddAcceptancesAndNotifications : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "AssignmentAcceptances",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    StudentId = table.Column<Guid>(type: "TEXT", nullable: false),
                    AssignmentId = table.Column<Guid>(type: "TEXT", nullable: false),
                    AcceptedAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: false),
                    Status = table.Column<string>(type: "TEXT", nullable: false),
                    RepositoryId = table.Column<Guid>(type: "TEXT", nullable: true),
                    CompletedAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AssignmentAcceptances", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AssignmentAcceptances_Assignments_AssignmentId",
                        column: x => x.AssignmentId,
                        principalTable: "Assignments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AssignmentAcceptances_Repositories_RepositoryId",
                        column: x => x.RepositoryId,
                        principalTable: "Repositories",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AssignmentAcceptances_Users_StudentId",
                        column: x => x.StudentId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Notifications",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    RecipientId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Message = table.Column<string>(type: "TEXT", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: false),
                    RepositoryId = table.Column<Guid>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Notifications", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Notifications_Repositories_RepositoryId",
                        column: x => x.RepositoryId,
                        principalTable: "Repositories",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Notifications_Users_RecipientId",
                        column: x => x.RecipientId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AssignmentAcceptances_AssignmentId",
                table: "AssignmentAcceptances",
                column: "AssignmentId");

            migrationBuilder.CreateIndex(
                name: "IX_AssignmentAcceptances_RepositoryId",
                table: "AssignmentAcceptances",
                column: "RepositoryId");

            migrationBuilder.CreateIndex(
                name: "IX_AssignmentAcceptances_Status",
                table: "AssignmentAcceptances",
                column: "Status");

            migrationBuilder.CreateIndex(
                name: "IX_AssignmentAcceptances_StudentId_AssignmentId",
                table: "AssignmentAcceptances",
                columns: new[] { "StudentId", "AssignmentId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Notifications_RecipientId",
                table: "Notifications",
                column: "RecipientId");

            migrationBuilder.CreateIndex(
                name: "IX_Notifications_RepositoryId",
                table: "Notifications",
                column: "RepositoryId");

            // Repositories created before the asynchronous workflow have no acceptance record. Backfill a completed
            // acceptance for each one (reusing the repository's ID) so duplicate-acceptance checks still see them.
            migrationBuilder.Sql("""
                INSERT INTO "AssignmentAcceptances" ("Id", "StudentId", "AssignmentId", "AcceptedAt", "Status", "RepositoryId", "CompletedAt")
                SELECT "Id", "StudentId", "AssignmentId", "CreatedAt", 'Completed', "Id", "CreatedAt" FROM "Repositories";
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AssignmentAcceptances");

            migrationBuilder.DropTable(
                name: "Notifications");
        }
    }
}
