using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ERP.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddPrintTemplateScopeAndProfiles : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "ApprovedAt",
                table: "PrintTemplates",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ApprovedByUserId",
                table: "PrintTemplates",
                type: "nvarchar(450)",
                maxLength: 450,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DefaultScopeKey",
                table: "PrintTemplates",
                type: "nvarchar(350)",
                maxLength: 350,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DocumentSubType",
                table: "PrintTemplates",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DocumentType",
                table: "PrintTemplates",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsApproved",
                table: "PrintTemplates",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "PrintProfileId",
                table: "PrintTemplates",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ReportType",
                table: "PrintTemplates",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "TransactionTypeId",
                table: "PrintTemplates",
                type: "int",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "PrintProfiles",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Code = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    NameAr = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    NameEn = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    Description = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    RequiredPermissionCode = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: true),
                    HidePricesByDefault = table.Column<bool>(type: "bit", nullable: false),
                    HideCostByDefault = table.Column<bool>(type: "bit", nullable: false),
                    IsSystem = table.Column<bool>(type: "bit", nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    SortOrder = table.Column<int>(type: "int", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PrintProfiles", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PrintTemplates_PrintProfileId",
                table: "PrintTemplates",
                column: "PrintProfileId");

            migrationBuilder.CreateIndex(
                name: "IX_PrintTemplates_Scope_Resolution",
                table: "PrintTemplates",
                columns: new[] { "DocumentType", "TransactionTypeId", "DocumentSubType", "ReportType", "PrintProfileId", "CompanyId", "BranchId" });

            migrationBuilder.CreateIndex(
                name: "IX_PrintTemplates_TransactionTypeId",
                table: "PrintTemplates",
                column: "TransactionTypeId");

            migrationBuilder.CreateIndex(
                name: "UX_PrintTemplates_DefaultScopeKey",
                table: "PrintTemplates",
                column: "DefaultScopeKey",
                unique: true,
                filter: "[DefaultScopeKey] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "UX_PrintProfiles_Code",
                table: "PrintProfiles",
                column: "Code",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_PrintTemplates_PrintProfiles_PrintProfileId",
                table: "PrintTemplates",
                column: "PrintProfileId",
                principalTable: "PrintProfiles",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_PrintTemplates_TransactionTypes_TransactionTypeId",
                table: "PrintTemplates",
                column: "TransactionTypeId",
                principalTable: "TransactionTypes",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_PrintTemplates_PrintProfiles_PrintProfileId",
                table: "PrintTemplates");

            migrationBuilder.DropForeignKey(
                name: "FK_PrintTemplates_TransactionTypes_TransactionTypeId",
                table: "PrintTemplates");

            migrationBuilder.DropTable(
                name: "PrintProfiles");

            migrationBuilder.DropIndex(
                name: "IX_PrintTemplates_PrintProfileId",
                table: "PrintTemplates");

            migrationBuilder.DropIndex(
                name: "IX_PrintTemplates_Scope_Resolution",
                table: "PrintTemplates");

            migrationBuilder.DropIndex(
                name: "IX_PrintTemplates_TransactionTypeId",
                table: "PrintTemplates");

            migrationBuilder.DropIndex(
                name: "UX_PrintTemplates_DefaultScopeKey",
                table: "PrintTemplates");

            migrationBuilder.DropColumn(
                name: "ApprovedAt",
                table: "PrintTemplates");

            migrationBuilder.DropColumn(
                name: "ApprovedByUserId",
                table: "PrintTemplates");

            migrationBuilder.DropColumn(
                name: "DefaultScopeKey",
                table: "PrintTemplates");

            migrationBuilder.DropColumn(
                name: "DocumentSubType",
                table: "PrintTemplates");

            migrationBuilder.DropColumn(
                name: "DocumentType",
                table: "PrintTemplates");

            migrationBuilder.DropColumn(
                name: "IsApproved",
                table: "PrintTemplates");

            migrationBuilder.DropColumn(
                name: "PrintProfileId",
                table: "PrintTemplates");

            migrationBuilder.DropColumn(
                name: "ReportType",
                table: "PrintTemplates");

            migrationBuilder.DropColumn(
                name: "TransactionTypeId",
                table: "PrintTemplates");
        }
    }
}
