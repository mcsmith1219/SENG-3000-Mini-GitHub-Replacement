using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MiniGitHub.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class PreventDuplicateAcceptance : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Repositories_StudentId",
                table: "Repositories");

            migrationBuilder.CreateIndex(
                name: "IX_Repositories_StudentId_AssignmentId",
                table: "Repositories",
                columns: new[] { "StudentId", "AssignmentId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Repositories_StudentId_AssignmentId",
                table: "Repositories");

            migrationBuilder.CreateIndex(
                name: "IX_Repositories_StudentId",
                table: "Repositories",
                column: "StudentId");
        }
    }
}
