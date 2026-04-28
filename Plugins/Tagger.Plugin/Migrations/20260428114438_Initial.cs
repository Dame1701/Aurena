using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tagger.Plugin.Migrations
{
    /// <inheritdoc />
    public partial class Initial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Tgr_TrackFingerprint",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    TrackId = table.Column<string>(type: "TEXT", nullable: false),
                    Fingerprint = table.Column<string>(type: "TEXT", nullable: false),
                    Duration = table.Column<double>(type: "REAL", nullable: false),
                    MbRecordingId = table.Column<string>(type: "TEXT", nullable: true),
                    Confidence = table.Column<double>(type: "REAL", nullable: true),
                    FingerprintedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    TagsUpdatedAt = table.Column<DateTime>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Tgr_TrackFingerprint", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Tgr_TrackFingerprint_TrackId",
                table: "Tgr_TrackFingerprint",
                column: "TrackId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Tgr_TrackFingerprint");
        }
    }
}
