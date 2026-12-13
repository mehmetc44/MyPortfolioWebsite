using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Server.Migrations
{
    /// <inheritdoc />
    public partial class AddCvFieldsAndFeaturedProject : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "IsFeaturedInCv",
                table: "Projects",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "CvEmail",
                table: "Profiles",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CvLocation_DE",
                table: "Profiles",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CvLocation_EN",
                table: "Profiles",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CvLocation_TR",
                table: "Profiles",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CvPhone",
                table: "Profiles",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CvSummary_DE",
                table: "Profiles",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CvSummary_EN",
                table: "Profiles",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CvSummary_TR",
                table: "Profiles",
                type: "text",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "IsFeaturedInCv",
                table: "Projects");

            migrationBuilder.DropColumn(
                name: "CvEmail",
                table: "Profiles");

            migrationBuilder.DropColumn(
                name: "CvLocation_DE",
                table: "Profiles");

            migrationBuilder.DropColumn(
                name: "CvLocation_EN",
                table: "Profiles");

            migrationBuilder.DropColumn(
                name: "CvLocation_TR",
                table: "Profiles");

            migrationBuilder.DropColumn(
                name: "CvPhone",
                table: "Profiles");

            migrationBuilder.DropColumn(
                name: "CvSummary_DE",
                table: "Profiles");

            migrationBuilder.DropColumn(
                name: "CvSummary_EN",
                table: "Profiles");

            migrationBuilder.DropColumn(
                name: "CvSummary_TR",
                table: "Profiles");
        }
    }
}
