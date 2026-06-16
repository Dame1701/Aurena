using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AudioTransformation.Plugin.Data.Migrations
{
    /// <inheritdoc />
    public partial class RenameEncodingProfileTablePrefix : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Rename in place (not drop/create) so saved encoding profiles survive. The Rip_ prefix is a
            // leftover from the old Ripper.Plugin name; the assembly is now AudioTransformation.Plugin (Atf_).
            migrationBuilder.RenameTable(
                name: "Rip_EncodingProfile",
                newName: "Atf_EncodingProfile");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameTable(
                name: "Atf_EncodingProfile",
                newName: "Rip_EncodingProfile");
        }
    }
}
