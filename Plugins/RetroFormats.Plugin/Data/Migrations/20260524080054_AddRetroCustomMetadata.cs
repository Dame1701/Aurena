using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RetroFormats.Plugin.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddRetroCustomMetadata : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "CustomName",
                table: "Ret_RetroTrack",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CustomArtist",
                table: "Ret_RetroCollection",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CustomName",
                table: "Ret_RetroCollection",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CustomYear",
                table: "Ret_RetroCollection",
                type: "TEXT",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CustomName",
                table: "Ret_RetroTrack");

            migrationBuilder.DropColumn(
                name: "CustomArtist",
                table: "Ret_RetroCollection");

            migrationBuilder.DropColumn(
                name: "CustomName",
                table: "Ret_RetroCollection");

            migrationBuilder.DropColumn(
                name: "CustomYear",
                table: "Ret_RetroCollection");
        }
    }
}
