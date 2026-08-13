using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Aurena.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddTrackFavourite : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Aud_TrackFavourite",
                columns: table => new
                {
                    SourceId = table.Column<Guid>(type: "TEXT", nullable: false),
                    TrackId = table.Column<Guid>(type: "TEXT", nullable: false),
                    AddedUtc = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Aud_TrackFavourite", x => new { x.SourceId, x.TrackId });
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Aud_TrackFavourite");
        }
    }
}
