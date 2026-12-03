using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ResumeMaker.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddEpic2PhotosAndPublishing : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "BlocksOrder",
                table: "ResumeVersions",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ColorScheme",
                table: "ResumeVersions",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "FontFamily",
                table: "ResumeVersions",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Language",
                table: "ResumeVersions",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "PhotoId",
                table: "ResumeVersions",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "BlocksOrder",
                table: "Resumes",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ColorScheme",
                table: "Resumes",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "CurrentPhotoId",
                table: "Resumes",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "FontFamily",
                table: "Resumes",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Language",
                table: "Resumes",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PublicSlug",
                table: "Resumes",
                type: "nvarchar(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "PublishedVersionId",
                table: "Resumes",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "ResumePhotos",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ResumeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    BlobKey = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    ContentType = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    FileSizeBytes = table.Column<long>(type: "bigint", nullable: false),
                    ImageWidth = table.Column<int>(type: "int", nullable: false),
                    ImageHeight = table.Column<int>(type: "int", nullable: false),
                    CropX = table.Column<double>(type: "float", nullable: false),
                    CropY = table.Column<double>(type: "float", nullable: false),
                    CropWidth = table.Column<double>(type: "float", nullable: false),
                    CropHeight = table.Column<double>(type: "float", nullable: false),
                    Zoom = table.Column<double>(type: "float", nullable: false),
                    IsCurrent = table.Column<bool>(type: "bit", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ResumePhotos", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ResumePhotos_Resumes_ResumeId",
                        column: x => x.ResumeId,
                        principalTable: "Resumes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Resumes_PublicSlug",
                table: "Resumes",
                column: "PublicSlug",
                unique: true,
                filter: "[PublicSlug] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_ResumePhotos_ResumeId",
                table: "ResumePhotos",
                column: "ResumeId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ResumePhotos");

            migrationBuilder.DropIndex(
                name: "IX_Resumes_PublicSlug",
                table: "Resumes");

            migrationBuilder.DropColumn(
                name: "BlocksOrder",
                table: "ResumeVersions");

            migrationBuilder.DropColumn(
                name: "ColorScheme",
                table: "ResumeVersions");

            migrationBuilder.DropColumn(
                name: "FontFamily",
                table: "ResumeVersions");

            migrationBuilder.DropColumn(
                name: "Language",
                table: "ResumeVersions");

            migrationBuilder.DropColumn(
                name: "PhotoId",
                table: "ResumeVersions");

            migrationBuilder.DropColumn(
                name: "BlocksOrder",
                table: "Resumes");

            migrationBuilder.DropColumn(
                name: "ColorScheme",
                table: "Resumes");

            migrationBuilder.DropColumn(
                name: "CurrentPhotoId",
                table: "Resumes");

            migrationBuilder.DropColumn(
                name: "FontFamily",
                table: "Resumes");

            migrationBuilder.DropColumn(
                name: "Language",
                table: "Resumes");

            migrationBuilder.DropColumn(
                name: "PublicSlug",
                table: "Resumes");

            migrationBuilder.DropColumn(
                name: "PublishedVersionId",
                table: "Resumes");
        }
    }
}
