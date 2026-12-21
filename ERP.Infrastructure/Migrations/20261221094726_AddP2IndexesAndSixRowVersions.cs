using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ERP.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddP2IndexesAndSixRowVersions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_AuditLogs_Action",
                table: "AuditLogs");

            migrationBuilder.DropIndex(
                name: "IX_AuditLogs_UserId",
                table: "AuditLogs");

            migrationBuilder.AddColumn<byte[]>(
                name: "RowVersion",
                table: "TaxRates",
                type: "rowversion",
                rowVersion: true,
                nullable: false,
                defaultValue: new byte[0]);

            migrationBuilder.AddColumn<byte[]>(
                name: "RowVersion",
                table: "SystemSettings",
                type: "rowversion",
                rowVersion: true,
                nullable: false,
                defaultValue: new byte[0]);

            migrationBuilder.AddColumn<byte[]>(
                name: "RowVersion",
                table: "SystemFeedbacks",
                type: "rowversion",
                rowVersion: true,
                nullable: false,
                defaultValue: new byte[0]);

            migrationBuilder.AddColumn<byte[]>(
                name: "RowVersion",
                table: "PrintProfiles",
                type: "rowversion",
                rowVersion: true,
                nullable: false,
                defaultValue: new byte[0]);

            migrationBuilder.AddColumn<byte[]>(
                name: "RowVersion",
                table: "PartyGroups",
                type: "rowversion",
                rowVersion: true,
                nullable: false,
                defaultValue: new byte[0]);

            migrationBuilder.AddColumn<byte[]>(
                name: "RowVersion",
                table: "Banks",
                type: "rowversion",
                rowVersion: true,
                nullable: false,
                defaultValue: new byte[0]);

            migrationBuilder.CreateIndex(
                name: "IX_ItemSerialNumbers_OutDocId",
                table: "ItemSerialNumbers",
                column: "OutDocId");

            migrationBuilder.CreateIndex(
                name: "IX_ItemSerialNumbers_SourceDocId",
                table: "ItemSerialNumbers",
                column: "SourceDocId");

            migrationBuilder.CreateIndex(
                name: "IX_DocumentLines_Item_DocHeader",
                table: "DocumentLines",
                columns: new[] { "ItemId", "DocumentHeaderId" });

            migrationBuilder.CreateIndex(
                name: "IX_DocumentLines_Item_Warehouse",
                table: "DocumentLines",
                columns: new[] { "ItemId", "WarehouseId" });

            migrationBuilder.CreateIndex(
                name: "IX_DocumentHeaders_Branch_Date_Id",
                table: "DocumentHeaders",
                columns: new[] { "BranchId", "DocumentDate", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_DocumentHeaders_Branch_DocNumber",
                table: "DocumentHeaders",
                columns: new[] { "BranchId", "DocumentNumber" });

            migrationBuilder.CreateIndex(
                name: "IX_DocumentHeaders_Branch_Status_Conv",
                table: "DocumentHeaders",
                columns: new[] { "BranchId", "Status", "ConversionStatus" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ItemSerialNumbers_OutDocId",
                table: "ItemSerialNumbers");

            migrationBuilder.DropIndex(
                name: "IX_ItemSerialNumbers_SourceDocId",
                table: "ItemSerialNumbers");

            migrationBuilder.DropIndex(
                name: "IX_DocumentLines_Item_DocHeader",
                table: "DocumentLines");

            migrationBuilder.DropIndex(
                name: "IX_DocumentLines_Item_Warehouse",
                table: "DocumentLines");

            migrationBuilder.DropIndex(
                name: "IX_DocumentHeaders_Branch_Date_Id",
                table: "DocumentHeaders");

            migrationBuilder.DropIndex(
                name: "IX_DocumentHeaders_Branch_DocNumber",
                table: "DocumentHeaders");

            migrationBuilder.DropIndex(
                name: "IX_DocumentHeaders_Branch_Status_Conv",
                table: "DocumentHeaders");

            migrationBuilder.DropColumn(
                name: "RowVersion",
                table: "TaxRates");

            migrationBuilder.DropColumn(
                name: "RowVersion",
                table: "SystemSettings");

            migrationBuilder.DropColumn(
                name: "RowVersion",
                table: "SystemFeedbacks");

            migrationBuilder.DropColumn(
                name: "RowVersion",
                table: "PrintProfiles");

            migrationBuilder.DropColumn(
                name: "RowVersion",
                table: "PartyGroups");

            migrationBuilder.DropColumn(
                name: "RowVersion",
                table: "Banks");

            migrationBuilder.CreateIndex(
                name: "IX_AuditLogs_Action",
                table: "AuditLogs",
                column: "Action");

            migrationBuilder.CreateIndex(
                name: "IX_AuditLogs_UserId",
                table: "AuditLogs",
                column: "UserId");
        }
    }
}
