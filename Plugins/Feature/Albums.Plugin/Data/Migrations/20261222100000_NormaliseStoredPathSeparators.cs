using Aurena.Core;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Albums.Plugin.Data.Repository;

#nullable disable

namespace Albums.Plugin.Data.Migrations
{
    /// <inheritdoc />
    [DbContext(typeof(AlbumContext))]
    [Migration("20261222100000_NormaliseStoredPathSeparators")]
    public partial class NormaliseStoredPathSeparators : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            if (!StoredPathSeparators.AppliesToThisMachine)
            {
                return;
            }

            migrationBuilder.Sql(StoredPathSeparators.NormaliseSql("Alb_Album", "DirectoryPath"));
            migrationBuilder.Sql(StoredPathSeparators.NormaliseSql("Alb_AlbumTrack", "FilePath"));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
        }
    }
}
