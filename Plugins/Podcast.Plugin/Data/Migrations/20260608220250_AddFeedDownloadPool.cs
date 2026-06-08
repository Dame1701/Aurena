using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Podcast.Plugin.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddFeedDownloadPool : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "DownloadPoolId",
                table: "Pod_Feed",
                type: "TEXT",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "DownloadPoolId",
                table: "Pod_Feed");
        }
    }
}
