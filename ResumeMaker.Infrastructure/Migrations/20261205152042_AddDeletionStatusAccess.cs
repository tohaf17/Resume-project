using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ResumeMaker.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddDeletionStatusAccess : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<string>(
                name: "ErrorMessage",
                table: "AccountDeletionRequests",
                type: "nvarchar(2000)",
                maxLength: 2000,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "nvarchar(max)",
                oldNullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "StatusAccessTokenExpiresAt",
                table: "AccountDeletionRequests",
                type: "datetime2",
                nullable: false,
                defaultValue: new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified));

            migrationBuilder.AddColumn<string>(
                name: "StatusAccessTokenHash",
                table: "AccountDeletionRequests",
                type: "nvarchar(64)",
                maxLength: 64,
                nullable: false,
                defaultValue: "");

            migrationBuilder.CreateIndex(
                name: "IX_AccountDeletionRequests_Id_StatusAccessTokenHash",
                table: "AccountDeletionRequests",
                columns: new[] { "Id", "StatusAccessTokenHash" });

            migrationBuilder.CreateIndex(
                name: "IX_AccountDeletionRequests_UserId_Status",
                table: "AccountDeletionRequests",
                columns: new[] { "UserId", "Status" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_AccountDeletionRequests_Id_StatusAccessTokenHash",
                table: "AccountDeletionRequests");

            migrationBuilder.DropIndex(
                name: "IX_AccountDeletionRequests_UserId_Status",
                table: "AccountDeletionRequests");

            migrationBuilder.DropColumn(
                name: "StatusAccessTokenExpiresAt",
                table: "AccountDeletionRequests");

            migrationBuilder.DropColumn(
                name: "StatusAccessTokenHash",
                table: "AccountDeletionRequests");

            migrationBuilder.AlterColumn<string>(
                name: "ErrorMessage",
                table: "AccountDeletionRequests",
                type: "nvarchar(max)",
                nullable: true,
                oldClrType: typeof(string),
                oldType: "nvarchar(2000)",
                oldMaxLength: 2000,
                oldNullable: true);
        }
    }
}
