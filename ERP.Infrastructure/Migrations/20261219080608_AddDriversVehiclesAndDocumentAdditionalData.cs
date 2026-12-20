using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ERP.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddDriversVehiclesAndDocumentAdditionalData : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "ShowAdditionalDataTab",
                table: "TransactionTypes",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "ShowDriver",
                table: "TransactionTypes",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "ShowRepresentative",
                table: "TransactionTypes",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "ShowVehicle",
                table: "TransactionTypes",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "AccountantNotes",
                table: "DocumentHeaders",
                type: "nvarchar(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "CommissionAccountId",
                table: "DocumentHeaders",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "CommissionAmount",
                table: "DocumentHeaders",
                type: "decimal(24,8)",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "DriverId",
                table: "DocumentHeaders",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "SalesmanId",
                table: "DocumentHeaders",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "VehicleId",
                table: "DocumentHeaders",
                type: "int",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "Drivers",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    BranchId = table.Column<int>(type: "int", nullable: false),
                    Code = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    NameAr = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    NameEn = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Phone = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    Address = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    Notes = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Drivers", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Drivers_Branches_BranchId",
                        column: x => x.BranchId,
                        principalTable: "Branches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Vehicles",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    BranchId = table.Column<int>(type: "int", nullable: false),
                    Code = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    NameAr = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    NameEn = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    PlateNumber = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    VehicleType = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    Model = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    Notes = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Vehicles", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Vehicles_Branches_BranchId",
                        column: x => x.BranchId,
                        principalTable: "Branches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_DocumentHeaders_CommissionAccountId",
                table: "DocumentHeaders",
                column: "CommissionAccountId");

            migrationBuilder.CreateIndex(
                name: "IX_DocumentHeaders_DriverId",
                table: "DocumentHeaders",
                column: "DriverId");

            migrationBuilder.CreateIndex(
                name: "IX_DocumentHeaders_SalesmanId",
                table: "DocumentHeaders",
                column: "SalesmanId");

            migrationBuilder.CreateIndex(
                name: "IX_DocumentHeaders_VehicleId",
                table: "DocumentHeaders",
                column: "VehicleId");

            migrationBuilder.CreateIndex(
                name: "IX_Drivers_BranchId_Code",
                table: "Drivers",
                columns: new[] { "BranchId", "Code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Drivers_BranchId_IsActive",
                table: "Drivers",
                columns: new[] { "BranchId", "IsActive" });

            migrationBuilder.CreateIndex(
                name: "IX_Vehicles_BranchId_Code",
                table: "Vehicles",
                columns: new[] { "BranchId", "Code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Vehicles_BranchId_IsActive",
                table: "Vehicles",
                columns: new[] { "BranchId", "IsActive" });

            migrationBuilder.CreateIndex(
                name: "IX_Vehicles_BranchId_PlateNumber",
                table: "Vehicles",
                columns: new[] { "BranchId", "PlateNumber" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_DocumentHeaders_Drivers_DriverId",
                table: "DocumentHeaders",
                column: "DriverId",
                principalTable: "Drivers",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_DocumentHeaders_GLAccounts_CommissionAccountId",
                table: "DocumentHeaders",
                column: "CommissionAccountId",
                principalTable: "GLAccounts",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_DocumentHeaders_Salesmen_SalesmanId",
                table: "DocumentHeaders",
                column: "SalesmanId",
                principalTable: "Salesmen",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_DocumentHeaders_Vehicles_VehicleId",
                table: "DocumentHeaders",
                column: "VehicleId",
                principalTable: "Vehicles",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_DocumentHeaders_Drivers_DriverId",
                table: "DocumentHeaders");

            migrationBuilder.DropForeignKey(
                name: "FK_DocumentHeaders_GLAccounts_CommissionAccountId",
                table: "DocumentHeaders");

            migrationBuilder.DropForeignKey(
                name: "FK_DocumentHeaders_Salesmen_SalesmanId",
                table: "DocumentHeaders");

            migrationBuilder.DropForeignKey(
                name: "FK_DocumentHeaders_Vehicles_VehicleId",
                table: "DocumentHeaders");

            migrationBuilder.DropTable(
                name: "Drivers");

            migrationBuilder.DropTable(
                name: "Vehicles");

            migrationBuilder.DropIndex(
                name: "IX_DocumentHeaders_CommissionAccountId",
                table: "DocumentHeaders");

            migrationBuilder.DropIndex(
                name: "IX_DocumentHeaders_DriverId",
                table: "DocumentHeaders");

            migrationBuilder.DropIndex(
                name: "IX_DocumentHeaders_SalesmanId",
                table: "DocumentHeaders");

            migrationBuilder.DropIndex(
                name: "IX_DocumentHeaders_VehicleId",
                table: "DocumentHeaders");

            migrationBuilder.DropColumn(
                name: "ShowAdditionalDataTab",
                table: "TransactionTypes");

            migrationBuilder.DropColumn(
                name: "ShowDriver",
                table: "TransactionTypes");

            migrationBuilder.DropColumn(
                name: "ShowRepresentative",
                table: "TransactionTypes");

            migrationBuilder.DropColumn(
                name: "ShowVehicle",
                table: "TransactionTypes");

            migrationBuilder.DropColumn(
                name: "AccountantNotes",
                table: "DocumentHeaders");

            migrationBuilder.DropColumn(
                name: "CommissionAccountId",
                table: "DocumentHeaders");

            migrationBuilder.DropColumn(
                name: "CommissionAmount",
                table: "DocumentHeaders");

            migrationBuilder.DropColumn(
                name: "DriverId",
                table: "DocumentHeaders");

            migrationBuilder.DropColumn(
                name: "SalesmanId",
                table: "DocumentHeaders");

            migrationBuilder.DropColumn(
                name: "VehicleId",
                table: "DocumentHeaders");
        }
    }
}
