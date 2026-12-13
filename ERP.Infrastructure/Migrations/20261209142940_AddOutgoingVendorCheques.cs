using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ERP.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddOutgoingVendorCheques : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "OutgoingChequeIssues",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    BranchId = table.Column<int>(type: "int", nullable: false),
                    FiscalYearId = table.Column<int>(type: "int", nullable: false),
                    IssueNumber = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    IssueDate = table.Column<DateTime>(type: "datetime2", nullable: false),
                    VendorId = table.Column<int>(type: "int", nullable: false),
                    VendorAccountId = table.Column<int>(type: "int", nullable: false),
                    NotesPayableAccountId = table.Column<int>(type: "int", nullable: false),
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
                    table.PrimaryKey("PK_OutgoingChequeIssues", x => x.Id);
                    table.ForeignKey(
                        name: "FK_OutgoingChequeIssues_Branches_BranchId",
                        column: x => x.BranchId,
                        principalTable: "Branches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_OutgoingChequeIssues_Currencies_CurrencyId",
                        column: x => x.CurrencyId,
                        principalTable: "Currencies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_OutgoingChequeIssues_FiscalYears_FiscalYearId",
                        column: x => x.FiscalYearId,
                        principalTable: "FiscalYears",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_OutgoingChequeIssues_GLAccounts_NotesPayableAccountId",
                        column: x => x.NotesPayableAccountId,
                        principalTable: "GLAccounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_OutgoingChequeIssues_GLAccounts_VendorAccountId",
                        column: x => x.VendorAccountId,
                        principalTable: "GLAccounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_OutgoingChequeIssues_JournalEntryHeaders_JournalEntryHeaderId",
                        column: x => x.JournalEntryHeaderId,
                        principalTable: "JournalEntryHeaders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_OutgoingChequeIssues_Vendors_VendorId",
                        column: x => x.VendorId,
                        principalTable: "Vendors",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "OutgoingCheques",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    BranchId = table.Column<int>(type: "int", nullable: false),
                    FiscalYearId = table.Column<int>(type: "int", nullable: false),
                    OutgoingChequeIssueId = table.Column<int>(type: "int", nullable: false),
                    VendorId = table.Column<int>(type: "int", nullable: false),
                    VendorAccountId = table.Column<int>(type: "int", nullable: false),
                    NotesPayableAccountId = table.Column<int>(type: "int", nullable: false),
                    ChequeNumber = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    ChequeDate = table.Column<DateTime>(type: "datetime2", nullable: true),
                    DueDate = table.Column<DateTime>(type: "datetime2", nullable: false),
                    BankId = table.Column<int>(type: "int", nullable: true),
                    BankAccountId = table.Column<int>(type: "int", nullable: false),
                    BankName = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: true),
                    PayeeName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    CurrencyId = table.Column<int>(type: "int", nullable: false),
                    ExchangeRate = table.Column<decimal>(type: "decimal(24,8)", nullable: false, defaultValue: 1.000000m),
                    AmountForeign = table.Column<decimal>(type: "decimal(24,8)", nullable: false, defaultValue: 0m),
                    AmountLocal = table.Column<decimal>(type: "decimal(24,8)", nullable: false, defaultValue: 0m),
                    Status = table.Column<byte>(type: "tinyint", nullable: false),
                    ClearedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ClearedBankAccountId = table.Column<int>(type: "int", nullable: true),
                    ClearanceReference = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    ClearanceJournalEntryId = table.Column<int>(type: "int", nullable: true),
                    ReturnedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ReturnReason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    BankFeeAmountForeign = table.Column<decimal>(type: "decimal(24,8)", nullable: false, defaultValue: 0m),
                    BankFeeAmountLocal = table.Column<decimal>(type: "decimal(24,8)", nullable: false, defaultValue: 0m),
                    ReturnJournalEntryId = table.Column<int>(type: "int", nullable: true),
                    CancelledAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CancelledByUserId = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    CancellationReason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    Notes = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    AttachmentPath = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedByUserId = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    UpdatedByUserId = table.Column<string>(type: "nvarchar(max)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OutgoingCheques", x => x.Id);
                    table.ForeignKey(
                        name: "FK_OutgoingCheques_Banks_BankId",
                        column: x => x.BankId,
                        principalTable: "Banks",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_OutgoingCheques_Branches_BranchId",
                        column: x => x.BranchId,
                        principalTable: "Branches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_OutgoingCheques_Currencies_CurrencyId",
                        column: x => x.CurrencyId,
                        principalTable: "Currencies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_OutgoingCheques_FiscalYears_FiscalYearId",
                        column: x => x.FiscalYearId,
                        principalTable: "FiscalYears",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_OutgoingCheques_GLAccounts_BankAccountId",
                        column: x => x.BankAccountId,
                        principalTable: "GLAccounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_OutgoingCheques_GLAccounts_ClearedBankAccountId",
                        column: x => x.ClearedBankAccountId,
                        principalTable: "GLAccounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_OutgoingCheques_GLAccounts_NotesPayableAccountId",
                        column: x => x.NotesPayableAccountId,
                        principalTable: "GLAccounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_OutgoingCheques_GLAccounts_VendorAccountId",
                        column: x => x.VendorAccountId,
                        principalTable: "GLAccounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_OutgoingCheques_JournalEntryHeaders_ClearanceJournalEntryId",
                        column: x => x.ClearanceJournalEntryId,
                        principalTable: "JournalEntryHeaders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_OutgoingCheques_JournalEntryHeaders_ReturnJournalEntryId",
                        column: x => x.ReturnJournalEntryId,
                        principalTable: "JournalEntryHeaders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_OutgoingCheques_OutgoingChequeIssues_OutgoingChequeIssueId",
                        column: x => x.OutgoingChequeIssueId,
                        principalTable: "OutgoingChequeIssues",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_OutgoingCheques_Vendors_VendorId",
                        column: x => x.VendorId,
                        principalTable: "Vendors",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_OutgoingChequeIssues_Branch_Date",
                table: "OutgoingChequeIssues",
                columns: new[] { "BranchId", "IssueDate" });

            migrationBuilder.CreateIndex(
                name: "IX_OutgoingChequeIssues_Branch_FY_Number",
                table: "OutgoingChequeIssues",
                columns: new[] { "BranchId", "FiscalYearId", "IssueNumber" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_OutgoingChequeIssues_CurrencyId",
                table: "OutgoingChequeIssues",
                column: "CurrencyId");

            migrationBuilder.CreateIndex(
                name: "IX_OutgoingChequeIssues_FiscalYearId",
                table: "OutgoingChequeIssues",
                column: "FiscalYearId");

            migrationBuilder.CreateIndex(
                name: "IX_OutgoingChequeIssues_JournalEntryHeaderId",
                table: "OutgoingChequeIssues",
                column: "JournalEntryHeaderId");

            migrationBuilder.CreateIndex(
                name: "IX_OutgoingChequeIssues_NotesPayableAccountId",
                table: "OutgoingChequeIssues",
                column: "NotesPayableAccountId");

            migrationBuilder.CreateIndex(
                name: "IX_OutgoingChequeIssues_VendorAccountId",
                table: "OutgoingChequeIssues",
                column: "VendorAccountId");

            migrationBuilder.CreateIndex(
                name: "IX_OutgoingChequeIssues_VendorId",
                table: "OutgoingChequeIssues",
                column: "VendorId");

            migrationBuilder.CreateIndex(
                name: "IX_OutgoingCheques_BankAccountId",
                table: "OutgoingCheques",
                column: "BankAccountId");

            migrationBuilder.CreateIndex(
                name: "IX_OutgoingCheques_BankId",
                table: "OutgoingCheques",
                column: "BankId");

            migrationBuilder.CreateIndex(
                name: "IX_OutgoingCheques_Branch_ChequeNumber",
                table: "OutgoingCheques",
                columns: new[] { "BranchId", "ChequeNumber" });

            migrationBuilder.CreateIndex(
                name: "IX_OutgoingCheques_Branch_Status_DueDate",
                table: "OutgoingCheques",
                columns: new[] { "BranchId", "Status", "DueDate" });

            migrationBuilder.CreateIndex(
                name: "IX_OutgoingCheques_ClearanceJournalEntryId",
                table: "OutgoingCheques",
                column: "ClearanceJournalEntryId");

            migrationBuilder.CreateIndex(
                name: "IX_OutgoingCheques_ClearedBankAccountId",
                table: "OutgoingCheques",
                column: "ClearedBankAccountId");

            migrationBuilder.CreateIndex(
                name: "IX_OutgoingCheques_CurrencyId",
                table: "OutgoingCheques",
                column: "CurrencyId");

            migrationBuilder.CreateIndex(
                name: "IX_OutgoingCheques_FiscalYearId",
                table: "OutgoingCheques",
                column: "FiscalYearId");

            migrationBuilder.CreateIndex(
                name: "IX_OutgoingCheques_NotesPayableAccountId",
                table: "OutgoingCheques",
                column: "NotesPayableAccountId");

            migrationBuilder.CreateIndex(
                name: "IX_OutgoingCheques_OutgoingChequeIssueId",
                table: "OutgoingCheques",
                column: "OutgoingChequeIssueId");

            migrationBuilder.CreateIndex(
                name: "IX_OutgoingCheques_ReturnJournalEntryId",
                table: "OutgoingCheques",
                column: "ReturnJournalEntryId");

            migrationBuilder.CreateIndex(
                name: "IX_OutgoingCheques_VendorAccountId",
                table: "OutgoingCheques",
                column: "VendorAccountId");

            migrationBuilder.CreateIndex(
                name: "IX_OutgoingCheques_VendorId",
                table: "OutgoingCheques",
                column: "VendorId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "OutgoingCheques");

            migrationBuilder.DropTable(
                name: "OutgoingChequeIssues");
        }
    }
}
