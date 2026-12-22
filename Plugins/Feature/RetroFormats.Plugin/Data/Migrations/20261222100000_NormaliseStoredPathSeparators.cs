using Aurena.Core;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using RetroFormats.Plugin.Data.Repository;

#nullable disable

namespace RetroFormats.Plugin.Data.Migrations
{
    /// <inheritdoc />
    [DbContext(typeof(RetroContext))]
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

            migrationBuilder.Sql(StoredPathSeparators.NormaliseSql("Ret_RetroCollection", "DirectoryPath"));
            migrationBuilder.Sql(StoredPathSeparators.NormaliseSql("Ret_RetroTrack", "FilePath"));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
        }
    }
}
