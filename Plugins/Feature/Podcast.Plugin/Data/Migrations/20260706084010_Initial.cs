using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Podcast.Plugin.Data.Migrations
{
    /// <inheritdoc />
    public partial class Initial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Pod_Feed",
                columns: table => new
                {
                    CollectionId = table.Column<Guid>(type: "TEXT", nullable: false),
                    FeedUrl = table.Column<string>(type: "TEXT", nullable: false),
                    DownloadPoolId = table.Column<Guid>(type: "TEXT", nullable: true),
                    Description = table.Column<string>(type: "TEXT", nullable: true),
                    ImageUrl = table.Column<string>(type: "TEXT", nullable: true),
                    Category = table.Column<string>(type: "TEXT", nullable: true),
                    LastChecked = table.Column<DateTime>(type: "TEXT", nullable: true),
                    LastBuildDate = table.Column<DateTimeOffset>(type: "TEXT", nullable: true),
                    ArtworkPath = table.Column<string>(type: "TEXT", nullable: true),
                    Artist = table.Column<string>(type: "TEXT", nullable: false),
                    Name = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Pod_Feed", x => x.CollectionId);
                });

            migrationBuilder.CreateTable(
                name: "Pod_ListenState",
                columns: table => new
                {
                    EpisodeGuid = table.Column<string>(type: "TEXT", nullable: false),
                    PositionSeconds = table.Column<double>(type: "REAL", nullable: false),
                    Played = table.Column<bool>(type: "INTEGER", nullable: false),
                    LastPlayedAt = table.Column<DateTime>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Pod_ListenState", x => x.EpisodeGuid);
                });

            migrationBuilder.CreateTable(
                name: "Pod_Episode",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    FeedId = table.Column<Guid>(type: "TEXT", nullable: false),
                    EpisodeGuid = table.Column<string>(type: "TEXT", nullable: false),
                    EnclosureUrl = table.Column<string>(type: "TEXT", nullable: false),
                    LocalPath = table.Column<string>(type: "TEXT", nullable: true),
                    PublishedAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: false),
                    Description = table.Column<string>(type: "TEXT", nullable: true),
                    Name = table.Column<string>(type: "TEXT", nullable: false),
                    Index = table.Column<int>(type: "INTEGER", nullable: false),
                    Duration = table.Column<TimeSpan>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Pod_Episode", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Pod_Episode_Pod_Feed_FeedId",
                        column: x => x.FeedId,
                        principalTable: "Pod_Feed",
                        principalColumn: "CollectionId",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Pod_Episode_EpisodeGuid",
                table: "Pod_Episode",
                column: "EpisodeGuid");

            migrationBuilder.CreateIndex(
                name: "IX_Pod_Episode_FeedId",
                table: "Pod_Episode",
                column: "FeedId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Pod_Episode");

            migrationBuilder.DropTable(
                name: "Pod_ListenState");

            migrationBuilder.DropTable(
                name: "Pod_Feed");
        }
    }
}
