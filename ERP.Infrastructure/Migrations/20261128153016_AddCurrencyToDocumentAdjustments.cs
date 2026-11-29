using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ERP.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddCurrencyToDocumentAdjustments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
IF COL_LENGTH(N'Vendors', N'TaxRateId') IS NULL
    ALTER TABLE [Vendors] ADD [TaxRateId] int NULL;
IF COL_LENGTH(N'Customers', N'TaxRateId') IS NULL
    ALTER TABLE [Customers] ADD [TaxRateId] int NULL;
");

            migrationBuilder.AddColumn<int>(
                name: "CurrencyId",
                table: "DocumentAdjustments",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "ExchangeRate",
                table: "DocumentAdjustments",
                type: "decimal(24,8)",
                nullable: false,
                defaultValue: 1.0m);

            migrationBuilder.AddColumn<int>(
                name: "CurrencyId",
                table: "DocumentAdjustmentLines",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "ExchangeRate",
                table: "DocumentAdjustmentLines",
                type: "decimal(24,8)",
                nullable: false,
                defaultValue: 1.0m);

            migrationBuilder.CreateIndex(
                name: "IX_DocumentAdjustments_CurrencyId",
                table: "DocumentAdjustments",
                column: "CurrencyId");

            migrationBuilder.CreateIndex(
                name: "IX_DocumentAdjustmentLines_CurrencyId",
                table: "DocumentAdjustmentLines",
                column: "CurrencyId");

            migrationBuilder.Sql(@"
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Vendors_TaxRateId' AND object_id = OBJECT_ID(N'Vendors'))
    CREATE INDEX [IX_Vendors_TaxRateId] ON [Vendors] ([TaxRateId]);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Customers_TaxRateId' AND object_id = OBJECT_ID(N'Customers'))
    CREATE INDEX [IX_Customers_TaxRateId] ON [Customers] ([TaxRateId]);
IF OBJECT_ID(N'FK_Customers_TaxRates_TaxRateId', N'F') IS NULL
    ALTER TABLE [Customers] ADD CONSTRAINT [FK_Customers_TaxRates_TaxRateId] FOREIGN KEY ([TaxRateId]) REFERENCES [TaxRates] ([Id]) ON DELETE NO ACTION;
IF OBJECT_ID(N'FK_Vendors_TaxRates_TaxRateId', N'F') IS NULL
    ALTER TABLE [Vendors] ADD CONSTRAINT [FK_Vendors_TaxRates_TaxRateId] FOREIGN KEY ([TaxRateId]) REFERENCES [TaxRates] ([Id]) ON DELETE NO ACTION;
");

            migrationBuilder.AddForeignKey(
                name: "FK_DocumentAdjustmentLines_Currencies_CurrencyId",
                table: "DocumentAdjustmentLines",
                column: "CurrencyId",
                principalTable: "Currencies",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_DocumentAdjustments_Currencies_CurrencyId",
                table: "DocumentAdjustments",
                column: "CurrencyId",
                principalTable: "Currencies",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Customers_TaxRates_TaxRateId",
                table: "Customers");

            migrationBuilder.DropForeignKey(
                name: "FK_DocumentAdjustmentLines_Currencies_CurrencyId",
                table: "DocumentAdjustmentLines");

            migrationBuilder.DropForeignKey(
                name: "FK_DocumentAdjustments_Currencies_CurrencyId",
                table: "DocumentAdjustments");

            migrationBuilder.DropForeignKey(
                name: "FK_Vendors_TaxRates_TaxRateId",
                table: "Vendors");

            migrationBuilder.DropIndex(
                name: "IX_Vendors_TaxRateId",
                table: "Vendors");

            migrationBuilder.DropIndex(
                name: "IX_DocumentAdjustments_CurrencyId",
                table: "DocumentAdjustments");

            migrationBuilder.DropIndex(
                name: "IX_DocumentAdjustmentLines_CurrencyId",
                table: "DocumentAdjustmentLines");

            migrationBuilder.DropIndex(
                name: "IX_Customers_TaxRateId",
                table: "Customers");

            migrationBuilder.DropColumn(
                name: "TaxRateId",
                table: "Vendors");

            migrationBuilder.DropColumn(
                name: "CurrencyId",
                table: "DocumentAdjustments");

            migrationBuilder.DropColumn(
                name: "ExchangeRate",
                table: "DocumentAdjustments");

            migrationBuilder.DropColumn(
                name: "CurrencyId",
                table: "DocumentAdjustmentLines");

            migrationBuilder.DropColumn(
                name: "ExchangeRate",
                table: "DocumentAdjustmentLines");

            migrationBuilder.DropColumn(
                name: "TaxRateId",
                table: "Customers");
        }
    }
}
