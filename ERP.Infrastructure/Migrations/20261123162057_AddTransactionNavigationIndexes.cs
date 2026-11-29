using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ERP.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddTransactionNavigationIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_VoucherHeaders_Nav",
                table: "VoucherHeaders",
                columns: new[] { "BranchId", "FiscalYearId", "VoucherType", "VoucherDate", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_DocumentHeaders_Nav",
                table: "DocumentHeaders",
                columns: new[] { "BranchId", "FiscalYearId", "TransactionTypeId", "DocumentDate", "Id" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_VoucherHeaders_Nav",
                table: "VoucherHeaders");

            migrationBuilder.DropIndex(
                name: "IX_DocumentHeaders_Nav",
                table: "DocumentHeaders");
        }
    }
}
