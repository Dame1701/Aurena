using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Albums.Plugin.Data.Migrations
{
    /// <inheritdoc />
    public partial class Initial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Alb_Artist",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    Name = table.Column<string>(type: "TEXT", nullable: false),
                    SortName = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Alb_Artist", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Alb_Album",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    Name = table.Column<string>(type: "TEXT", nullable: false),
                    SortName = table.Column<string>(type: "TEXT", nullable: false),
                    Version = table.Column<Guid>(type: "TEXT", nullable: false),
                    ArtistId = table.Column<Guid>(type: "TEXT", nullable: false),
                    MbReleaseGroupId = table.Column<string>(type: "TEXT", nullable: true),
                    Genres = table.Column<string>(type: "TEXT", nullable: true),
                    DateAdded = table.Column<DateTime>(type: "TEXT", nullable: false),
                    DirectoryPath = table.Column<string>(type: "TEXT", nullable: false),
                    MediaPoolId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Year = table.Column<uint>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Alb_Album", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Alb_Album_Alb_Artist_ArtistId",
                        column: x => x.ArtistId,
                        principalTable: "Alb_Artist",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Alb_AlbumGenre",
                columns: table => new
                {
                    AlbumId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Name = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Alb_AlbumGenre", x => new { x.AlbumId, x.Name });
                    table.ForeignKey(
                        name: "FK_Alb_AlbumGenre_Alb_Album_AlbumId",
                        column: x => x.AlbumId,
                        principalTable: "Alb_Album",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "Alb_AlbumTrack",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    MbRecordingId = table.Column<string>(type: "TEXT", nullable: true),
                    AlbumId = table.Column<Guid>(type: "TEXT", nullable: false),
                    MediaPoolId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Name = table.Column<string>(type: "TEXT", nullable: false),
                    Index = table.Column<int>(type: "INTEGER", nullable: false),
                    DiscNumber = table.Column<int>(type: "INTEGER", nullable: false),
                    Duration = table.Column<TimeSpan>(type: "TEXT", nullable: false),
                    FilePath = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Alb_AlbumTrack", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Alb_AlbumTrack_Alb_Album_AlbumId",
                        column: x => x.AlbumId,
                        principalTable: "Alb_Album",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Alb_Album_ArtistId",
                table: "Alb_Album",
                column: "ArtistId");

            migrationBuilder.CreateIndex(
                name: "IX_Alb_Album_MbReleaseGroupId",
                table: "Alb_Album",
                column: "MbReleaseGroupId");

            migrationBuilder.CreateIndex(
                name: "IX_Alb_Album_MediaPoolId_DirectoryPath",
                table: "Alb_Album",
                columns: new[] { "MediaPoolId", "DirectoryPath" });

            migrationBuilder.CreateIndex(
                name: "IX_Alb_Album_Name_ArtistId",
                table: "Alb_Album",
                columns: new[] { "Name", "ArtistId" });

            migrationBuilder.CreateIndex(
                name: "IX_Alb_Album_SortName",
                table: "Alb_Album",
                column: "SortName");

            migrationBuilder.CreateIndex(
                name: "IX_Alb_AlbumGenre_Name",
                table: "Alb_AlbumGenre",
                column: "Name");

            migrationBuilder.CreateIndex(
                name: "IX_Alb_AlbumTrack_AlbumId",
                table: "Alb_AlbumTrack",
                column: "AlbumId");

            migrationBuilder.CreateIndex(
                name: "IX_Alb_Artist_Name",
                table: "Alb_Artist",
                column: "Name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Alb_Artist_SortName",
                table: "Alb_Artist",
                column: "SortName");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Alb_AlbumGenre");

            migrationBuilder.DropTable(
                name: "Alb_AlbumTrack");

            migrationBuilder.DropTable(
                name: "Alb_Album");

            migrationBuilder.DropTable(
                name: "Alb_Artist");
        }
    }
}
