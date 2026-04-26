using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Album.Plugin.Migrations
{
    /// <inheritdoc />
    public partial class EnforceArtistRelation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("PRAGMA foreign_keys = 0;", suppressTransaction: true);

            migrationBuilder.DropForeignKey(
                name: "FK_Alb_Album_Alb_Artist_ArtistId",
                table: "Alb_Album");

            migrationBuilder.AlterColumn<Guid>(
                name: "ArtistId",
                table: "Alb_Album",
                type: "TEXT",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "TEXT",
                oldNullable: true);

            migrationBuilder.AddForeignKey(
                name: "FK_Alb_Album_Alb_Artist_ArtistId",
                table: "Alb_Album",
                column: "ArtistId",
                principalTable: "Alb_Artist",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.Sql("PRAGMA foreign_keys = 1;", suppressTransaction: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("PRAGMA foreign_keys = 0;", suppressTransaction: true);

            migrationBuilder.DropForeignKey(
                name: "FK_Alb_Album_Alb_Artist_ArtistId",
                table: "Alb_Album");

            migrationBuilder.AlterColumn<Guid>(
                name: "ArtistId",
                table: "Alb_Album",
                type: "TEXT",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "TEXT");

            migrationBuilder.AddForeignKey(
                name: "FK_Alb_Album_Alb_Artist_ArtistId",
                table: "Alb_Album",
                column: "ArtistId",
                principalTable: "Alb_Artist",
                principalColumn: "Id");

            migrationBuilder.Sql("PRAGMA foreign_keys = 1;", suppressTransaction: true);
        }
    }
}
