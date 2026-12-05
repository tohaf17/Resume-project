using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ResumeMaker.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddDeletionRetryAndBlobCleanup : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "AttemptCount",
                table: "AccountDeletionRequests",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateTime>(
                name: "NextAttemptAt",
                table: "AccountDeletionRequests",
                type: "datetime2",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_AccountDeletionRequests_Status_NextAttemptAt",
                table: "AccountDeletionRequests",
                columns: new[] { "Status", "NextAttemptAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_AccountDeletionRequests_Status_NextAttemptAt",
                table: "AccountDeletionRequests");

            migrationBuilder.DropColumn(
                name: "AttemptCount",
                table: "AccountDeletionRequests");

            migrationBuilder.DropColumn(
                name: "NextAttemptAt",
                table: "AccountDeletionRequests");
        }
    }
}
