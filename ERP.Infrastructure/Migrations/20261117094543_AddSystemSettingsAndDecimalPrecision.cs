using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ERP.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddSystemSettingsAndDecimalPrecision : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<decimal>(
                name: "AmountLocal",
                table: "VoucherLines",
                type: "decimal(24,8)",
                nullable: false,
                defaultValue: 0m,
                oldClrType: typeof(decimal),
                oldType: "decimal(18,4)",
                oldDefaultValue: 0m);

            migrationBuilder.AlterColumn<decimal>(
                name: "AmountForeign",
                table: "VoucherLines",
                type: "decimal(24,8)",
                nullable: false,
                defaultValue: 0m,
                oldClrType: typeof(decimal),
                oldType: "decimal(18,4)",
                oldDefaultValue: 0m);

            migrationBuilder.AlterColumn<decimal>(
                name: "TotalAmountLocal",
                table: "VoucherHeaders",
                type: "decimal(24,8)",
                nullable: false,
                defaultValue: 0m,
                oldClrType: typeof(decimal),
                oldType: "decimal(18,4)",
                oldDefaultValue: 0m);

            migrationBuilder.AlterColumn<decimal>(
                name: "TotalAmountForeign",
                table: "VoucherHeaders",
                type: "decimal(24,8)",
                nullable: false,
                defaultValue: 0m,
                oldClrType: typeof(decimal),
                oldType: "decimal(18,4)",
                oldDefaultValue: 0m);

            migrationBuilder.AlterColumn<decimal>(
                name: "ExchangeRate",
                table: "VoucherHeaders",
                type: "decimal(24,8)",
                nullable: false,
                defaultValue: 1.000000m,
                oldClrType: typeof(decimal),
                oldType: "decimal(18,6)",
                oldDefaultValue: 1.000000m);

            migrationBuilder.AlterColumn<decimal>(
                name: "RevaluedLocalAmount",
                table: "RevaluationLines",
                type: "decimal(24,8)",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(18,4)",
                oldPrecision: 18,
                oldScale: 4);

            migrationBuilder.AlterColumn<decimal>(
                name: "ForeignBalance",
                table: "RevaluationLines",
                type: "decimal(24,8)",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(18,4)",
                oldPrecision: 18,
                oldScale: 4);

            migrationBuilder.AlterColumn<decimal>(
                name: "ExchangeRate",
                table: "RevaluationLines",
                type: "decimal(24,8)",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(18,6)",
                oldPrecision: 18,
                oldScale: 6);

            migrationBuilder.AlterColumn<decimal>(
                name: "DifferenceAmount",
                table: "RevaluationLines",
                type: "decimal(24,8)",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(18,4)",
                oldPrecision: 18,
                oldScale: 4);

            migrationBuilder.AlterColumn<decimal>(
                name: "CarryingLocalAmount",
                table: "RevaluationLines",
                type: "decimal(24,8)",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(18,4)",
                oldPrecision: 18,
                oldScale: 4);

            migrationBuilder.AlterColumn<decimal>(
                name: "TotalLoss",
                table: "RevaluationHeaders",
                type: "decimal(24,8)",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(18,4)",
                oldPrecision: 18,
                oldScale: 4);

            migrationBuilder.AlterColumn<decimal>(
                name: "TotalGain",
                table: "RevaluationHeaders",
                type: "decimal(24,8)",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(18,4)",
                oldPrecision: 18,
                oldScale: 4);

            migrationBuilder.AlterColumn<decimal>(
                name: "NetDifference",
                table: "RevaluationHeaders",
                type: "decimal(24,8)",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(18,4)",
                oldPrecision: 18,
                oldScale: 4);

            migrationBuilder.AlterColumn<decimal>(
                name: "ExchangeRate",
                table: "JournalEntryLines",
                type: "decimal(24,8)",
                nullable: false,
                defaultValue: 1.000000m,
                oldClrType: typeof(decimal),
                oldType: "decimal(18,6)",
                oldDefaultValue: 1.000000m);

            migrationBuilder.AlterColumn<decimal>(
                name: "DebitLocal",
                table: "JournalEntryLines",
                type: "decimal(24,8)",
                nullable: false,
                defaultValue: 0m,
                oldClrType: typeof(decimal),
                oldType: "decimal(18,4)",
                oldDefaultValue: 0m);

            migrationBuilder.AlterColumn<decimal>(
                name: "DebitForeign",
                table: "JournalEntryLines",
                type: "decimal(24,8)",
                nullable: false,
                defaultValue: 0m,
                oldClrType: typeof(decimal),
                oldType: "decimal(18,4)",
                oldDefaultValue: 0m);

            migrationBuilder.AlterColumn<decimal>(
                name: "CreditLocal",
                table: "JournalEntryLines",
                type: "decimal(24,8)",
                nullable: false,
                defaultValue: 0m,
                oldClrType: typeof(decimal),
                oldType: "decimal(18,4)",
                oldDefaultValue: 0m);

            migrationBuilder.AlterColumn<decimal>(
                name: "CreditForeign",
                table: "JournalEntryLines",
                type: "decimal(24,8)",
                nullable: false,
                defaultValue: 0m,
                oldClrType: typeof(decimal),
                oldType: "decimal(18,4)",
                oldDefaultValue: 0m);

            migrationBuilder.AlterColumn<decimal>(
                name: "TotalDebitLocal",
                table: "JournalEntryHeaders",
                type: "decimal(24,8)",
                nullable: false,
                defaultValue: 0m,
                oldClrType: typeof(decimal),
                oldType: "decimal(18,4)",
                oldDefaultValue: 0m);

            migrationBuilder.AlterColumn<decimal>(
                name: "TotalCreditLocal",
                table: "JournalEntryHeaders",
                type: "decimal(24,8)",
                nullable: false,
                defaultValue: 0m,
                oldClrType: typeof(decimal),
                oldType: "decimal(18,4)",
                oldDefaultValue: 0m);

            migrationBuilder.AlterColumn<decimal>(
                name: "TotalCost",
                table: "ItemWarehouseCosts",
                type: "decimal(24,8)",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(18,4)",
                oldPrecision: 18,
                oldScale: 4);

            migrationBuilder.AlterColumn<decimal>(
                name: "MovingAverageCost",
                table: "ItemWarehouseCosts",
                type: "decimal(24,8)",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(18,4)",
                oldPrecision: 18,
                oldScale: 4);

            migrationBuilder.AlterColumn<decimal>(
                name: "CurrentQuantity",
                table: "ItemWarehouseCosts",
                type: "decimal(24,8)",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(18,4)",
                oldPrecision: 18,
                oldScale: 4);

            migrationBuilder.AlterColumn<decimal>(
                name: "SalesPrice",
                table: "ItemUnits",
                type: "decimal(24,8)",
                nullable: false,
                defaultValue: 0m,
                oldClrType: typeof(decimal),
                oldType: "decimal(18,4)",
                oldDefaultValue: 0m);

            migrationBuilder.AlterColumn<decimal>(
                name: "PurchasePrice",
                table: "ItemUnits",
                type: "decimal(24,8)",
                nullable: false,
                defaultValue: 0m,
                oldClrType: typeof(decimal),
                oldType: "decimal(18,4)",
                oldDefaultValue: 0m);

            migrationBuilder.AlterColumn<decimal>(
                name: "ConversionFactor",
                table: "ItemUnits",
                type: "decimal(24,8)",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(18,4)");

            migrationBuilder.AlterColumn<decimal>(
                name: "UnitCost",
                table: "ItemSerialNumbers",
                type: "decimal(24,8)",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(18,4)",
                oldPrecision: 18,
                oldScale: 4);

            migrationBuilder.AlterColumn<decimal>(
                name: "UnitCost",
                table: "ItemCostHistories",
                type: "decimal(24,8)",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(18,4)",
                oldPrecision: 18,
                oldScale: 4);

            migrationBuilder.AlterColumn<decimal>(
                name: "TotalCost",
                table: "ItemCostHistories",
                type: "decimal(24,8)",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(18,4)",
                oldPrecision: 18,
                oldScale: 4);

            migrationBuilder.AlterColumn<decimal>(
                name: "Quantity",
                table: "ItemCostHistories",
                type: "decimal(24,8)",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(18,4)",
                oldPrecision: 18,
                oldScale: 4);

            migrationBuilder.AlterColumn<decimal>(
                name: "PreTotalCost",
                table: "ItemCostHistories",
                type: "decimal(24,8)",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(18,4)",
                oldPrecision: 18,
                oldScale: 4);

            migrationBuilder.AlterColumn<decimal>(
                name: "PreQuantity",
                table: "ItemCostHistories",
                type: "decimal(24,8)",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(18,4)",
                oldPrecision: 18,
                oldScale: 4);

            migrationBuilder.AlterColumn<decimal>(
                name: "PreAverageCost",
                table: "ItemCostHistories",
                type: "decimal(24,8)",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(18,4)",
                oldPrecision: 18,
                oldScale: 4);

            migrationBuilder.AlterColumn<decimal>(
                name: "PostTotalCost",
                table: "ItemCostHistories",
                type: "decimal(24,8)",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(18,4)",
                oldPrecision: 18,
                oldScale: 4);

            migrationBuilder.AlterColumn<decimal>(
                name: "PostQuantity",
                table: "ItemCostHistories",
                type: "decimal(24,8)",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(18,4)",
                oldPrecision: 18,
                oldScale: 4);

            migrationBuilder.AlterColumn<decimal>(
                name: "PostAverageCost",
                table: "ItemCostHistories",
                type: "decimal(24,8)",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(18,4)",
                oldPrecision: 18,
                oldScale: 4);

            migrationBuilder.AlterColumn<decimal>(
                name: "TotalProducedUnits",
                table: "FixedAssets",
                type: "decimal(24,8)",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(18,4)",
                oldPrecision: 18,
                oldScale: 4);

            migrationBuilder.AlterColumn<decimal>(
                name: "TotalExpectedUnits",
                table: "FixedAssets",
                type: "decimal(24,8)",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(18,4)",
                oldPrecision: 18,
                oldScale: 4);

            migrationBuilder.AlterColumn<decimal>(
                name: "ResidualValue",
                table: "FixedAssets",
                type: "decimal(24,8)",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(18,4)",
                oldPrecision: 18,
                oldScale: 4);

            migrationBuilder.AlterColumn<decimal>(
                name: "PurchasePriceForeign",
                table: "FixedAssets",
                type: "decimal(24,8)",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(18,4)",
                oldPrecision: 18,
                oldScale: 4);

            migrationBuilder.AlterColumn<decimal>(
                name: "OpeningCarryingValue",
                table: "FixedAssets",
                type: "decimal(24,8)",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(18,4)",
                oldPrecision: 18,
                oldScale: 4);

            migrationBuilder.AlterColumn<decimal>(
                name: "OpeningAccumulatedDepreciation",
                table: "FixedAssets",
                type: "decimal(24,8)",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(18,4)",
                oldPrecision: 18,
                oldScale: 4);

            migrationBuilder.AlterColumn<decimal>(
                name: "InitialCostLocal",
                table: "FixedAssets",
                type: "decimal(24,8)",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(18,4)",
                oldPrecision: 18,
                oldScale: 4);

            migrationBuilder.AlterColumn<decimal>(
                name: "ExchangeRate",
                table: "FixedAssets",
                type: "decimal(24,8)",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(18,6)",
                oldPrecision: 18,
                oldScale: 6);

            migrationBuilder.AlterColumn<decimal>(
                name: "DisposalProceeds",
                table: "FixedAssets",
                type: "decimal(24,8)",
                nullable: true,
                oldClrType: typeof(decimal),
                oldType: "decimal(18,4)",
                oldPrecision: 18,
                oldScale: 4,
                oldNullable: true);

            migrationBuilder.AlterColumn<decimal>(
                name: "DisposalExpenses",
                table: "FixedAssets",
                type: "decimal(24,8)",
                nullable: true,
                oldClrType: typeof(decimal),
                oldType: "decimal(18,4)",
                oldPrecision: 18,
                oldScale: 4,
                oldNullable: true);

            migrationBuilder.AlterColumn<decimal>(
                name: "DepreciationRate",
                table: "FixedAssets",
                type: "decimal(24,8)",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(18,4)",
                oldPrecision: 18,
                oldScale: 4);

            migrationBuilder.AlterColumn<decimal>(
                name: "CurrentCostLocal",
                table: "FixedAssets",
                type: "decimal(24,8)",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(18,4)",
                oldPrecision: 18,
                oldScale: 4);

            migrationBuilder.AlterColumn<decimal>(
                name: "CurrentBookValue",
                table: "FixedAssets",
                type: "decimal(24,8)",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(18,4)",
                oldPrecision: 18,
                oldScale: 4);

            migrationBuilder.AlterColumn<decimal>(
                name: "CurrentAccumulatedDepreciation",
                table: "FixedAssets",
                type: "decimal(24,8)",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(18,4)",
                oldPrecision: 18,
                oldScale: 4);

            migrationBuilder.AlterColumn<decimal>(
                name: "AdditionalExpensesLocal",
                table: "FixedAssets",
                type: "decimal(24,8)",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(18,4)",
                oldPrecision: 18,
                oldScale: 4);

            migrationBuilder.AlterColumn<decimal>(
                name: "UnitPrice",
                table: "DocumentLines",
                type: "decimal(24,8)",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(18,4)",
                oldPrecision: 18,
                oldScale: 4);

            migrationBuilder.AlterColumn<decimal>(
                name: "UnitCost",
                table: "DocumentLines",
                type: "decimal(24,8)",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(18,4)",
                oldPrecision: 18,
                oldScale: 4);

            migrationBuilder.AlterColumn<decimal>(
                name: "TotalCost",
                table: "DocumentLines",
                type: "decimal(24,8)",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(18,4)",
                oldPrecision: 18,
                oldScale: 4);

            migrationBuilder.AlterColumn<decimal>(
                name: "TaxRate",
                table: "DocumentLines",
                type: "decimal(24,8)",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(18,4)",
                oldPrecision: 18,
                oldScale: 4);

            migrationBuilder.AlterColumn<decimal>(
                name: "TaxAmount",
                table: "DocumentLines",
                type: "decimal(24,8)",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(18,4)",
                oldPrecision: 18,
                oldScale: 4);

            migrationBuilder.AlterColumn<decimal>(
                name: "Quantity",
                table: "DocumentLines",
                type: "decimal(24,8)",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(18,4)",
                oldPrecision: 18,
                oldScale: 4);

            migrationBuilder.AlterColumn<decimal>(
                name: "LineTotal",
                table: "DocumentLines",
                type: "decimal(24,8)",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(18,4)",
                oldPrecision: 18,
                oldScale: 4);

            migrationBuilder.AlterColumn<decimal>(
                name: "DiscountAmount",
                table: "DocumentLines",
                type: "decimal(24,8)",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(18,4)",
                oldPrecision: 18,
                oldScale: 4);

            migrationBuilder.AlterColumn<decimal>(
                name: "ConvertedQuantity",
                table: "DocumentLines",
                type: "decimal(24,8)",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(18,4)",
                oldPrecision: 18,
                oldScale: 4);

            migrationBuilder.AlterColumn<decimal>(
                name: "ConversionRate",
                table: "DocumentLines",
                type: "decimal(24,8)",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(18,4)",
                oldPrecision: 18,
                oldScale: 4);

            migrationBuilder.AlterColumn<decimal>(
                name: "ConvertedQuantity",
                table: "DocumentLineLinks",
                type: "decimal(24,8)",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(18,4)",
                oldPrecision: 18,
                oldScale: 4);

            migrationBuilder.AlterColumn<decimal>(
                name: "TotalAmountNet",
                table: "DocumentHeaders",
                type: "decimal(24,8)",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(18,4)",
                oldPrecision: 18,
                oldScale: 4);

            migrationBuilder.AlterColumn<decimal>(
                name: "TotalAmountBeforeTax",
                table: "DocumentHeaders",
                type: "decimal(24,8)",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(18,4)",
                oldPrecision: 18,
                oldScale: 4);

            migrationBuilder.AlterColumn<decimal>(
                name: "TotalAdditions",
                table: "DocumentHeaders",
                type: "decimal(24,8)",
                nullable: false,
                defaultValue: 0m,
                oldClrType: typeof(decimal),
                oldType: "decimal(18,4)",
                oldPrecision: 18,
                oldScale: 4,
                oldDefaultValue: 0m);

            migrationBuilder.AlterColumn<decimal>(
                name: "TaxAmount",
                table: "DocumentHeaders",
                type: "decimal(24,8)",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(18,4)",
                oldPrecision: 18,
                oldScale: 4);

            migrationBuilder.AlterColumn<decimal>(
                name: "ExchangeRate",
                table: "DocumentHeaders",
                type: "decimal(24,8)",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(18,6)",
                oldPrecision: 18,
                oldScale: 6);

            migrationBuilder.AlterColumn<decimal>(
                name: "DiscountAmount",
                table: "DocumentHeaders",
                type: "decimal(24,8)",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(18,4)",
                oldPrecision: 18,
                oldScale: 4);

            migrationBuilder.AlterColumn<decimal>(
                name: "DefaultValue",
                table: "DocumentAdjustments",
                type: "decimal(24,8)",
                nullable: true,
                oldClrType: typeof(decimal),
                oldType: "decimal(18,4)",
                oldPrecision: 18,
                oldScale: 4,
                oldNullable: true);

            migrationBuilder.AlterColumn<decimal>(
                name: "Percentage",
                table: "DocumentAdjustmentLines",
                type: "decimal(24,8)",
                nullable: true,
                oldClrType: typeof(decimal),
                oldType: "decimal(18,4)",
                oldPrecision: 18,
                oldScale: 4,
                oldNullable: true);

            migrationBuilder.AlterColumn<decimal>(
                name: "AmountLocal",
                table: "DocumentAdjustmentLines",
                type: "decimal(24,8)",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(18,4)",
                oldPrecision: 18,
                oldScale: 4);

            migrationBuilder.AlterColumn<decimal>(
                name: "Amount",
                table: "DocumentAdjustmentLines",
                type: "decimal(24,8)",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(18,4)",
                oldPrecision: 18,
                oldScale: 4);

            migrationBuilder.AlterColumn<decimal>(
                name: "ExchangeRate",
                table: "CurrencyDailyRates",
                type: "decimal(24,8)",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(18,6)");

            migrationBuilder.AlterColumn<decimal>(
                name: "ExchangeRate",
                table: "Currencies",
                type: "decimal(24,8)",
                nullable: false,
                defaultValue: 1.0m,
                oldClrType: typeof(decimal),
                oldType: "decimal(18,4)",
                oldDefaultValue: 1.0m);

            migrationBuilder.AlterColumn<decimal>(
                name: "RecalculatedUnitCost",
                table: "CostAdjustmentRecords",
                type: "decimal(24,8)",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(18,4)",
                oldPrecision: 18,
                oldScale: 4);

            migrationBuilder.AlterColumn<decimal>(
                name: "RecalculatedTotalCost",
                table: "CostAdjustmentRecords",
                type: "decimal(24,8)",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(18,4)",
                oldPrecision: 18,
                oldScale: 4);

            migrationBuilder.AlterColumn<decimal>(
                name: "OriginalUnitCost",
                table: "CostAdjustmentRecords",
                type: "decimal(24,8)",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(18,4)",
                oldPrecision: 18,
                oldScale: 4);

            migrationBuilder.AlterColumn<decimal>(
                name: "OriginalTotalCost",
                table: "CostAdjustmentRecords",
                type: "decimal(24,8)",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(18,4)",
                oldPrecision: 18,
                oldScale: 4);

            migrationBuilder.AlterColumn<decimal>(
                name: "CostDifference",
                table: "CostAdjustmentRecords",
                type: "decimal(24,8)",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(18,4)",
                oldPrecision: 18,
                oldScale: 4);

            migrationBuilder.AlterColumn<decimal>(
                name: "Amount",
                table: "AssetTransactions",
                type: "decimal(24,8)",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(18,4)",
                oldPrecision: 18,
                oldScale: 4);

            migrationBuilder.AlterColumn<decimal>(
                name: "TotalDepreciationAmount",
                table: "AssetDepreciationRuns",
                type: "decimal(24,8)",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(18,4)",
                oldPrecision: 18,
                oldScale: 4);

            migrationBuilder.AlterColumn<decimal>(
                name: "PriorAccumulatedDepreciation",
                table: "AssetDepreciationHistories",
                type: "decimal(24,8)",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(18,4)",
                oldPrecision: 18,
                oldScale: 4);

            migrationBuilder.AlterColumn<decimal>(
                name: "PostAccumulatedDepreciation",
                table: "AssetDepreciationHistories",
                type: "decimal(24,8)",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(18,4)",
                oldPrecision: 18,
                oldScale: 4);

            migrationBuilder.AlterColumn<decimal>(
                name: "DepreciationAmount",
                table: "AssetDepreciationHistories",
                type: "decimal(24,8)",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(18,4)",
                oldPrecision: 18,
                oldScale: 4);

            migrationBuilder.AlterColumn<decimal>(
                name: "BookValueBefore",
                table: "AssetDepreciationHistories",
                type: "decimal(24,8)",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(18,4)",
                oldPrecision: 18,
                oldScale: 4);

            migrationBuilder.AlterColumn<decimal>(
                name: "BookValueAfter",
                table: "AssetDepreciationHistories",
                type: "decimal(24,8)",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(18,4)",
                oldPrecision: 18,
                oldScale: 4);

            migrationBuilder.AlterColumn<decimal>(
                name: "AssetCostAtRun",
                table: "AssetDepreciationHistories",
                type: "decimal(24,8)",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(18,4)",
                oldPrecision: 18,
                oldScale: 4);

            migrationBuilder.AlterColumn<decimal>(
                name: "DefaultResidualValueRate",
                table: "AssetCategories",
                type: "decimal(24,8)",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(18,4)",
                oldPrecision: 18,
                oldScale: 4);

            migrationBuilder.CreateTable(
                name: "SystemSettings",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    SettingKey = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    SettingValue = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    ValueType = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false, defaultValue: "string"),
                    CompanyId = table.Column<int>(type: "int", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    UpdatedByUserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SystemSettings", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SystemSettings_Companies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "Companies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_SystemSettings_CompanyId",
                table: "SystemSettings",
                column: "CompanyId");

            migrationBuilder.CreateIndex(
                name: "IX_SystemSettings_SettingKey_CompanyId",
                table: "SystemSettings",
                columns: new[] { "SettingKey", "CompanyId" },
                unique: true,
                filter: "[CompanyId] IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "SystemSettings");

            migrationBuilder.AlterColumn<decimal>(
                name: "AmountLocal",
                table: "VoucherLines",
                type: "decimal(18,4)",
                nullable: false,
                defaultValue: 0m,
                oldClrType: typeof(decimal),
                oldType: "decimal(24,8)",
                oldDefaultValue: 0m);

            migrationBuilder.AlterColumn<decimal>(
                name: "AmountForeign",
                table: "VoucherLines",
                type: "decimal(18,4)",
                nullable: false,
                defaultValue: 0m,
                oldClrType: typeof(decimal),
                oldType: "decimal(24,8)",
                oldDefaultValue: 0m);

            migrationBuilder.AlterColumn<decimal>(
                name: "TotalAmountLocal",
                table: "VoucherHeaders",
                type: "decimal(18,4)",
                nullable: false,
                defaultValue: 0m,
                oldClrType: typeof(decimal),
                oldType: "decimal(24,8)",
                oldDefaultValue: 0m);

            migrationBuilder.AlterColumn<decimal>(
                name: "TotalAmountForeign",
                table: "VoucherHeaders",
                type: "decimal(18,4)",
                nullable: false,
                defaultValue: 0m,
                oldClrType: typeof(decimal),
                oldType: "decimal(24,8)",
                oldDefaultValue: 0m);

            migrationBuilder.AlterColumn<decimal>(
                name: "ExchangeRate",
                table: "VoucherHeaders",
                type: "decimal(18,6)",
                nullable: false,
                defaultValue: 1.000000m,
                oldClrType: typeof(decimal),
                oldType: "decimal(24,8)",
                oldDefaultValue: 1.000000m);

            migrationBuilder.AlterColumn<decimal>(
                name: "RevaluedLocalAmount",
                table: "RevaluationLines",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(24,8)");

            migrationBuilder.AlterColumn<decimal>(
                name: "ForeignBalance",
                table: "RevaluationLines",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(24,8)");

            migrationBuilder.AlterColumn<decimal>(
                name: "ExchangeRate",
                table: "RevaluationLines",
                type: "decimal(18,6)",
                precision: 18,
                scale: 6,
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(24,8)");

            migrationBuilder.AlterColumn<decimal>(
                name: "DifferenceAmount",
                table: "RevaluationLines",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(24,8)");

            migrationBuilder.AlterColumn<decimal>(
                name: "CarryingLocalAmount",
                table: "RevaluationLines",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(24,8)");

            migrationBuilder.AlterColumn<decimal>(
                name: "TotalLoss",
                table: "RevaluationHeaders",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(24,8)");

            migrationBuilder.AlterColumn<decimal>(
                name: "TotalGain",
                table: "RevaluationHeaders",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(24,8)");

            migrationBuilder.AlterColumn<decimal>(
                name: "NetDifference",
                table: "RevaluationHeaders",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(24,8)");

            migrationBuilder.AlterColumn<decimal>(
                name: "ExchangeRate",
                table: "JournalEntryLines",
                type: "decimal(18,6)",
                nullable: false,
                defaultValue: 1.000000m,
                oldClrType: typeof(decimal),
                oldType: "decimal(24,8)",
                oldDefaultValue: 1.000000m);

            migrationBuilder.AlterColumn<decimal>(
                name: "DebitLocal",
                table: "JournalEntryLines",
                type: "decimal(18,4)",
                nullable: false,
                defaultValue: 0m,
                oldClrType: typeof(decimal),
                oldType: "decimal(24,8)",
                oldDefaultValue: 0m);

            migrationBuilder.AlterColumn<decimal>(
                name: "DebitForeign",
                table: "JournalEntryLines",
                type: "decimal(18,4)",
                nullable: false,
                defaultValue: 0m,
                oldClrType: typeof(decimal),
                oldType: "decimal(24,8)",
                oldDefaultValue: 0m);

            migrationBuilder.AlterColumn<decimal>(
                name: "CreditLocal",
                table: "JournalEntryLines",
                type: "decimal(18,4)",
                nullable: false,
                defaultValue: 0m,
                oldClrType: typeof(decimal),
                oldType: "decimal(24,8)",
                oldDefaultValue: 0m);

            migrationBuilder.AlterColumn<decimal>(
                name: "CreditForeign",
                table: "JournalEntryLines",
                type: "decimal(18,4)",
                nullable: false,
                defaultValue: 0m,
                oldClrType: typeof(decimal),
                oldType: "decimal(24,8)",
                oldDefaultValue: 0m);

            migrationBuilder.AlterColumn<decimal>(
                name: "TotalDebitLocal",
                table: "JournalEntryHeaders",
                type: "decimal(18,4)",
                nullable: false,
                defaultValue: 0m,
                oldClrType: typeof(decimal),
                oldType: "decimal(24,8)",
                oldDefaultValue: 0m);

            migrationBuilder.AlterColumn<decimal>(
                name: "TotalCreditLocal",
                table: "JournalEntryHeaders",
                type: "decimal(18,4)",
                nullable: false,
                defaultValue: 0m,
                oldClrType: typeof(decimal),
                oldType: "decimal(24,8)",
                oldDefaultValue: 0m);

            migrationBuilder.AlterColumn<decimal>(
                name: "TotalCost",
                table: "ItemWarehouseCosts",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(24,8)");

            migrationBuilder.AlterColumn<decimal>(
                name: "MovingAverageCost",
                table: "ItemWarehouseCosts",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(24,8)");

            migrationBuilder.AlterColumn<decimal>(
                name: "CurrentQuantity",
                table: "ItemWarehouseCosts",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(24,8)");

            migrationBuilder.AlterColumn<decimal>(
                name: "SalesPrice",
                table: "ItemUnits",
                type: "decimal(18,4)",
                nullable: false,
                defaultValue: 0m,
                oldClrType: typeof(decimal),
                oldType: "decimal(24,8)",
                oldDefaultValue: 0m);

            migrationBuilder.AlterColumn<decimal>(
                name: "PurchasePrice",
                table: "ItemUnits",
                type: "decimal(18,4)",
                nullable: false,
                defaultValue: 0m,
                oldClrType: typeof(decimal),
                oldType: "decimal(24,8)",
                oldDefaultValue: 0m);

            migrationBuilder.AlterColumn<decimal>(
                name: "ConversionFactor",
                table: "ItemUnits",
                type: "decimal(18,4)",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(24,8)");

            migrationBuilder.AlterColumn<decimal>(
                name: "UnitCost",
                table: "ItemSerialNumbers",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(24,8)");

            migrationBuilder.AlterColumn<decimal>(
                name: "UnitCost",
                table: "ItemCostHistories",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(24,8)");

            migrationBuilder.AlterColumn<decimal>(
                name: "TotalCost",
                table: "ItemCostHistories",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(24,8)");

            migrationBuilder.AlterColumn<decimal>(
                name: "Quantity",
                table: "ItemCostHistories",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(24,8)");

            migrationBuilder.AlterColumn<decimal>(
                name: "PreTotalCost",
                table: "ItemCostHistories",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(24,8)");

            migrationBuilder.AlterColumn<decimal>(
                name: "PreQuantity",
                table: "ItemCostHistories",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(24,8)");

            migrationBuilder.AlterColumn<decimal>(
                name: "PreAverageCost",
                table: "ItemCostHistories",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(24,8)");

            migrationBuilder.AlterColumn<decimal>(
                name: "PostTotalCost",
                table: "ItemCostHistories",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(24,8)");

            migrationBuilder.AlterColumn<decimal>(
                name: "PostQuantity",
                table: "ItemCostHistories",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(24,8)");

            migrationBuilder.AlterColumn<decimal>(
                name: "PostAverageCost",
                table: "ItemCostHistories",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(24,8)");

            migrationBuilder.AlterColumn<decimal>(
                name: "TotalProducedUnits",
                table: "FixedAssets",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(24,8)");

            migrationBuilder.AlterColumn<decimal>(
                name: "TotalExpectedUnits",
                table: "FixedAssets",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(24,8)");

            migrationBuilder.AlterColumn<decimal>(
                name: "ResidualValue",
                table: "FixedAssets",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(24,8)");

            migrationBuilder.AlterColumn<decimal>(
                name: "PurchasePriceForeign",
                table: "FixedAssets",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(24,8)");

            migrationBuilder.AlterColumn<decimal>(
                name: "OpeningCarryingValue",
                table: "FixedAssets",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(24,8)");

            migrationBuilder.AlterColumn<decimal>(
                name: "OpeningAccumulatedDepreciation",
                table: "FixedAssets",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(24,8)");

            migrationBuilder.AlterColumn<decimal>(
                name: "InitialCostLocal",
                table: "FixedAssets",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(24,8)");

            migrationBuilder.AlterColumn<decimal>(
                name: "ExchangeRate",
                table: "FixedAssets",
                type: "decimal(18,6)",
                precision: 18,
                scale: 6,
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(24,8)");

            migrationBuilder.AlterColumn<decimal>(
                name: "DisposalProceeds",
                table: "FixedAssets",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: true,
                oldClrType: typeof(decimal),
                oldType: "decimal(24,8)",
                oldNullable: true);

            migrationBuilder.AlterColumn<decimal>(
                name: "DisposalExpenses",
                table: "FixedAssets",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: true,
                oldClrType: typeof(decimal),
                oldType: "decimal(24,8)",
                oldNullable: true);

            migrationBuilder.AlterColumn<decimal>(
                name: "DepreciationRate",
                table: "FixedAssets",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(24,8)");

            migrationBuilder.AlterColumn<decimal>(
                name: "CurrentCostLocal",
                table: "FixedAssets",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(24,8)");

            migrationBuilder.AlterColumn<decimal>(
                name: "CurrentBookValue",
                table: "FixedAssets",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(24,8)");

            migrationBuilder.AlterColumn<decimal>(
                name: "CurrentAccumulatedDepreciation",
                table: "FixedAssets",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(24,8)");

            migrationBuilder.AlterColumn<decimal>(
                name: "AdditionalExpensesLocal",
                table: "FixedAssets",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(24,8)");

            migrationBuilder.AlterColumn<decimal>(
                name: "UnitPrice",
                table: "DocumentLines",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(24,8)");

            migrationBuilder.AlterColumn<decimal>(
                name: "UnitCost",
                table: "DocumentLines",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(24,8)");

            migrationBuilder.AlterColumn<decimal>(
                name: "TotalCost",
                table: "DocumentLines",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(24,8)");

            migrationBuilder.AlterColumn<decimal>(
                name: "TaxRate",
                table: "DocumentLines",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(24,8)");

            migrationBuilder.AlterColumn<decimal>(
                name: "TaxAmount",
                table: "DocumentLines",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(24,8)");

            migrationBuilder.AlterColumn<decimal>(
                name: "Quantity",
                table: "DocumentLines",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(24,8)");

            migrationBuilder.AlterColumn<decimal>(
                name: "LineTotal",
                table: "DocumentLines",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(24,8)");

            migrationBuilder.AlterColumn<decimal>(
                name: "DiscountAmount",
                table: "DocumentLines",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(24,8)");

            migrationBuilder.AlterColumn<decimal>(
                name: "ConvertedQuantity",
                table: "DocumentLines",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(24,8)");

            migrationBuilder.AlterColumn<decimal>(
                name: "ConversionRate",
                table: "DocumentLines",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(24,8)");

            migrationBuilder.AlterColumn<decimal>(
                name: "ConvertedQuantity",
                table: "DocumentLineLinks",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(24,8)");

            migrationBuilder.AlterColumn<decimal>(
                name: "TotalAmountNet",
                table: "DocumentHeaders",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(24,8)");

            migrationBuilder.AlterColumn<decimal>(
                name: "TotalAmountBeforeTax",
                table: "DocumentHeaders",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(24,8)");

            migrationBuilder.AlterColumn<decimal>(
                name: "TotalAdditions",
                table: "DocumentHeaders",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                defaultValue: 0m,
                oldClrType: typeof(decimal),
                oldType: "decimal(24,8)",
                oldDefaultValue: 0m);

            migrationBuilder.AlterColumn<decimal>(
                name: "TaxAmount",
                table: "DocumentHeaders",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(24,8)");

            migrationBuilder.AlterColumn<decimal>(
                name: "ExchangeRate",
                table: "DocumentHeaders",
                type: "decimal(18,6)",
                precision: 18,
                scale: 6,
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(24,8)");

            migrationBuilder.AlterColumn<decimal>(
                name: "DiscountAmount",
                table: "DocumentHeaders",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(24,8)");

            migrationBuilder.AlterColumn<decimal>(
                name: "DefaultValue",
                table: "DocumentAdjustments",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: true,
                oldClrType: typeof(decimal),
                oldType: "decimal(24,8)",
                oldNullable: true);

            migrationBuilder.AlterColumn<decimal>(
                name: "Percentage",
                table: "DocumentAdjustmentLines",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: true,
                oldClrType: typeof(decimal),
                oldType: "decimal(24,8)",
                oldNullable: true);

            migrationBuilder.AlterColumn<decimal>(
                name: "AmountLocal",
                table: "DocumentAdjustmentLines",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(24,8)");

            migrationBuilder.AlterColumn<decimal>(
                name: "Amount",
                table: "DocumentAdjustmentLines",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(24,8)");

            migrationBuilder.AlterColumn<decimal>(
                name: "ExchangeRate",
                table: "CurrencyDailyRates",
                type: "decimal(18,6)",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(24,8)");

            migrationBuilder.AlterColumn<decimal>(
                name: "ExchangeRate",
                table: "Currencies",
                type: "decimal(18,4)",
                nullable: false,
                defaultValue: 1.0m,
                oldClrType: typeof(decimal),
                oldType: "decimal(24,8)",
                oldDefaultValue: 1.0m);

            migrationBuilder.AlterColumn<decimal>(
                name: "RecalculatedUnitCost",
                table: "CostAdjustmentRecords",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(24,8)");

            migrationBuilder.AlterColumn<decimal>(
                name: "RecalculatedTotalCost",
                table: "CostAdjustmentRecords",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(24,8)");

            migrationBuilder.AlterColumn<decimal>(
                name: "OriginalUnitCost",
                table: "CostAdjustmentRecords",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(24,8)");

            migrationBuilder.AlterColumn<decimal>(
                name: "OriginalTotalCost",
                table: "CostAdjustmentRecords",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(24,8)");

            migrationBuilder.AlterColumn<decimal>(
                name: "CostDifference",
                table: "CostAdjustmentRecords",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(24,8)");

            migrationBuilder.AlterColumn<decimal>(
                name: "Amount",
                table: "AssetTransactions",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(24,8)");

            migrationBuilder.AlterColumn<decimal>(
                name: "TotalDepreciationAmount",
                table: "AssetDepreciationRuns",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(24,8)");

            migrationBuilder.AlterColumn<decimal>(
                name: "PriorAccumulatedDepreciation",
                table: "AssetDepreciationHistories",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(24,8)");

            migrationBuilder.AlterColumn<decimal>(
                name: "PostAccumulatedDepreciation",
                table: "AssetDepreciationHistories",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(24,8)");

            migrationBuilder.AlterColumn<decimal>(
                name: "DepreciationAmount",
                table: "AssetDepreciationHistories",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(24,8)");

            migrationBuilder.AlterColumn<decimal>(
                name: "BookValueBefore",
                table: "AssetDepreciationHistories",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(24,8)");

            migrationBuilder.AlterColumn<decimal>(
                name: "BookValueAfter",
                table: "AssetDepreciationHistories",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(24,8)");

            migrationBuilder.AlterColumn<decimal>(
                name: "AssetCostAtRun",
                table: "AssetDepreciationHistories",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(24,8)");

            migrationBuilder.AlterColumn<decimal>(
                name: "DefaultResidualValueRate",
                table: "AssetCategories",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(24,8)");
        }
    }
}
