using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Album.Plugin.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddSortKeys : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "SortName",
                table: "Alb_Artist",
                type: "TEXT",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "SortName",
                table: "Alb_Album",
                type: "TEXT",
                nullable: false,
                defaultValue: "");

            migrationBuilder.CreateIndex(
                name: "IX_Alb_Artist_SortName",
                table: "Alb_Artist",
                column: "SortName");

            migrationBuilder.CreateIndex(
                name: "IX_Alb_Album_SortName",
                table: "Alb_Album",
                column: "SortName");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Alb_Artist_SortName",
                table: "Alb_Artist");

            migrationBuilder.DropIndex(
                name: "IX_Alb_Album_SortName",
                table: "Alb_Album");

            migrationBuilder.DropColumn(
                name: "SortName",
                table: "Alb_Artist");

            migrationBuilder.DropColumn(
                name: "SortName",
                table: "Alb_Album");
        }
    }
}
