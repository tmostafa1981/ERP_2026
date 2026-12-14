using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ERP.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class HardenCascadeDeleteBehavior : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_AssetTransactions_FixedAssets_AssetId",
                table: "AssetTransactions");

            migrationBuilder.DropForeignKey(
                name: "FK_FiscalPeriods_FiscalYears_FiscalYearId",
                table: "FiscalPeriods");

            migrationBuilder.DropForeignKey(
                name: "FK_ItemSerialMovements_ItemSerialNumbers_ItemSerialNumberId",
                table: "ItemSerialMovements");

            migrationBuilder.DropForeignKey(
                name: "FK_ItemUnits_Items_ItemId",
                table: "ItemUnits");

            migrationBuilder.DropForeignKey(
                name: "FK_LandedCostAllocations_ImportShipments_ImportShipmentId",
                table: "LandedCostAllocations");

            migrationBuilder.DropForeignKey(
                name: "FK_OutgoingCheques_OutgoingChequeIssues_OutgoingChequeIssueId",
                table: "OutgoingCheques");

            migrationBuilder.AddForeignKey(
                name: "FK_AssetTransactions_FixedAssets_AssetId",
                table: "AssetTransactions",
                column: "AssetId",
                principalTable: "FixedAssets",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_FiscalPeriods_FiscalYears_FiscalYearId",
                table: "FiscalPeriods",
                column: "FiscalYearId",
                principalTable: "FiscalYears",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_ItemSerialMovements_ItemSerialNumbers_ItemSerialNumberId",
                table: "ItemSerialMovements",
                column: "ItemSerialNumberId",
                principalTable: "ItemSerialNumbers",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_ItemUnits_Items_ItemId",
                table: "ItemUnits",
                column: "ItemId",
                principalTable: "Items",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_LandedCostAllocations_ImportShipments_ImportShipmentId",
                table: "LandedCostAllocations",
                column: "ImportShipmentId",
                principalTable: "ImportShipments",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_OutgoingCheques_OutgoingChequeIssues_OutgoingChequeIssueId",
                table: "OutgoingCheques",
                column: "OutgoingChequeIssueId",
                principalTable: "OutgoingChequeIssues",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_AssetTransactions_FixedAssets_AssetId",
                table: "AssetTransactions");

            migrationBuilder.DropForeignKey(
                name: "FK_FiscalPeriods_FiscalYears_FiscalYearId",
                table: "FiscalPeriods");

            migrationBuilder.DropForeignKey(
                name: "FK_ItemSerialMovements_ItemSerialNumbers_ItemSerialNumberId",
                table: "ItemSerialMovements");

            migrationBuilder.DropForeignKey(
                name: "FK_ItemUnits_Items_ItemId",
                table: "ItemUnits");

            migrationBuilder.DropForeignKey(
                name: "FK_LandedCostAllocations_ImportShipments_ImportShipmentId",
                table: "LandedCostAllocations");

            migrationBuilder.DropForeignKey(
                name: "FK_OutgoingCheques_OutgoingChequeIssues_OutgoingChequeIssueId",
                table: "OutgoingCheques");

            migrationBuilder.AddForeignKey(
                name: "FK_AssetTransactions_FixedAssets_AssetId",
                table: "AssetTransactions",
                column: "AssetId",
                principalTable: "FixedAssets",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_FiscalPeriods_FiscalYears_FiscalYearId",
                table: "FiscalPeriods",
                column: "FiscalYearId",
                principalTable: "FiscalYears",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_ItemSerialMovements_ItemSerialNumbers_ItemSerialNumberId",
                table: "ItemSerialMovements",
                column: "ItemSerialNumberId",
                principalTable: "ItemSerialNumbers",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_ItemUnits_Items_ItemId",
                table: "ItemUnits",
                column: "ItemId",
                principalTable: "Items",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_LandedCostAllocations_ImportShipments_ImportShipmentId",
                table: "LandedCostAllocations",
                column: "ImportShipmentId",
                principalTable: "ImportShipments",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_OutgoingCheques_OutgoingChequeIssues_OutgoingChequeIssueId",
                table: "OutgoingCheques",
                column: "OutgoingChequeIssueId",
                principalTable: "OutgoingChequeIssues",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }
    }
}
