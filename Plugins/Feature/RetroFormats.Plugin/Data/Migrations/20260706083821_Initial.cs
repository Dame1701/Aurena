using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RetroFormats.Plugin.Data.Migrations
{
    /// <inheritdoc />
    public partial class Initial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Ret_RetroCollection",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    Name = table.Column<string>(type: "TEXT", nullable: false),
                    CustomName = table.Column<string>(type: "TEXT", nullable: true),
                    CustomArtist = table.Column<string>(type: "TEXT", nullable: true),
                    CustomYear = table.Column<string>(type: "TEXT", nullable: true),
                    DirectoryPath = table.Column<string>(type: "TEXT", nullable: false),
                    MediaPoolId = table.Column<Guid>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Ret_RetroCollection", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Ret_RetroTrack",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    MediaPoolId = table.Column<Guid>(type: "TEXT", nullable: true),
                    CollectionId = table.Column<Guid>(type: "TEXT", nullable: true),
                    DateAdded = table.Column<DateTime>(type: "TEXT", nullable: false),
                    CustomName = table.Column<string>(type: "TEXT", nullable: true),
                    Platform = table.Column<int>(type: "INTEGER", nullable: false),
                    Name = table.Column<string>(type: "TEXT", nullable: false),
                    Index = table.Column<int>(type: "INTEGER", nullable: false),
                    Duration = table.Column<TimeSpan>(type: "TEXT", nullable: false),
                    FilePath = table.Column<string>(type: "TEXT", nullable: false),
                    SubsongIndex = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Ret_RetroTrack", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Ret_RetroTrack_Ret_RetroCollection_CollectionId",
                        column: x => x.CollectionId,
                        principalTable: "Ret_RetroCollection",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Ret_RetroTrack_CollectionId",
                table: "Ret_RetroTrack",
                column: "CollectionId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Ret_RetroTrack");

            migrationBuilder.DropTable(
                name: "Ret_RetroCollection");
        }
    }
}
