using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Album.Plugin.Data.Migrations
{
    /// <inheritdoc />
    public partial class ResetSortKeys : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Clear so the startup backfill recomputes every key in the normalized AlbumSortKey.For
            // format (article-stripped, lowercased, alphanumeric-only). Data-only; no schema change.
            migrationBuilder.Sql("UPDATE Alb_Album SET SortName = ''");
            migrationBuilder.Sql("UPDATE Alb_Artist SET SortName = ''");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
