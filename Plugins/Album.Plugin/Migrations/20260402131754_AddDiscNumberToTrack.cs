using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Album.Plugin.Migrations
{
    /// <inheritdoc />
    public partial class AddDiscNumberToTrack : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "DiscNumber",
                table: "Alb_AlbumTrack",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "DiscNumber",
                table: "Alb_AlbumTrack");
        }
    }
}
