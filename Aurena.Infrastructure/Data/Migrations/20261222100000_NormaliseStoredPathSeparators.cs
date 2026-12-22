using Aurena.Core;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Aurena.Infrastructure.Data;

#nullable disable

namespace Aurena.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    [DbContext(typeof(AurenaContext))]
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

            migrationBuilder.Sql(StoredPathSeparators.NormaliseSql("Aud_PlayQueueEntry", "FilePath"));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
        }
    }
}
