using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Aurena.Workflow.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddWorkflowFinishedAt : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "FinishedAtUtc",
                table: "Wf_Workflow",
                type: "TEXT",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Wf_Workflow_FinishedAtUtc",
                table: "Wf_Workflow",
                column: "FinishedAtUtc");

            // Backfill workflows that finished before this column existed. Their submission time stands in for
            // a finish time nobody recorded — approximate, but the alternative is worse: a null here makes a
            // record invisible to the history query *and* invisible to retention, so it would sit in the table
            // forever with no way to see or delete it.
            migrationBuilder.Sql(
                """
                UPDATE Wf_Workflow
                   SET FinishedAtUtc = CreatedAtUtc
                 WHERE FinishedAtUtc IS NULL
                   AND State IN ('Completed', 'Cancelled', 'Faulted');
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Wf_Workflow_FinishedAtUtc",
                table: "Wf_Workflow");

            migrationBuilder.DropColumn(
                name: "FinishedAtUtc",
                table: "Wf_Workflow");
        }
    }
}
