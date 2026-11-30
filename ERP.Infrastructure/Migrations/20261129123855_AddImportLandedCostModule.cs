using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ERP.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddImportLandedCostModule : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "Volume",
                table: "Items",
                type: "decimal(24,8)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "Weight",
                table: "Items",
                type: "decimal(24,8)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "BaseTotalCost",
                table: "DocumentLines",
                type: "decimal(24,8)",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "BaseUnitCost",
                table: "DocumentLines",
                type: "decimal(24,8)",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "CostRevision",
                table: "DocumentLines",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<decimal>(
                name: "LandedCostAllocated",
                table: "DocumentLines",
                type: "decimal(24,8)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "LastCostUpdateSource",
                table: "DocumentLines",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "ImportShipments",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    BranchId = table.Column<int>(type: "int", nullable: false),
                    FiscalYearId = table.Column<int>(type: "int", nullable: false),
                    ShipmentNumber = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    ShipmentDate = table.Column<DateTime>(type: "datetime2", nullable: false),
                    MainVendorId = table.Column<int>(type: "int", nullable: true),
                    OriginCountry = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    CurrencyId = table.Column<int>(type: "int", nullable: false),
                    EstimatedCost = table.Column<decimal>(type: "decimal(24,8)", nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    Notes = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    CreatedByUserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ImportShipments", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ImportShipments_Branches_BranchId",
                        column: x => x.BranchId,
                        principalTable: "Branches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ImportShipments_Currencies_CurrencyId",
                        column: x => x.CurrencyId,
                        principalTable: "Currencies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ImportShipments_FiscalYears_FiscalYearId",
                        column: x => x.FiscalYearId,
                        principalTable: "FiscalYears",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ImportShipments_Vendors_MainVendorId",
                        column: x => x.MainVendorId,
                        principalTable: "Vendors",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ImportShipmentExpenses",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    BranchId = table.Column<int>(type: "int", nullable: false),
                    ImportShipmentId = table.Column<int>(type: "int", nullable: false),
                    LineNumber = table.Column<int>(type: "int", nullable: false),
                    ExpenseType = table.Column<int>(type: "int", nullable: false),
                    Description = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    VendorId = table.Column<int>(type: "int", nullable: true),
                    LinkedVendorInvoiceId = table.Column<int>(type: "int", nullable: true),
                    GeneratedVendorInvoiceId = table.Column<int>(type: "int", nullable: true),
                    InvoiceNumber = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    InvoiceDate = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ReferenceNumber = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    GLAccountId = table.Column<int>(type: "int", nullable: false),
                    CurrencyId = table.Column<int>(type: "int", nullable: false),
                    AmountForeign = table.Column<decimal>(type: "decimal(24,8)", nullable: false),
                    ExchangeRate = table.Column<decimal>(type: "decimal(24,8)", nullable: false),
                    AmountLocal = table.Column<decimal>(type: "decimal(24,8)", nullable: false),
                    TaxRate = table.Column<decimal>(type: "decimal(24,8)", nullable: false),
                    TaxAmountForeign = table.Column<decimal>(type: "decimal(24,8)", nullable: false),
                    TaxAmountLocal = table.Column<decimal>(type: "decimal(24,8)", nullable: false),
                    IsTaxRecoverable = table.Column<bool>(type: "bit", nullable: false),
                    IsCapitalizable = table.Column<bool>(type: "bit", nullable: false),
                    AllocationMethod = table.Column<int>(type: "int", nullable: false),
                    CapitalizableAmountLocal = table.Column<decimal>(type: "decimal(24,8)", nullable: false),
                    JournalEntryHeaderId = table.Column<int>(type: "int", nullable: true),
                    Notes = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    CreatedByUserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ImportShipmentExpenses", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ImportShipmentExpenses_Branches_BranchId",
                        column: x => x.BranchId,
                        principalTable: "Branches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ImportShipmentExpenses_Currencies_CurrencyId",
                        column: x => x.CurrencyId,
                        principalTable: "Currencies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ImportShipmentExpenses_DocumentHeaders_GeneratedVendorInvoiceId",
                        column: x => x.GeneratedVendorInvoiceId,
                        principalTable: "DocumentHeaders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ImportShipmentExpenses_DocumentHeaders_LinkedVendorInvoiceId",
                        column: x => x.LinkedVendorInvoiceId,
                        principalTable: "DocumentHeaders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ImportShipmentExpenses_GLAccounts_GLAccountId",
                        column: x => x.GLAccountId,
                        principalTable: "GLAccounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ImportShipmentExpenses_ImportShipments_ImportShipmentId",
                        column: x => x.ImportShipmentId,
                        principalTable: "ImportShipments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ImportShipmentExpenses_JournalEntryHeaders_JournalEntryHeaderId",
                        column: x => x.JournalEntryHeaderId,
                        principalTable: "JournalEntryHeaders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ImportShipmentExpenses_Vendors_VendorId",
                        column: x => x.VendorId,
                        principalTable: "Vendors",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ImportShipmentPurchaseOrders",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ImportShipmentId = table.Column<int>(type: "int", nullable: false),
                    PurchaseOrderId = table.Column<int>(type: "int", nullable: false),
                    LinkedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    LinkedByUserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ImportShipmentPurchaseOrders", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ImportShipmentPurchaseOrders_DocumentHeaders_PurchaseOrderId",
                        column: x => x.PurchaseOrderId,
                        principalTable: "DocumentHeaders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ImportShipmentPurchaseOrders_ImportShipments_ImportShipmentId",
                        column: x => x.ImportShipmentId,
                        principalTable: "ImportShipments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ImportShipmentReceipts",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ImportShipmentId = table.Column<int>(type: "int", nullable: false),
                    ReceiptDocumentId = table.Column<int>(type: "int", nullable: false),
                    LinkedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    LinkedByUserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true),
                    Notes = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ImportShipmentReceipts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ImportShipmentReceipts_DocumentHeaders_ReceiptDocumentId",
                        column: x => x.ReceiptDocumentId,
                        principalTable: "DocumentHeaders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ImportShipmentReceipts_ImportShipments_ImportShipmentId",
                        column: x => x.ImportShipmentId,
                        principalTable: "ImportShipments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "LandedCostAllocations",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    BranchId = table.Column<int>(type: "int", nullable: false),
                    FiscalYearId = table.Column<int>(type: "int", nullable: false),
                    ImportShipmentId = table.Column<int>(type: "int", nullable: false),
                    AllocationNumber = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    RevisionNumber = table.Column<int>(type: "int", nullable: false),
                    AllocationDate = table.Column<DateTime>(type: "datetime2", nullable: false),
                    IsCurrent = table.Column<bool>(type: "bit", nullable: false),
                    IsApproved = table.Column<bool>(type: "bit", nullable: false),
                    IsReversed = table.Column<bool>(type: "bit", nullable: false),
                    TotalCapitalizableExpensesLocal = table.Column<decimal>(type: "decimal(24,8)", nullable: false),
                    TotalNonCapitalizableExpensesLocal = table.Column<decimal>(type: "decimal(24,8)", nullable: false),
                    TotalAllocatedLocal = table.Column<decimal>(type: "decimal(24,8)", nullable: false),
                    TotalPreviousAllocatedLocal = table.Column<decimal>(type: "decimal(24,8)", nullable: false),
                    NetAllocationDeltaLocal = table.Column<decimal>(type: "decimal(24,8)", nullable: false),
                    CapitalizationJournalEntryId = table.Column<int>(type: "int", nullable: true),
                    ApprovedByUserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true),
                    ApprovedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    Notes = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    CreatedByUserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LandedCostAllocations", x => x.Id);
                    table.ForeignKey(
                        name: "FK_LandedCostAllocations_Branches_BranchId",
                        column: x => x.BranchId,
                        principalTable: "Branches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_LandedCostAllocations_FiscalYears_FiscalYearId",
                        column: x => x.FiscalYearId,
                        principalTable: "FiscalYears",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_LandedCostAllocations_ImportShipments_ImportShipmentId",
                        column: x => x.ImportShipmentId,
                        principalTable: "ImportShipments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_LandedCostAllocations_JournalEntryHeaders_CapitalizationJournalEntryId",
                        column: x => x.CapitalizationJournalEntryId,
                        principalTable: "JournalEntryHeaders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "LandedCostAllocationDetails",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    LandedCostAllocationId = table.Column<int>(type: "int", nullable: false),
                    ImportShipmentExpenseId = table.Column<int>(type: "int", nullable: false),
                    ReceiptDocumentLineId = table.Column<int>(type: "int", nullable: false),
                    AllocationMethod = table.Column<int>(type: "int", nullable: false),
                    BasisValue = table.Column<decimal>(type: "decimal(24,8)", nullable: false),
                    AllocatedAmountLocal = table.Column<decimal>(type: "decimal(24,8)", nullable: false),
                    IsManualOverride = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LandedCostAllocationDetails", x => x.Id);
                    table.ForeignKey(
                        name: "FK_LandedCostAllocationDetails_DocumentLines_ReceiptDocumentLineId",
                        column: x => x.ReceiptDocumentLineId,
                        principalTable: "DocumentLines",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_LandedCostAllocationDetails_ImportShipmentExpenses_ImportShipmentExpenseId",
                        column: x => x.ImportShipmentExpenseId,
                        principalTable: "ImportShipmentExpenses",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_LandedCostAllocationDetails_LandedCostAllocations_LandedCostAllocationId",
                        column: x => x.LandedCostAllocationId,
                        principalTable: "LandedCostAllocations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "LandedCostAllocationLines",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    LandedCostAllocationId = table.Column<int>(type: "int", nullable: false),
                    ReceiptDocumentId = table.Column<int>(type: "int", nullable: false),
                    ReceiptDocumentLineId = table.Column<int>(type: "int", nullable: false),
                    ItemId = table.Column<int>(type: "int", nullable: false),
                    WarehouseId = table.Column<int>(type: "int", nullable: false),
                    QuantityBase = table.Column<decimal>(type: "decimal(24,8)", nullable: false),
                    BaseUnitCostLocal = table.Column<decimal>(type: "decimal(24,8)", nullable: false),
                    BaseTotalCostLocal = table.Column<decimal>(type: "decimal(24,8)", nullable: false),
                    PreviousAllocatedCostLocal = table.Column<decimal>(type: "decimal(24,8)", nullable: false),
                    FreightShareLocal = table.Column<decimal>(type: "decimal(24,8)", nullable: false),
                    CustomsShareLocal = table.Column<decimal>(type: "decimal(24,8)", nullable: false),
                    InsuranceShareLocal = table.Column<decimal>(type: "decimal(24,8)", nullable: false),
                    OtherExpensesShareLocal = table.Column<decimal>(type: "decimal(24,8)", nullable: false),
                    TotalAllocatedCostLocal = table.Column<decimal>(type: "decimal(24,8)", nullable: false),
                    FinalTotalCostLocal = table.Column<decimal>(type: "decimal(24,8)", nullable: false),
                    FinalUnitCostLocal = table.Column<decimal>(type: "decimal(24,8)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LandedCostAllocationLines", x => x.Id);
                    table.ForeignKey(
                        name: "FK_LandedCostAllocationLines_DocumentHeaders_ReceiptDocumentId",
                        column: x => x.ReceiptDocumentId,
                        principalTable: "DocumentHeaders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_LandedCostAllocationLines_DocumentLines_ReceiptDocumentLineId",
                        column: x => x.ReceiptDocumentLineId,
                        principalTable: "DocumentLines",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_LandedCostAllocationLines_Items_ItemId",
                        column: x => x.ItemId,
                        principalTable: "Items",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_LandedCostAllocationLines_LandedCostAllocations_LandedCostAllocationId",
                        column: x => x.LandedCostAllocationId,
                        principalTable: "LandedCostAllocations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_LandedCostAllocationLines_Warehouses_WarehouseId",
                        column: x => x.WarehouseId,
                        principalTable: "Warehouses",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ImportShipmentExpenses_BranchId",
                table: "ImportShipmentExpenses",
                column: "BranchId");

            migrationBuilder.CreateIndex(
                name: "IX_ImportShipmentExpenses_CurrencyId",
                table: "ImportShipmentExpenses",
                column: "CurrencyId");

            migrationBuilder.CreateIndex(
                name: "IX_ImportShipmentExpenses_GeneratedVendorInvoiceId",
                table: "ImportShipmentExpenses",
                column: "GeneratedVendorInvoiceId");

            migrationBuilder.CreateIndex(
                name: "IX_ImportShipmentExpenses_GLAccountId",
                table: "ImportShipmentExpenses",
                column: "GLAccountId");

            migrationBuilder.CreateIndex(
                name: "IX_ImportShipmentExpenses_JournalEntryHeaderId",
                table: "ImportShipmentExpenses",
                column: "JournalEntryHeaderId");

            migrationBuilder.CreateIndex(
                name: "IX_ImportShipmentExpenses_LinkedInvoice",
                table: "ImportShipmentExpenses",
                column: "LinkedVendorInvoiceId");

            migrationBuilder.CreateIndex(
                name: "IX_ImportShipmentExpenses_Shipment_Line",
                table: "ImportShipmentExpenses",
                columns: new[] { "ImportShipmentId", "LineNumber" });

            migrationBuilder.CreateIndex(
                name: "IX_ImportShipmentExpenses_VendorId",
                table: "ImportShipmentExpenses",
                column: "VendorId");

            migrationBuilder.CreateIndex(
                name: "IX_ImportShipmentPOs_Shipment_PO",
                table: "ImportShipmentPurchaseOrders",
                columns: new[] { "ImportShipmentId", "PurchaseOrderId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ImportShipmentPurchaseOrders_PurchaseOrderId",
                table: "ImportShipmentPurchaseOrders",
                column: "PurchaseOrderId");

            migrationBuilder.CreateIndex(
                name: "IX_ImportShipmentReceipts_ReceiptId",
                table: "ImportShipmentReceipts",
                column: "ReceiptDocumentId");

            migrationBuilder.CreateIndex(
                name: "IX_ImportShipmentReceipts_Shipment_Receipt",
                table: "ImportShipmentReceipts",
                columns: new[] { "ImportShipmentId", "ReceiptDocumentId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ImportShipments_Branch_Date_Status",
                table: "ImportShipments",
                columns: new[] { "BranchId", "ShipmentDate", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_ImportShipments_Branch_Number",
                table: "ImportShipments",
                columns: new[] { "BranchId", "ShipmentNumber" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ImportShipments_CurrencyId",
                table: "ImportShipments",
                column: "CurrencyId");

            migrationBuilder.CreateIndex(
                name: "IX_ImportShipments_FiscalYearId",
                table: "ImportShipments",
                column: "FiscalYearId");

            migrationBuilder.CreateIndex(
                name: "IX_ImportShipments_MainVendorId",
                table: "ImportShipments",
                column: "MainVendorId");

            migrationBuilder.CreateIndex(
                name: "IX_LandedCostAllocationDetails_ImportShipmentExpenseId",
                table: "LandedCostAllocationDetails",
                column: "ImportShipmentExpenseId");

            migrationBuilder.CreateIndex(
                name: "IX_LandedCostAllocationDetails_ReceiptDocumentLineId",
                table: "LandedCostAllocationDetails",
                column: "ReceiptDocumentLineId");

            migrationBuilder.CreateIndex(
                name: "IX_LandedCostAllocDetails_Alloc_Exp_Line",
                table: "LandedCostAllocationDetails",
                columns: new[] { "LandedCostAllocationId", "ImportShipmentExpenseId", "ReceiptDocumentLineId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_LandedCostAllocationLines_ItemId",
                table: "LandedCostAllocationLines",
                column: "ItemId");

            migrationBuilder.CreateIndex(
                name: "IX_LandedCostAllocationLines_ReceiptDocumentId",
                table: "LandedCostAllocationLines",
                column: "ReceiptDocumentId");

            migrationBuilder.CreateIndex(
                name: "IX_LandedCostAllocationLines_ReceiptDocumentLineId",
                table: "LandedCostAllocationLines",
                column: "ReceiptDocumentLineId");

            migrationBuilder.CreateIndex(
                name: "IX_LandedCostAllocationLines_WarehouseId",
                table: "LandedCostAllocationLines",
                column: "WarehouseId");

            migrationBuilder.CreateIndex(
                name: "IX_LandedCostAllocLines_Alloc_DocLine",
                table: "LandedCostAllocationLines",
                columns: new[] { "LandedCostAllocationId", "ReceiptDocumentLineId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_LandedCostAllocations_Branch_Number",
                table: "LandedCostAllocations",
                columns: new[] { "BranchId", "AllocationNumber" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_LandedCostAllocations_CapitalizationJournalEntryId",
                table: "LandedCostAllocations",
                column: "CapitalizationJournalEntryId");

            migrationBuilder.CreateIndex(
                name: "IX_LandedCostAllocations_FiscalYearId",
                table: "LandedCostAllocations",
                column: "FiscalYearId");

            migrationBuilder.CreateIndex(
                name: "IX_LandedCostAllocations_Shipment_Current",
                table: "LandedCostAllocations",
                columns: new[] { "ImportShipmentId", "IsCurrent" });

            migrationBuilder.CreateIndex(
                name: "IX_LandedCostAllocations_Shipment_Rev",
                table: "LandedCostAllocations",
                columns: new[] { "ImportShipmentId", "RevisionNumber" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ImportShipmentPurchaseOrders");

            migrationBuilder.DropTable(
                name: "ImportShipmentReceipts");

            migrationBuilder.DropTable(
                name: "LandedCostAllocationDetails");

            migrationBuilder.DropTable(
                name: "LandedCostAllocationLines");

            migrationBuilder.DropTable(
                name: "ImportShipmentExpenses");

            migrationBuilder.DropTable(
                name: "LandedCostAllocations");

            migrationBuilder.DropTable(
                name: "ImportShipments");

            migrationBuilder.DropColumn(
                name: "Volume",
                table: "Items");

            migrationBuilder.DropColumn(
                name: "Weight",
                table: "Items");

            migrationBuilder.DropColumn(
                name: "BaseTotalCost",
                table: "DocumentLines");

            migrationBuilder.DropColumn(
                name: "BaseUnitCost",
                table: "DocumentLines");

            migrationBuilder.DropColumn(
                name: "CostRevision",
                table: "DocumentLines");

            migrationBuilder.DropColumn(
                name: "LandedCostAllocated",
                table: "DocumentLines");

            migrationBuilder.DropColumn(
                name: "LastCostUpdateSource",
                table: "DocumentLines");
        }
    }
}
