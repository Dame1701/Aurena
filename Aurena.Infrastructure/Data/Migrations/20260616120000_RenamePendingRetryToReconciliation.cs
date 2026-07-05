using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Aurena.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class RenamePendingRetryToReconciliation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Rename in place (not drop/create) so any queued entries survive the rename. The table is the
            // generic reconciliation queue; "retry" was the old, mechanism-named identifier.
            migrationBuilder.RenameTable(
                name: "Aur_PendingRetry",
                newName: "Aur_PendingReconciliation");

            migrationBuilder.RenameIndex(
                name: "IX_Aur_PendingRetry_Kind_TargetId",
                table: "Aur_PendingReconciliation",
                newName: "IX_Aur_PendingReconciliation_Kind_TargetId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameIndex(
                name: "IX_Aur_PendingReconciliation_Kind_TargetId",
                table: "Aur_PendingReconciliation",
                newName: "IX_Aur_PendingRetry_Kind_TargetId");

            migrationBuilder.RenameTable(
                name: "Aur_PendingReconciliation",
                newName: "Aur_PendingRetry");
        }
    }
}
