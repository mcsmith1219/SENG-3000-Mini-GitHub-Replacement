using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MiniGitHub.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class InitialUsers : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // The first version used EnsureCreated, so its Users table may already exist.
            migrationBuilder.Sql("""
                CREATE TABLE IF NOT EXISTS "Users" (
                    "Id" TEXT NOT NULL CONSTRAINT "PK_Users" PRIMARY KEY,
                    "Name" TEXT NOT NULL,
                    "Role" TEXT NOT NULL,
                    CONSTRAINT "CK_Users_Role" CHECK ("Role" IN ('Instructor', 'Student'))
                );
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Users");
        }
    }
}
