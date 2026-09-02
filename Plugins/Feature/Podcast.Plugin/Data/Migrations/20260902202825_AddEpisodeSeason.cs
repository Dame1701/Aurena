using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Podcast.Plugin.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddEpisodeSeason : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "SeasonNumber",
                table: "Pod_Episode",
                type: "INTEGER",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "SeasonNumber",
                table: "Pod_Episode");
        }
    }
}
