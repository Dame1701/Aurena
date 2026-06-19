using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Podcast.Plugin.Data.Migrations
{
    /// <inheritdoc />
    public partial class RemovePodcastFeedYear : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Year",
                table: "Pod_Feed");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<uint>(
                name: "Year",
                table: "Pod_Feed",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0u);
        }
    }
}
