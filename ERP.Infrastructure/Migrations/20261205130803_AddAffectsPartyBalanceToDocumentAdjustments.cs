using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ERP.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddAffectsPartyBalanceToDocumentAdjustments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "AffectsPartyBalance",
                table: "DocumentAdjustments",
                type: "bit",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<bool>(
                name: "AffectsPartyBalance",
                table: "DocumentAdjustmentLines",
                type: "bit",
                nullable: false,
                defaultValue: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "AffectsPartyBalance",
                table: "DocumentAdjustments");

            migrationBuilder.DropColumn(
                name: "AffectsPartyBalance",
                table: "DocumentAdjustmentLines");
        }
    }
}
