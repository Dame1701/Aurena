using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RetroFormats.Plugin.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddRetroTrackFileSignature : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "FileModifiedTicks",
                table: "Ret_RetroTrack",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<long>(
                name: "FileSizeBytes",
                table: "Ret_RetroTrack",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.CreateIndex(
                name: "IX_Ret_RetroTrack_MediaPoolId_FilePath_SubsongIndex",
                table: "Ret_RetroTrack",
                columns: new[] { "MediaPoolId", "FilePath", "SubsongIndex" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Ret_RetroTrack_MediaPoolId_FilePath_SubsongIndex",
                table: "Ret_RetroTrack");

            migrationBuilder.DropColumn(
                name: "FileModifiedTicks",
                table: "Ret_RetroTrack");

            migrationBuilder.DropColumn(
                name: "FileSizeBytes",
                table: "Ret_RetroTrack");
        }
    }
}
