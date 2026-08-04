using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Aurena.Workflow.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddWorkflowOrigin : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Deliberately no backfill, unlike AddWorkflowFinishedAt: null here means "unknown origin", which
            // is exactly what an existing row is, and a legitimate value rather than a stranded one — nothing
            // queries by origin, so a null costs a workflow no visibility and no retention.
            migrationBuilder.AddColumn<string>(
                name: "Origin",
                table: "Wf_Workflow",
                type: "TEXT",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Origin",
                table: "Wf_Workflow");
        }
    }
}
