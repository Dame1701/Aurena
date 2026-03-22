using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Album.Plugin.Migrations
{
    /// <inheritdoc />
    public partial class Initial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Alb_Album",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    Name = table.Column<string>(type: "TEXT", nullable: false),
                    Artist = table.Column<string>(type: "TEXT", nullable: false),
                    Year = table.Column<uint>(type: "INTEGER", nullable: false),
                    Disc = table.Column<uint>(type: "INTEGER", nullable: false),
                    DirectoryPath = table.Column<string>(type: "TEXT", nullable: false),
                    MediaPoolId = table.Column<Guid>(type: "TEXT", nullable: true),
                    ArtworkPath = table.Column<string>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Alb_Album", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Alb_Album_Aud_MediaPool_MediaPoolId",
                        column: x => x.MediaPoolId,
                        principalTable: "Aud_MediaPool",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "Alb_AlbumTrack",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    Name = table.Column<string>(type: "TEXT", nullable: false),
                    Index = table.Column<int>(type: "INTEGER", nullable: false),
                    Duration = table.Column<TimeSpan>(type: "TEXT", nullable: false),
                    FilePath = table.Column<string>(type: "TEXT", nullable: false),
                    AlbumId = table.Column<Guid>(type: "TEXT", nullable: false)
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
                name: "IX_Alb_Album_DirectoryPath_MediaPoolId",
                table: "Alb_Album",
                columns: new[] { "DirectoryPath", "MediaPoolId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Alb_Album_MediaPoolId",
                table: "Alb_Album",
                column: "MediaPoolId");

            migrationBuilder.CreateIndex(
                name: "IX_Alb_AlbumTrack_AlbumId",
                table: "Alb_AlbumTrack",
                column: "AlbumId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Alb_AlbumTrack");

            migrationBuilder.DropTable(
                name: "Alb_Album");
        }
    }
}
