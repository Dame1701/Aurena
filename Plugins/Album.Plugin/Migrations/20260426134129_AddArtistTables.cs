using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Album.Plugin.Migrations
{
    /// <inheritdoc />
    public partial class AddArtistTables : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("PRAGMA foreign_keys = 0;", suppressTransaction: true);

            migrationBuilder.CreateTable(
                name: "Alb_Artist",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    Name = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Alb_Artist", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Alb_Artist_Name",
                table: "Alb_Artist",
                column: "Name",
                unique: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ArtistId",
                table: "Alb_Album",
                type: "TEXT",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Alb_Album_ArtistId",
                table: "Alb_Album",
                column: "ArtistId");

            migrationBuilder.AddForeignKey(
                name: "FK_Alb_Album_Alb_Artist_ArtistId",
                table: "Alb_Album",
                column: "ArtistId",
                principalTable: "Alb_Artist",
                principalColumn: "Id");

            migrationBuilder.Sql(@"
                INSERT INTO ""Alb_Artist"" (""Id"", ""Name"")
                SELECT lower(hex(randomblob(4)) || '-' || hex(randomblob(2)) || '-4' ||
                       substr(hex(randomblob(2)),2) || '-' ||
                       substr('89ab', abs(random()) % 4 + 1, 1) ||
                       substr(hex(randomblob(2)),2) || '-' || hex(randomblob(6))), ""Artist""
                FROM (SELECT DISTINCT ""Artist"" FROM ""Alb_Album"" WHERE ""Artist"" IS NOT NULL AND ""Artist"" != '');

                UPDATE ""Alb_Album"" SET ""ArtistId"" = (
                    SELECT ""Id"" FROM ""Alb_Artist"" WHERE ""Name"" = ""Alb_Album"".""Artist""
                );
            ");

            migrationBuilder.DropColumn(
                name: "Artist",
                table: "Alb_Album");

            migrationBuilder.Sql("PRAGMA foreign_keys = 1;", suppressTransaction: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("PRAGMA foreign_keys = 0;", suppressTransaction: true);

            migrationBuilder.DropForeignKey(
                name: "FK_Alb_Album_Alb_Artist_ArtistId",
                table: "Alb_Album");

            migrationBuilder.DropTable(
                name: "Alb_Artist");

            migrationBuilder.DropIndex(
                name: "IX_Alb_Album_ArtistId",
                table: "Alb_Album");

            migrationBuilder.DropColumn(
                name: "ArtistId",
                table: "Alb_Album");

            migrationBuilder.AddColumn<string>(
                name: "Artist",
                table: "Alb_Album",
                type: "TEXT",
                nullable: false,
                defaultValue: "");

            migrationBuilder.Sql("PRAGMA foreign_keys = 1;", suppressTransaction: true);
        }
    }
}
