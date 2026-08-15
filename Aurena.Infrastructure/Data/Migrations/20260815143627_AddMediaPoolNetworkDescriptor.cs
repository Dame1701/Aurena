using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Aurena.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddMediaPoolNetworkDescriptor : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Host",
                table: "Aud_MediaPool",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ShareOrExport",
                table: "Aud_MediaPool",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Username",
                table: "Aud_MediaPool",
                type: "TEXT",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Host",
                table: "Aud_MediaPool");

            migrationBuilder.DropColumn(
                name: "ShareOrExport",
                table: "Aud_MediaPool");

            migrationBuilder.DropColumn(
                name: "Username",
                table: "Aud_MediaPool");
        }
    }
}
