using System;
using System.Collections.Generic;

namespace ERP.Application.DTOs.Printing
{
    public class PrintProfileDto
    {
        public int Id { get; set; }
        public string Code { get; set; } = string.Empty;
        public string NameAr { get; set; } = string.Empty;
        public string NameEn { get; set; } = string.Empty;
        public string? Description { get; set; }
        public bool HidePricesByDefault { get; set; }
        public bool HideCostByDefault { get; set; }
    }

    public class TransactionTypeOptionDto
    {
        public int Id { get; set; }
        public string Code { get; set; } = string.Empty;
        public string NameAr { get; set; } = string.Empty;
        public string NameEn { get; set; } = string.Empty;
        public string ModuleName { get; set; } = string.Empty;
        public string DocumentType { get; set; } = string.Empty;
    }

    public class PrintTemplateListItemDto
    {
        public int Id { get; set; }
        public string? RowVersionBase64 { get; set; }
        public string ReportKey { get; set; } = string.Empty;
        public string? DocumentType { get; set; }
        public int? TransactionTypeId { get; set; }
        public string? TransactionTypeCode { get; set; }
        public string? TransactionTypeName { get; set; }
        public string? DocumentSubType { get; set; }
        public string? ReportType { get; set; }
        public int? PrintProfileId { get; set; }
        public string? PrintProfileName { get; set; }
        public string ReportDisplayNameAr { get; set; } = string.Empty;
        public string ReportCategoryAr { get; set; } = string.Empty;
        public string NameAr { get; set; } = string.Empty;
        public string? NameEn { get; set; }
        public string? Description { get; set; }
        public int? CompanyId { get; set; }
        public string? CompanyName { get; set; }
        public int? BranchId { get; set; }
        public string? BranchName { get; set; }
        public bool IsDefault { get; set; }
        public bool IsActive { get; set; }
        public bool IsApproved { get; set; }
        public DateTime? ApprovedAt { get; set; }
        public string PaperSize { get; set; } = "A4";
        public string Orientation { get; set; } = "portrait";
        public string Theme { get; set; } = "classic";
        public DateTime CreatedAt { get; set; }
        public DateTime? UpdatedAt { get; set; }
    }

    public class PrintTemplateDetailDto
    {
        public int Id { get; set; }
        public string? RowVersionBase64 { get; set; }
        public string ReportKey { get; set; } = "GLOBAL_DEFAULT";
        public string? DocumentType { get; set; }
        public int? TransactionTypeId { get; set; }
        public string? DocumentSubType { get; set; }
        public string? ReportType { get; set; }
        public int? PrintProfileId { get; set; }
        public string NameAr { get; set; } = string.Empty;
        public string? NameEn { get; set; }
        public string? Description { get; set; }
        public int? CompanyId { get; set; }
        public int? BranchId { get; set; }
        public bool IsDefault { get; set; }
        public bool IsActive { get; set; } = true;
        public bool IsApproved { get; set; }
        public DateTime? ApprovedAt { get; set; }
        public PrintTemplateConfigDto Config { get; set; } = PrintTemplateConfigDto.CreateDefault();
    }

    public class SavePrintTemplateRequestDto
    {
        public int Id { get; set; }
        public string? RowVersionBase64 { get; set; }
        public string ReportKey { get; set; } = "GLOBAL_DEFAULT";
        public string? DocumentType { get; set; }
        public int? TransactionTypeId { get; set; }
        public string? DocumentSubType { get; set; }
        public string? ReportType { get; set; }
        public int? PrintProfileId { get; set; }
        public string NameAr { get; set; } = string.Empty;
        public string? NameEn { get; set; }
        public string? Description { get; set; }
        public bool ScopeToCurrentBranchOnly { get; set; }
        public bool IsDefault { get; set; }
        public bool IsActive { get; set; } = true;
        public PrintTemplateConfigDto Config { get; set; } = PrintTemplateConfigDto.CreateDefault();
    }

    public class PrintTemplateConfigDto
    {
        // ── Page & Paper ──
        public string PaperSize { get; set; } = "A4"; // A4, A5, Letter, Thermal80
        public string Orientation { get; set; } = "portrait"; // portrait, landscape
        public int MarginTopMm { get; set; } = 12;
        public int MarginRightMm { get; set; } = 12;
        public int MarginBottomMm { get; set; } = 12;
        public int MarginLeftMm { get; set; } = 12;

        // Letterhead mode (pre-printed paper)
        public bool LetterheadMode { get; set; } = false;
        public int LetterheadTopMm { get; set; } = 35;
        public int LetterheadBottomMm { get; set; } = 20;

        // ── Theme & Styling ──
        public string Theme { get; set; } = "classic"; // classic, modern, compact, minimal
        public string PrimaryColor { get; set; } = "#0d6efd";
        public string AccentColor { get; set; } = "#1e293b";
        public string HeaderBgColor { get; set; } = "#f1f5f9";
        public string FontFamily { get; set; } = "Cairo"; // Cairo, Tajawal, Segoe UI, Arial
        public int FontSizePx { get; set; } = 12; // 9..16
        public string TableBorderStyle { get; set; } = "full"; // full, horizontal, none
        public bool StripedRows { get; set; } = true;
        public bool RepeatTableHeader { get; set; } = true;

        // ── Branding / Header ──
        public bool ShowHeader { get; set; } = true;
        public bool ShowLogo { get; set; } = true;
        public string? LogoUrl { get; set; }
        public string LogoPosition { get; set; } = "right"; // right, center, left
        public int LogoHeightPx { get; set; } = 56;
        public bool ShowCompanyName { get; set; } = true;
        public string? CustomCompanyName { get; set; }
        public bool ShowBranchName { get; set; } = true;
        public bool ShowCompanyAddress { get; set; } = true;
        public bool ShowTaxNumber { get; set; } = true;
        public bool ShowPhone { get; set; } = true;
        public string? CustomHeaderSubtitle { get; set; }
        public string? CustomReportTitle { get; set; }

        // ── Document Info in Header (Date, Transaction Type, Cash/Credit, etc.) ──
        public bool ShowHeaderDocumentNumber { get; set; } = true;
        public bool ShowHeaderDocumentDate { get; set; } = true;
        public bool ShowHeaderTransactionType { get; set; } = true;
        public bool ShowHeaderPaymentType { get; set; } = true;
        public bool ShowHeaderCurrency { get; set; } = false;
        public bool ShowHeaderReferenceNumber { get; set; } = false;

        // ── Party (Customer / Vendor) Info Box ──
        public bool ShowPartySection { get; set; } = true;
        public string? PartySectionTitle { get; set; }
        public string PartyLayoutColumns { get; set; } = "3"; // "1", "2", "3", "inline"
        public string PartyBoxPlacement { get; set; } = "full"; // "full", "side-by-side-meta", "right", "left"
        public bool ShowPartyName { get; set; } = true;
        public bool ShowPartyCode { get; set; } = true;
        public bool ShowPartyPhone { get; set; } = true;
        public bool ShowPartyAddress { get; set; } = true;
        public bool ShowPartyTaxNumber { get; set; } = true;
        public bool ShowPartyCommercialRegister { get; set; } = false;
        public bool ShowPartyEmail { get; set; } = false;
        public bool ShowPartySalesman { get; set; } = false;
        public bool ShowPartyCategory { get; set; } = false;
        public bool ShowPartyNotes { get; set; } = false;
        public List<PrintPartyFieldConfigDto> PartyFields { get; set; } = new();

        // ── Metadata & Print Info ──
        public bool ShowFiltersSummary { get; set; } = true;
        public bool ShowPrintDate { get; set; } = true;
        public bool ShowPrintedBy { get; set; } = true;
        public bool ShowCreatedBy { get; set; } = true;
        public bool ShowCreatedAt { get; set; } = true;
        public bool ShowPageNumbers { get; set; } = true;

        // ── Watermark ──
        public bool ShowWatermark { get; set; } = false;
        public string? WatermarkText { get; set; }

        // ── Notes & Footer ──
        public bool ShowNotes { get; set; } = true;
        public bool ShowDocumentNotes { get; set; } = true;
        public bool ShowEmptyNotesBox { get; set; } = false;
        public string? NotesText { get; set; }
        public bool ShowFooter { get; set; } = true;
        public string? FooterText { get; set; } = "تمت الطباعة بواسطة نظام ERP 2026";

        // ── Signatures ──
        public bool ShowSignatures { get; set; } = true;
        public List<PrintSignatureBoxDto> Signatures { get; set; } = new()
        {
            new() { Title = "أعدّه (المحاسب)", Subtitle = "الاسم / التوقيع" },
            new() { Title = "راجعه (رئيس الحسابات)", Subtitle = "الاسم / التوقيع" },
            new() { Title = "اعتمده (المدير المالي)", Subtitle = "الاسم / التوقيع" }
        };

        // ── Section Order (Drag & Drop) ──
        public List<string> SectionOrder { get; set; } = new()
        {
            "header",
            "party",
            "meta",
            "table",
            "summary",
            "notes",
            "signatures",
            "footer"
        };

        // ── Column Overrides (Optional per-report column customization) ──
        public List<PrintColumnConfigDto> Columns { get; set; } = new();

        public static PrintTemplateConfigDto CreateDefault() => new();
    }

    public class PrintSignatureBoxDto
    {
        public string Title { get; set; } = string.Empty;
        public string? Subtitle { get; set; }
    }

    public class PrintColumnConfigDto
    {
        public string Key { get; set; } = string.Empty;
        public string Label { get; set; } = string.Empty;
        public bool Visible { get; set; } = true;
        public int Order { get; set; }
        public string? Width { get; set; } // e.g., "12%", "120px", or empty for auto
        public string Align { get; set; } = "auto"; // auto, right, center, left
    }

    public class PrintPartyFieldConfigDto
    {
        public string Key { get; set; } = string.Empty; // name, code, phone, taxNumber, commercialRegister, email, salesman, category, address, notes
        public string? Label { get; set; }
        public bool Visible { get; set; } = true;
        public string Span { get; set; } = "1"; // "1", "2", "full"
    }

    public class ReportDefinitionDto
    {
        public string ReportKey { get; set; } = string.Empty;
        public string ScopeKind { get; set; } = "Report"; // Global, Document, Report
        public string? DocumentType { get; set; }
        public string? ReportType { get; set; }
        public string NameAr { get; set; } = string.Empty;
        public string NameEn { get; set; } = string.Empty;
        public string CategoryAr { get; set; } = string.Empty;
        public List<PrintColumnConfigDto> DefaultColumns { get; set; } = new();
    }

    public class ResolvePrintTemplatesResponseDto
    {
        public bool IsAuthorized { get; set; } = true;
        public int HttpStatusCode { get; set; } = 200;
        public string? ErrorMessage { get; set; }
        public string ReportKey { get; set; } = string.Empty;
        public string? DocumentType { get; set; }
        public int? TransactionTypeId { get; set; }
        public string? DocumentSubType { get; set; }
        public string? ReportType { get; set; }
        public int? ActiveProfileId { get; set; }
        public int? ActiveTemplateId { get; set; }
        public string CompanyName { get; set; } = string.Empty;
        public string BranchName { get; set; } = string.Empty;
        public string? CompanyAddress { get; set; }
        public string? CompanyPhone { get; set; }
        public string? CompanyTaxNumber { get; set; }
        public string PrintedBy { get; set; } = string.Empty;
        public bool CanQuickCustomize { get; set; }
        public bool CanDesign { get; set; }
        public bool CanManageCompanyScope { get; set; }
        public bool CanManageGlobalScope { get; set; }
        public bool CanViewPrice { get; set; } = true;
        public bool CanViewCost { get; set; } = true;
        public List<string> RestrictedColumnKeys { get; set; } = new();
        public List<PrintProfileDto> AvailableProfiles { get; set; } = new();
        public PrintTemplateConfigDto EffectiveConfig { get; set; } = PrintTemplateConfigDto.CreateDefault();
        public List<PrintTemplateDetailDto> AvailableTemplates { get; set; } = new();
    }

    public class PrintPartyInfoDto
    {
        public string PartyType { get; set; } = string.Empty; // Customer, Vendor, Other
        public string SectionTitle { get; set; } = "بيانات الطرف التجاري";
        public string? Code { get; set; }
        public string? Name { get; set; }
        public string? Phone { get; set; }
        public string? Address { get; set; }
        public string? TaxNumber { get; set; }
        public string? CommercialRegister { get; set; }
        public string? Email { get; set; }
        public string? SalesmanName { get; set; }
        public string? CategoryName { get; set; }
        public string? Notes { get; set; }
    }
}
