using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace ResumeMaker.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AlignEpicPublicContent : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "IsPublished",
                table: "ResumeTemplates",
                type: "bit",
                nullable: false,
                defaultValue: true);

            migrationBuilder.InsertData(
                table: "StaticPages",
                columns: new[] { "Id", "Content", "IsPublished", "Slug", "Title", "UpdatedAt" },
                values: new object[,]
                {
                    { new Guid("44444444-4444-4444-4444-444444444444"), "Безкоштовні шаблони доступні гостям. Преміум-шаблони позначено в галереї.", true, "pricing", "Тарифи", new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc) },
                    { new Guid("55555555-5555-5555-5555-555555555555"), "Почати резюме можна без акаунта. Оберіть безкоштовний шаблон, збережіть чернетку та завантажте PDF. Після входу можна перенести чернетку в акаунт.", true, "faq", "Поширені запитання", new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc) }
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                table: "StaticPages",
                keyColumn: "Id",
                keyValue: new Guid("44444444-4444-4444-4444-444444444444"));

            migrationBuilder.DeleteData(
                table: "StaticPages",
                keyColumn: "Id",
                keyValue: new Guid("55555555-5555-5555-5555-555555555555"));

            migrationBuilder.DropColumn(
                name: "IsPublished",
                table: "ResumeTemplates");
        }
    }
}
