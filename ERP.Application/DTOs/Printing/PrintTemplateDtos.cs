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
        public string TemplateMode { get; set; } = "visual";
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
        public bool ShowHeaderSalesman { get; set; } = false;
        public bool ShowHeaderDriverName { get; set; } = false;
        public bool ShowHeaderDriverPhone { get; set; } = false;
        public bool ShowHeaderVehicleName { get; set; } = false;
        public bool ShowHeaderVehiclePlate { get; set; } = false;
        public bool ShowHeaderAccountantNotes { get; set; } = false;
        public bool ShowHeaderCommissionAccount { get; set; } = false;
        public bool ShowHeaderCommissionAmount { get; set; } = false;
        public string HeaderDocInfoPlacement { get; set; } = "header-side"; // "header-side", "below-full", "below-right", "below-center", "below-left"
        public string HeaderDocInfoLayout { get; set; } = "inline"; // "inline", "1", "2", "3", "4"
        public string HeaderDocInfoAlign { get; set; } = "auto"; // "auto", "right", "center", "left"
        public bool HeaderDocInfoShowBorder { get; set; } = false;
        public List<PrintHeaderFieldConfigDto> HeaderDocFields { get; set; } = new();

        // ── Custom Data Boxes (User-defined framed cards with explicit row grouping) ──
        public List<PrintCustomBoxConfigDto> CustomBoxes { get; set; } = new();

        // ── Party (Customer / Vendor) Info Box ──
        public bool ShowPartySection { get; set; } = true;
        public string? PartySectionTitle { get; set; }
        public string PartyLayoutColumns { get; set; } = "3"; // "1", "2", "3", "inline"
        public string PartyBoxPlacement { get; set; } = "full"; // "full", "side-by-side-meta", "side-by-side-boxes", "right", "left"
        public string PartyBoxWidth { get; set; } = "auto"; // "auto", "half", "third", "two-thirds", "full"
        public string PartyBoxSide { get; set; } = "right"; // "right", "left"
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

        // ── Advanced Features: Calculated Columns, QR Code, Tafqeet & Custom HTML/Liquid ──
        public string TemplateMode { get; set; } = "visual"; // "visual" or "custom_html"
        public string? CustomHtml { get; set; }
        public string? CustomCss { get; set; }

        public bool ShowQrCode { get; set; } = false;
        public string? QrCodeExpression { get; set; } = "{{doc.docNumber}} | {{doc.docDate}} | {{company.name}}";
        public string QrCodePosition { get; set; } = "header"; // "header", "summary", "footer"
        public int QrCodeSizePx { get; set; } = 84;

        public bool ShowTafqeet { get; set; } = false;
        public string? TafqeetColumnKey { get; set; } = "auto";
        public string TafqeetLanguage { get; set; } = "ar"; // "ar", "en"
        public int? DecimalPlaces { get; set; } = null; // null = system default, 0..6 = template override

        // ── Summary / Bottom Totals & Tax Box ──
        public bool ShowSummary { get; set; } = true;
        public string SummaryPlacement { get; set; } = "left"; // "left", "right", "center", "full"
        public string SummaryLayout { get; set; } = "box"; // "box", "inline", "compact"
        public int SummaryWidthPercent { get; set; } = 45; // 25..100
        public bool ShowSummarySubtotal { get; set; } = true;
        public bool ShowSummaryDiscount { get; set; } = true;
        public bool ShowSummaryAdditions { get; set; } = true;
        public bool ShowSummaryTax { get; set; } = true;
        public bool ShowSummaryNetTotal { get; set; } = true;
        public bool ShowSummaryCurrency { get; set; } = true;
        public bool ShowTableFooterTotals { get; set; } = true;

        // ── Direct Silent Print & Smart Multi-Printer Routing (ERP.PrintAgent) ──
        public bool DirectSilentPrint { get; set; } = false;
        public string PrinterRole { get; set; } = "auto"; // "auto", "A4", "A5", "Thermal80", "Barcode"
        public string? PreferredPrinterName { get; set; }
        public int DefaultCopies { get; set; } = 1;
        public bool OpenCashDrawer { get; set; } = false;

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
        public bool IsCalculated { get; set; } = false;
        public string? Formula { get; set; }
        public string Format { get; set; } = "text"; // text, number, currency, percent, integer
        public string Aggregate { get; set; } = "none"; // none, sum, avg, min, max, count
        public int? DecimalPlaces { get; set; } = null; // null = inherit template/system, 0..6 = override
    }

    public class PrintPartyFieldConfigDto
    {
        public string Key { get; set; } = string.Empty; // name, code, phone, taxNumber, commercialRegister, email, salesman, category, address, notes
        public string? Label { get; set; }
        public bool Visible { get; set; } = true;
        public string Span { get; set; } = "1"; // "1", "2", "full"
        public int? Row { get; set; } = null;   // Optional explicit row 1..12
    }

    public class PrintHeaderFieldConfigDto
    {
        public string Key { get; set; } = string.Empty;
        public string? Label { get; set; }
        public bool Visible { get; set; } = true;
        public string Span { get; set; } = "1";     // "1", "2", "full"
        public string Align { get; set; } = "auto"; // "auto", "right", "center", "left"
        public int? Row { get; set; } = null;       // Optional explicit row 1..12
    }

    public class PrintCustomBoxConfigDto
    {
        public string Id { get; set; } = string.Empty;
        public string? Title { get; set; }
        public bool Visible { get; set; } = true;
        public string Position { get; set; } = "below-header"; // "below-header", "above-table", "below-table"
        public string Width { get; set; } = "half";            // "full", "half", "third", "two-thirds"
        public string Align { get; set; } = "right";           // "auto", "right", "center", "left"
        public int Row { get; set; } = 1;                      // 1..10 (boxes sharing Position+Row render side-by-side)
        public bool ShowBorder { get; set; } = true;
        public bool ShowBackground { get; set; } = true;
        public bool ShowWhenEmpty { get; set; } = true;
        public List<PrintCustomBoxFieldDto> Fields { get; set; } = new();
    }

    public class PrintCustomBoxFieldDto
    {
        public string Key { get; set; } = string.Empty;
        public string? Label { get; set; }
        public int Row { get; set; } = 1;           // 1..12 (fields sharing Row render on the same line)
        public string Align { get; set; } = "auto"; // "auto", "right", "center", "left"
        public string Span { get; set; } = "1";     // "1", "2", "full"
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
