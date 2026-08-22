using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RetroFormats.Plugin.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddRetroTrackIsBeeper : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "IsBeeper",
                table: "Ret_RetroTrack",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "IsBeeper",
                table: "Ret_RetroTrack");
        }
    }
}
