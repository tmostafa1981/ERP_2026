using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ERP.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddChequeLifecycleModule : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ChequeDeposits",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    BranchId = table.Column<int>(type: "int", nullable: false),
                    FiscalYearId = table.Column<int>(type: "int", nullable: false),
                    DepositNumber = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    DepositDate = table.Column<DateTime>(type: "datetime2", nullable: false),
                    BankId = table.Column<int>(type: "int", nullable: true),
                    BankAccountId = table.Column<int>(type: "int", nullable: false),
                    UnderCollectionAccountId = table.Column<int>(type: "int", nullable: true),
                    TotalAmountForeign = table.Column<decimal>(type: "decimal(24,8)", nullable: false, defaultValue: 0m),
                    TotalAmountLocal = table.Column<decimal>(type: "decimal(24,8)", nullable: false, defaultValue: 0m),
                    Notes = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    JournalEntryHeaderId = table.Column<int>(type: "int", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedByUserId = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ChequeDeposits", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ChequeDeposits_Banks_BankId",
                        column: x => x.BankId,
                        principalTable: "Banks",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ChequeDeposits_Branches_BranchId",
                        column: x => x.BranchId,
                        principalTable: "Branches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ChequeDeposits_FiscalYears_FiscalYearId",
                        column: x => x.FiscalYearId,
                        principalTable: "FiscalYears",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ChequeDeposits_GLAccounts_BankAccountId",
                        column: x => x.BankAccountId,
                        principalTable: "GLAccounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ChequeDeposits_GLAccounts_UnderCollectionAccountId",
                        column: x => x.UnderCollectionAccountId,
                        principalTable: "GLAccounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ChequeDeposits_JournalEntryHeaders_JournalEntryHeaderId",
                        column: x => x.JournalEntryHeaderId,
                        principalTable: "JournalEntryHeaders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Cheques",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    BranchId = table.Column<int>(type: "int", nullable: false),
                    FiscalYearId = table.Column<int>(type: "int", nullable: false),
                    VoucherHeaderId = table.Column<int>(type: "int", nullable: false),
                    VoucherLineId = table.Column<int>(type: "int", nullable: false),
                    CustomerId = table.Column<int>(type: "int", nullable: true),
                    CustomerAccountId = table.Column<int>(type: "int", nullable: false),
                    ReceivedAccountId = table.Column<int>(type: "int", nullable: false),
                    ChequeNumber = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    ChequeDate = table.Column<DateTime>(type: "datetime2", nullable: true),
                    DueDate = table.Column<DateTime>(type: "datetime2", nullable: false),
                    BankId = table.Column<int>(type: "int", nullable: true),
                    BankName = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: true),
                    DrawerName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    CurrencyId = table.Column<int>(type: "int", nullable: false),
                    ExchangeRate = table.Column<decimal>(type: "decimal(24,8)", nullable: false, defaultValue: 1.000000m),
                    OriginalAmountForeign = table.Column<decimal>(type: "decimal(24,8)", nullable: false, defaultValue: 0m),
                    OriginalAmountLocal = table.Column<decimal>(type: "decimal(24,8)", nullable: false, defaultValue: 0m),
                    CollectedAmountForeign = table.Column<decimal>(type: "decimal(24,8)", nullable: false, defaultValue: 0m),
                    CollectedAmountLocal = table.Column<decimal>(type: "decimal(24,8)", nullable: false, defaultValue: 0m),
                    ReturnedAmountForeign = table.Column<decimal>(type: "decimal(24,8)", nullable: false, defaultValue: 0m),
                    ReturnedAmountLocal = table.Column<decimal>(type: "decimal(24,8)", nullable: false, defaultValue: 0m),
                    RemainingAmountForeign = table.Column<decimal>(type: "decimal(24,8)", nullable: false, defaultValue: 0m),
                    RemainingAmountLocal = table.Column<decimal>(type: "decimal(24,8)", nullable: false, defaultValue: 0m),
                    Status = table.Column<byte>(type: "tinyint", nullable: false),
                    CurrentDepositId = table.Column<int>(type: "int", nullable: true),
                    DepositBankId = table.Column<int>(type: "int", nullable: true),
                    DepositBankAccountId = table.Column<int>(type: "int", nullable: true),
                    DepositedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CancelledAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CancelledByUserId = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    CancellationReason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    Notes = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedByUserId = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    UpdatedByUserId = table.Column<string>(type: "nvarchar(max)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Cheques", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Cheques_Banks_BankId",
                        column: x => x.BankId,
                        principalTable: "Banks",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Cheques_Banks_DepositBankId",
                        column: x => x.DepositBankId,
                        principalTable: "Banks",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Cheques_Branches_BranchId",
                        column: x => x.BranchId,
                        principalTable: "Branches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Cheques_ChequeDeposits_CurrentDepositId",
                        column: x => x.CurrentDepositId,
                        principalTable: "ChequeDeposits",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Cheques_Currencies_CurrencyId",
                        column: x => x.CurrencyId,
                        principalTable: "Currencies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Cheques_Customers_CustomerId",
                        column: x => x.CustomerId,
                        principalTable: "Customers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Cheques_FiscalYears_FiscalYearId",
                        column: x => x.FiscalYearId,
                        principalTable: "FiscalYears",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Cheques_GLAccounts_CustomerAccountId",
                        column: x => x.CustomerAccountId,
                        principalTable: "GLAccounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Cheques_GLAccounts_DepositBankAccountId",
                        column: x => x.DepositBankAccountId,
                        principalTable: "GLAccounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Cheques_GLAccounts_ReceivedAccountId",
                        column: x => x.ReceivedAccountId,
                        principalTable: "GLAccounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Cheques_VoucherHeaders_VoucherHeaderId",
                        column: x => x.VoucherHeaderId,
                        principalTable: "VoucherHeaders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Cheques_VoucherLines_VoucherLineId",
                        column: x => x.VoucherLineId,
                        principalTable: "VoucherLines",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ChequeCollections",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    BranchId = table.Column<int>(type: "int", nullable: false),
                    FiscalYearId = table.Column<int>(type: "int", nullable: false),
                    CollectionNumber = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    CollectionDate = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ChequeId = table.Column<int>(type: "int", nullable: false),
                    CollectionMethod = table.Column<byte>(type: "tinyint", nullable: false),
                    TargetAccountId = table.Column<int>(type: "int", nullable: false),
                    SourceAccountId = table.Column<int>(type: "int", nullable: false),
                    CurrencyId = table.Column<int>(type: "int", nullable: false),
                    ExchangeRate = table.Column<decimal>(type: "decimal(24,8)", nullable: false, defaultValue: 1.000000m),
                    AmountForeign = table.Column<decimal>(type: "decimal(24,8)", nullable: false, defaultValue: 0m),
                    AmountLocal = table.Column<decimal>(type: "decimal(24,8)", nullable: false, defaultValue: 0m),
                    ReturnedAmountForeign = table.Column<decimal>(type: "decimal(24,8)", nullable: false, defaultValue: 0m),
                    ReturnedAmountLocal = table.Column<decimal>(type: "decimal(24,8)", nullable: false, defaultValue: 0m),
                    Notes = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    JournalEntryHeaderId = table.Column<int>(type: "int", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedByUserId = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ChequeCollections", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ChequeCollections_Branches_BranchId",
                        column: x => x.BranchId,
                        principalTable: "Branches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ChequeCollections_Cheques_ChequeId",
                        column: x => x.ChequeId,
                        principalTable: "Cheques",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ChequeCollections_Currencies_CurrencyId",
                        column: x => x.CurrencyId,
                        principalTable: "Currencies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ChequeCollections_FiscalYears_FiscalYearId",
                        column: x => x.FiscalYearId,
                        principalTable: "FiscalYears",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ChequeCollections_GLAccounts_SourceAccountId",
                        column: x => x.SourceAccountId,
                        principalTable: "GLAccounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ChequeCollections_GLAccounts_TargetAccountId",
                        column: x => x.TargetAccountId,
                        principalTable: "GLAccounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ChequeCollections_JournalEntryHeaders_JournalEntryHeaderId",
                        column: x => x.JournalEntryHeaderId,
                        principalTable: "JournalEntryHeaders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ChequeDepositLines",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ChequeDepositId = table.Column<int>(type: "int", nullable: false),
                    ChequeId = table.Column<int>(type: "int", nullable: false),
                    AmountForeign = table.Column<decimal>(type: "decimal(24,8)", nullable: false, defaultValue: 0m),
                    AmountLocal = table.Column<decimal>(type: "decimal(24,8)", nullable: false, defaultValue: 0m),
                    Notes = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ChequeDepositLines", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ChequeDepositLines_ChequeDeposits_ChequeDepositId",
                        column: x => x.ChequeDepositId,
                        principalTable: "ChequeDeposits",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ChequeDepositLines_Cheques_ChequeId",
                        column: x => x.ChequeId,
                        principalTable: "Cheques",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ChequeHistories",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ChequeId = table.Column<int>(type: "int", nullable: false),
                    BranchId = table.Column<int>(type: "int", nullable: false),
                    OperationDate = table.Column<DateTime>(type: "datetime2", nullable: false),
                    OperationType = table.Column<byte>(type: "tinyint", nullable: false),
                    OldStatus = table.Column<byte>(type: "tinyint", nullable: false),
                    NewStatus = table.Column<byte>(type: "tinyint", nullable: false),
                    AmountForeign = table.Column<decimal>(type: "decimal(24,8)", nullable: false, defaultValue: 0m),
                    AmountLocal = table.Column<decimal>(type: "decimal(24,8)", nullable: false, defaultValue: 0m),
                    ReferenceType = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    ReferenceId = table.Column<int>(type: "int", nullable: true),
                    ReferenceNumber = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    JournalEntryHeaderId = table.Column<int>(type: "int", nullable: true),
                    AccountId = table.Column<int>(type: "int", nullable: true),
                    Notes = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedByUserId = table.Column<string>(type: "nvarchar(max)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ChequeHistories", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ChequeHistories_Cheques_ChequeId",
                        column: x => x.ChequeId,
                        principalTable: "Cheques",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ChequeHistories_GLAccounts_AccountId",
                        column: x => x.AccountId,
                        principalTable: "GLAccounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ChequeHistories_JournalEntryHeaders_JournalEntryHeaderId",
                        column: x => x.JournalEntryHeaderId,
                        principalTable: "JournalEntryHeaders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ChequeReturns",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    BranchId = table.Column<int>(type: "int", nullable: false),
                    FiscalYearId = table.Column<int>(type: "int", nullable: false),
                    ReturnNumber = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    ReturnDate = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ChequeId = table.Column<int>(type: "int", nullable: false),
                    ChequeCollectionId = table.Column<int>(type: "int", nullable: true),
                    BankId = table.Column<int>(type: "int", nullable: true),
                    ReturnReason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    CurrencyId = table.Column<int>(type: "int", nullable: false),
                    ExchangeRate = table.Column<decimal>(type: "decimal(24,8)", nullable: false, defaultValue: 1.000000m),
                    AmountForeign = table.Column<decimal>(type: "decimal(24,8)", nullable: false, defaultValue: 0m),
                    AmountLocal = table.Column<decimal>(type: "decimal(24,8)", nullable: false, defaultValue: 0m),
                    ReopenChequeBalance = table.Column<bool>(type: "bit", nullable: false),
                    Notes = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    JournalEntryHeaderId = table.Column<int>(type: "int", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedByUserId = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ChequeReturns", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ChequeReturns_Banks_BankId",
                        column: x => x.BankId,
                        principalTable: "Banks",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ChequeReturns_Branches_BranchId",
                        column: x => x.BranchId,
                        principalTable: "Branches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ChequeReturns_ChequeCollections_ChequeCollectionId",
                        column: x => x.ChequeCollectionId,
                        principalTable: "ChequeCollections",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ChequeReturns_Cheques_ChequeId",
                        column: x => x.ChequeId,
                        principalTable: "Cheques",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ChequeReturns_Currencies_CurrencyId",
                        column: x => x.CurrencyId,
                        principalTable: "Currencies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ChequeReturns_FiscalYears_FiscalYearId",
                        column: x => x.FiscalYearId,
                        principalTable: "FiscalYears",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ChequeReturns_JournalEntryHeaders_JournalEntryHeaderId",
                        column: x => x.JournalEntryHeaderId,
                        principalTable: "JournalEntryHeaders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ChequeCollections_Branch_FY_Number",
                table: "ChequeCollections",
                columns: new[] { "BranchId", "FiscalYearId", "CollectionNumber" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ChequeCollections_Cheque_Date",
                table: "ChequeCollections",
                columns: new[] { "ChequeId", "CollectionDate" });

            migrationBuilder.CreateIndex(
                name: "IX_ChequeCollections_CurrencyId",
                table: "ChequeCollections",
                column: "CurrencyId");

            migrationBuilder.CreateIndex(
                name: "IX_ChequeCollections_FiscalYearId",
                table: "ChequeCollections",
                column: "FiscalYearId");

            migrationBuilder.CreateIndex(
                name: "IX_ChequeCollections_JournalEntryHeaderId",
                table: "ChequeCollections",
                column: "JournalEntryHeaderId");

            migrationBuilder.CreateIndex(
                name: "IX_ChequeCollections_SourceAccountId",
                table: "ChequeCollections",
                column: "SourceAccountId");

            migrationBuilder.CreateIndex(
                name: "IX_ChequeCollections_TargetAccountId",
                table: "ChequeCollections",
                column: "TargetAccountId");

            migrationBuilder.CreateIndex(
                name: "IX_ChequeDepositLines_ChequeId",
                table: "ChequeDepositLines",
                column: "ChequeId");

            migrationBuilder.CreateIndex(
                name: "IX_ChequeDepositLines_Deposit_Cheque",
                table: "ChequeDepositLines",
                columns: new[] { "ChequeDepositId", "ChequeId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ChequeDeposits_BankAccountId",
                table: "ChequeDeposits",
                column: "BankAccountId");

            migrationBuilder.CreateIndex(
                name: "IX_ChequeDeposits_BankId",
                table: "ChequeDeposits",
                column: "BankId");

            migrationBuilder.CreateIndex(
                name: "IX_ChequeDeposits_Branch_Date",
                table: "ChequeDeposits",
                columns: new[] { "BranchId", "DepositDate" });

            migrationBuilder.CreateIndex(
                name: "IX_ChequeDeposits_Branch_FY_Number",
                table: "ChequeDeposits",
                columns: new[] { "BranchId", "FiscalYearId", "DepositNumber" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ChequeDeposits_FiscalYearId",
                table: "ChequeDeposits",
                column: "FiscalYearId");

            migrationBuilder.CreateIndex(
                name: "IX_ChequeDeposits_JournalEntryHeaderId",
                table: "ChequeDeposits",
                column: "JournalEntryHeaderId");

            migrationBuilder.CreateIndex(
                name: "IX_ChequeDeposits_UnderCollectionAccountId",
                table: "ChequeDeposits",
                column: "UnderCollectionAccountId");

            migrationBuilder.CreateIndex(
                name: "IX_ChequeHistories_AccountId",
                table: "ChequeHistories",
                column: "AccountId");

            migrationBuilder.CreateIndex(
                name: "IX_ChequeHistories_Cheque_Date",
                table: "ChequeHistories",
                columns: new[] { "ChequeId", "OperationDate" });

            migrationBuilder.CreateIndex(
                name: "IX_ChequeHistories_JournalEntryHeaderId",
                table: "ChequeHistories",
                column: "JournalEntryHeaderId");

            migrationBuilder.CreateIndex(
                name: "IX_ChequeReturns_BankId",
                table: "ChequeReturns",
                column: "BankId");

            migrationBuilder.CreateIndex(
                name: "IX_ChequeReturns_Branch_FY_Number",
                table: "ChequeReturns",
                columns: new[] { "BranchId", "FiscalYearId", "ReturnNumber" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ChequeReturns_Cheque_Date",
                table: "ChequeReturns",
                columns: new[] { "ChequeId", "ReturnDate" });

            migrationBuilder.CreateIndex(
                name: "IX_ChequeReturns_ChequeCollectionId",
                table: "ChequeReturns",
                column: "ChequeCollectionId");

            migrationBuilder.CreateIndex(
                name: "IX_ChequeReturns_CurrencyId",
                table: "ChequeReturns",
                column: "CurrencyId");

            migrationBuilder.CreateIndex(
                name: "IX_ChequeReturns_FiscalYearId",
                table: "ChequeReturns",
                column: "FiscalYearId");

            migrationBuilder.CreateIndex(
                name: "IX_ChequeReturns_JournalEntryHeaderId",
                table: "ChequeReturns",
                column: "JournalEntryHeaderId");

            migrationBuilder.CreateIndex(
                name: "IX_Cheques_BankId",
                table: "Cheques",
                column: "BankId");

            migrationBuilder.CreateIndex(
                name: "IX_Cheques_Branch_ChequeNumber",
                table: "Cheques",
                columns: new[] { "BranchId", "ChequeNumber" });

            migrationBuilder.CreateIndex(
                name: "IX_Cheques_Branch_Status_DueDate",
                table: "Cheques",
                columns: new[] { "BranchId", "Status", "DueDate" });

            migrationBuilder.CreateIndex(
                name: "IX_Cheques_ChequeDate",
                table: "Cheques",
                column: "ChequeDate");

            migrationBuilder.CreateIndex(
                name: "IX_Cheques_CurrencyId",
                table: "Cheques",
                column: "CurrencyId");

            migrationBuilder.CreateIndex(
                name: "IX_Cheques_CurrentDepositId",
                table: "Cheques",
                column: "CurrentDepositId");

            migrationBuilder.CreateIndex(
                name: "IX_Cheques_CustomerAccountId",
                table: "Cheques",
                column: "CustomerAccountId");

            migrationBuilder.CreateIndex(
                name: "IX_Cheques_CustomerId",
                table: "Cheques",
                column: "CustomerId");

            migrationBuilder.CreateIndex(
                name: "IX_Cheques_DepositBankAccountId",
                table: "Cheques",
                column: "DepositBankAccountId");

            migrationBuilder.CreateIndex(
                name: "IX_Cheques_DepositBankId",
                table: "Cheques",
                column: "DepositBankId");

            migrationBuilder.CreateIndex(
                name: "IX_Cheques_FiscalYearId",
                table: "Cheques",
                column: "FiscalYearId");

            migrationBuilder.CreateIndex(
                name: "IX_Cheques_ReceivedAccountId",
                table: "Cheques",
                column: "ReceivedAccountId");

            migrationBuilder.CreateIndex(
                name: "IX_Cheques_VoucherHeaderId",
                table: "Cheques",
                column: "VoucherHeaderId");

            migrationBuilder.CreateIndex(
                name: "IX_Cheques_VoucherLineId",
                table: "Cheques",
                column: "VoucherLineId",
                unique: true);

            // Safe backfill of existing Receipt Voucher cheque lines into Cheques & ChequeHistories
            migrationBuilder.Sql(@"
INSERT INTO Cheques (
    BranchId, FiscalYearId, VoucherHeaderId, VoucherLineId,
    CustomerId, CustomerAccountId, ReceivedAccountId,
    ChequeNumber, ChequeDate, DueDate, BankId, BankName, DrawerName,
    CurrencyId, ExchangeRate,
    OriginalAmountForeign, OriginalAmountLocal,
    CollectedAmountForeign, CollectedAmountLocal,
    ReturnedAmountForeign, ReturnedAmountLocal,
    RemainingAmountForeign, RemainingAmountLocal,
    Status, Notes, CreatedAt, CreatedByUserId
)
SELECT
    vh.BranchId, vh.FiscalYearId, vh.Id, vl.Id,
    CASE WHEN vl.LineType = 1 THEN vl.SubLedgerId ELSE NULL END,
    vl.AccountId, vh.CashBankAccountId,
    ISNULL(vl.ChequeNumber, ''), vl.ChequeDate, ISNULL(vl.DueDate, vh.VoucherDate), vl.BankId, vl.BankName, vl.DrawerName,
    vh.CurrencyId, vh.ExchangeRate,
    vl.AmountForeign, vl.AmountLocal,
    CASE WHEN vl.ChequeStatus = 2 THEN vl.AmountForeign ELSE 0 END,
    CASE WHEN vl.ChequeStatus = 2 THEN vl.AmountLocal ELSE 0 END,
    0, 0,
    CASE WHEN vl.ChequeStatus IN (2, 3, 4) THEN 0 ELSE vl.AmountForeign END,
    CASE WHEN vl.ChequeStatus IN (2, 3, 4) THEN 0 ELSE vl.AmountLocal END,
    CASE
        WHEN vh.Status = 3 OR vl.ChequeStatus = 4 THEN 7 -- Cancelled
        WHEN vl.ChequeStatus = 2 THEN 5 -- FullyCollected
        WHEN vl.ChequeStatus = 3 THEN 6 -- Returned
        WHEN vh.Status = 2 THEN 2 -- InPortfolio
        ELSE 1 -- Received
    END,
    ISNULL(vl.Notes, vl.Description),
    vl.CreatedAt,
    vh.CreatedByUserId
FROM VoucherLines vl
INNER JOIN VoucherHeaders vh ON vh.Id = vl.VoucherHeaderId
WHERE vh.VoucherType = 1 AND vl.PaymentMethod = 2
  AND NOT EXISTS (SELECT 1 FROM Cheques c WHERE c.VoucherLineId = vl.Id);

INSERT INTO ChequeHistories (
    ChequeId, BranchId, OperationDate, OperationType,
    OldStatus, NewStatus, AmountForeign, AmountLocal,
    ReferenceType, ReferenceId, ReferenceNumber,
    JournalEntryHeaderId, AccountId, Notes, CreatedAt, CreatedByUserId
)
SELECT
    c.Id, c.BranchId, vh.VoucherDate, 2,
    1, c.Status, c.OriginalAmountForeign, c.OriginalAmountLocal,
    'ReceiptVoucher', vh.Id, vh.VoucherNumber,
    vh.JournalEntryHeaderId, c.ReceivedAccountId,
    N'ترحيل آلي لبيانات الشيك من سند القبض', GETUTCDATE(), c.CreatedByUserId
FROM Cheques c
INNER JOIN VoucherHeaders vh ON vh.Id = c.VoucherHeaderId
WHERE NOT EXISTS (SELECT 1 FROM ChequeHistories h WHERE h.ChequeId = c.Id);

UPDATE vl
SET vl.ChequeStatus = c.Status
FROM VoucherLines vl
INNER JOIN Cheques c ON c.VoucherLineId = vl.Id;
");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ChequeDepositLines");

            migrationBuilder.DropTable(
                name: "ChequeHistories");

            migrationBuilder.DropTable(
                name: "ChequeReturns");

            migrationBuilder.DropTable(
                name: "ChequeCollections");

            migrationBuilder.DropTable(
                name: "Cheques");

            migrationBuilder.DropTable(
                name: "ChequeDeposits");
        }
    }
}
