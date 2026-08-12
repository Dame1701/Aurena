using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Aurena.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddRemotePlayQueue : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Aud_RemotePlayQueue",
                columns: table => new
                {
                    Username = table.Column<string>(type: "TEXT", nullable: false),
                    TrackIds = table.Column<string>(type: "TEXT", nullable: false),
                    CurrentTrackId = table.Column<string>(type: "TEXT", nullable: true),
                    PositionMs = table.Column<long>(type: "INTEGER", nullable: false),
                    ChangedBy = table.Column<string>(type: "TEXT", nullable: false),
                    ChangedUtc = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Aud_RemotePlayQueue", x => x.Username);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Aud_RemotePlayQueue");
        }
    }
}
