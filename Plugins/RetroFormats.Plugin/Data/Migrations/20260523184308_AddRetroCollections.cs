using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RetroFormats.Plugin.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddRetroCollections : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "CollectionId",
                table: "Ret_RetroTrack",
                type: "TEXT",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "Ret_RetroCollection",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    Name = table.Column<string>(type: "TEXT", nullable: false),
                    DirectoryPath = table.Column<string>(type: "TEXT", nullable: false),
                    MediaPoolId = table.Column<Guid>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Ret_RetroCollection", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Ret_RetroTrack_CollectionId",
                table: "Ret_RetroTrack",
                column: "CollectionId");

            migrationBuilder.AddForeignKey(
                name: "FK_Ret_RetroTrack_Ret_RetroCollection_CollectionId",
                table: "Ret_RetroTrack",
                column: "CollectionId",
                principalTable: "Ret_RetroCollection",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Ret_RetroTrack_Ret_RetroCollection_CollectionId",
                table: "Ret_RetroTrack");

            migrationBuilder.DropTable(
                name: "Ret_RetroCollection");

            migrationBuilder.DropIndex(
                name: "IX_Ret_RetroTrack_CollectionId",
                table: "Ret_RetroTrack");

            migrationBuilder.DropColumn(
                name: "CollectionId",
                table: "Ret_RetroTrack");
        }
    }
}
