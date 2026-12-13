using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ERP.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class SeparateIncomingChequesFromReceipts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Cheques_VoucherLineId",
                table: "Cheques");

            migrationBuilder.AlterColumn<int>(
                name: "VoucherLineId",
                table: "Cheques",
                type: "int",
                nullable: true,
                oldClrType: typeof(int),
                oldType: "int");

            migrationBuilder.AlterColumn<int>(
                name: "VoucherHeaderId",
                table: "Cheques",
                type: "int",
                nullable: true,
                oldClrType: typeof(int),
                oldType: "int");

            migrationBuilder.AddColumn<string>(
                name: "AttachmentPath",
                table: "Cheques",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "BankBranchName",
                table: "Cheques",
                type: "nvarchar(150)",
                maxLength: 150,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "IncomingChequeReceiptId",
                table: "Cheques",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "AttachmentPath",
                table: "ChequeReturns",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "BankFeeAccountId",
                table: "ChequeReturns",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "BankFeeAmountForeign",
                table: "ChequeReturns",
                type: "decimal(24,8)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "BankFeeAmountLocal",
                table: "ChequeReturns",
                type: "decimal(24,8)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "AttachmentPath",
                table: "ChequeDeposits",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DepositSlipNumber",
                table: "ChequeDeposits",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "BankReferenceNumber",
                table: "ChequeCollections",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "IncomingChequeReceipts",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    BranchId = table.Column<int>(type: "int", nullable: false),
                    FiscalYearId = table.Column<int>(type: "int", nullable: false),
                    ReceiptNumber = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    ReceiptDate = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CustomerId = table.Column<int>(type: "int", nullable: false),
                    CustomerAccountId = table.Column<int>(type: "int", nullable: false),
                    ReceivedAccountId = table.Column<int>(type: "int", nullable: false),
                    CurrencyId = table.Column<int>(type: "int", nullable: false),
                    ExchangeRate = table.Column<decimal>(type: "decimal(24,8)", nullable: false, defaultValue: 1.000000m),
                    TotalAmountForeign = table.Column<decimal>(type: "decimal(24,8)", nullable: false, defaultValue: 0m),
                    TotalAmountLocal = table.Column<decimal>(type: "decimal(24,8)", nullable: false, defaultValue: 0m),
                    Notes = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    AttachmentPath = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    JournalEntryHeaderId = table.Column<int>(type: "int", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedByUserId = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    UpdatedByUserId = table.Column<string>(type: "nvarchar(max)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_IncomingChequeReceipts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_IncomingChequeReceipts_Branches_BranchId",
                        column: x => x.BranchId,
                        principalTable: "Branches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_IncomingChequeReceipts_Currencies_CurrencyId",
                        column: x => x.CurrencyId,
                        principalTable: "Currencies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_IncomingChequeReceipts_Customers_CustomerId",
                        column: x => x.CustomerId,
                        principalTable: "Customers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_IncomingChequeReceipts_FiscalYears_FiscalYearId",
                        column: x => x.FiscalYearId,
                        principalTable: "FiscalYears",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_IncomingChequeReceipts_GLAccounts_CustomerAccountId",
                        column: x => x.CustomerAccountId,
                        principalTable: "GLAccounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_IncomingChequeReceipts_GLAccounts_ReceivedAccountId",
                        column: x => x.ReceivedAccountId,
                        principalTable: "GLAccounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_IncomingChequeReceipts_JournalEntryHeaders_JournalEntryHeaderId",
                        column: x => x.JournalEntryHeaderId,
                        principalTable: "JournalEntryHeaders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Cheques_IncomingChequeReceiptId",
                table: "Cheques",
                column: "IncomingChequeReceiptId");

            migrationBuilder.CreateIndex(
                name: "IX_Cheques_VoucherLineId",
                table: "Cheques",
                column: "VoucherLineId",
                unique: true,
                filter: "[VoucherLineId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_ChequeReturns_BankFeeAccountId",
                table: "ChequeReturns",
                column: "BankFeeAccountId");

            migrationBuilder.CreateIndex(
                name: "IX_IncomingChequeReceipts_Branch_Date",
                table: "IncomingChequeReceipts",
                columns: new[] { "BranchId", "ReceiptDate" });

            migrationBuilder.CreateIndex(
                name: "IX_IncomingChequeReceipts_Branch_FY_Number",
                table: "IncomingChequeReceipts",
                columns: new[] { "BranchId", "FiscalYearId", "ReceiptNumber" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_IncomingChequeReceipts_CurrencyId",
                table: "IncomingChequeReceipts",
                column: "CurrencyId");

            migrationBuilder.CreateIndex(
                name: "IX_IncomingChequeReceipts_CustomerAccountId",
                table: "IncomingChequeReceipts",
                column: "CustomerAccountId");

            migrationBuilder.CreateIndex(
                name: "IX_IncomingChequeReceipts_CustomerId",
                table: "IncomingChequeReceipts",
                column: "CustomerId");

            migrationBuilder.CreateIndex(
                name: "IX_IncomingChequeReceipts_FiscalYearId",
                table: "IncomingChequeReceipts",
                column: "FiscalYearId");

            migrationBuilder.CreateIndex(
                name: "IX_IncomingChequeReceipts_JournalEntryHeaderId",
                table: "IncomingChequeReceipts",
                column: "JournalEntryHeaderId");

            migrationBuilder.CreateIndex(
                name: "IX_IncomingChequeReceipts_ReceivedAccountId",
                table: "IncomingChequeReceipts",
                column: "ReceivedAccountId");

            migrationBuilder.AddForeignKey(
                name: "FK_ChequeReturns_GLAccounts_BankFeeAccountId",
                table: "ChequeReturns",
                column: "BankFeeAccountId",
                principalTable: "GLAccounts",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Cheques_IncomingChequeReceipts_IncomingChequeReceiptId",
                table: "Cheques",
                column: "IncomingChequeReceiptId",
                principalTable: "IncomingChequeReceipts",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_ChequeReturns_GLAccounts_BankFeeAccountId",
                table: "ChequeReturns");

            migrationBuilder.DropForeignKey(
                name: "FK_Cheques_IncomingChequeReceipts_IncomingChequeReceiptId",
                table: "Cheques");

            migrationBuilder.DropTable(
                name: "IncomingChequeReceipts");

            migrationBuilder.DropIndex(
                name: "IX_Cheques_IncomingChequeReceiptId",
                table: "Cheques");

            migrationBuilder.DropIndex(
                name: "IX_Cheques_VoucherLineId",
                table: "Cheques");

            migrationBuilder.DropIndex(
                name: "IX_ChequeReturns_BankFeeAccountId",
                table: "ChequeReturns");

            migrationBuilder.DropColumn(
                name: "AttachmentPath",
                table: "Cheques");

            migrationBuilder.DropColumn(
                name: "BankBranchName",
                table: "Cheques");

            migrationBuilder.DropColumn(
                name: "IncomingChequeReceiptId",
                table: "Cheques");

            migrationBuilder.DropColumn(
                name: "AttachmentPath",
                table: "ChequeReturns");

            migrationBuilder.DropColumn(
                name: "BankFeeAccountId",
                table: "ChequeReturns");

            migrationBuilder.DropColumn(
                name: "BankFeeAmountForeign",
                table: "ChequeReturns");

            migrationBuilder.DropColumn(
                name: "BankFeeAmountLocal",
                table: "ChequeReturns");

            migrationBuilder.DropColumn(
                name: "AttachmentPath",
                table: "ChequeDeposits");

            migrationBuilder.DropColumn(
                name: "DepositSlipNumber",
                table: "ChequeDeposits");

            migrationBuilder.DropColumn(
                name: "BankReferenceNumber",
                table: "ChequeCollections");

            migrationBuilder.AlterColumn<int>(
                name: "VoucherLineId",
                table: "Cheques",
                type: "int",
                nullable: false,
                defaultValue: 0,
                oldClrType: typeof(int),
                oldType: "int",
                oldNullable: true);

            migrationBuilder.AlterColumn<int>(
                name: "VoucherHeaderId",
                table: "Cheques",
                type: "int",
                nullable: false,
                defaultValue: 0,
                oldClrType: typeof(int),
                oldType: "int",
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Cheques_VoucherLineId",
                table: "Cheques",
                column: "VoucherLineId",
                unique: true);
        }
    }
}
