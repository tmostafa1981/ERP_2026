using System.Collections.Generic;

namespace ERP.Application.DTOs.Printing
{
    public class PrintDocInfoDto
    {
        public string? DocNumber { get; set; }
        public string? DocDate { get; set; }
        public string? TransactionType { get; set; }
        public string? PaymentType { get; set; }
        public string? Currency { get; set; }
        public string? ReferenceNumber { get; set; }
        public string? CreatedBy { get; set; }
        public string? CreatedAt { get; set; }
        public string? DocNotes { get; set; }
        public string? Salesman { get; set; }
        public string? DriverName { get; set; }
        public string? DriverPhone { get; set; }
        public string? VehicleName { get; set; }
        public string? VehiclePlateNumber { get; set; }
        public string? AccountantNotes { get; set; }
        public string? CommissionAccount { get; set; }
        public string? CommissionAmount { get; set; }
    }

    public class PrintMetaItemDto
    {
        public string Label { get; set; } = string.Empty;
        public string Value { get; set; } = string.Empty;
    }

    public class PrintRuntimeDataDto
    {
        public string Title { get; set; } = string.Empty;
        public PrintDocInfoDto? DocInfo { get; set; }
        public PrintPartyInfoDto? Party { get; set; }
        public List<PrintMetaItemDto> MetaItems { get; set; } = new();
        public List<string> Headers { get; set; } = new();
        public List<List<string>> Rows { get; set; } = new();
        public string? TfootHtml { get; set; }
        public string? SummaryHtml { get; set; }
    }

    public class RenderPrintRequestDto
    {
        public int? TemplateId { get; set; }
        public string ReportKey { get; set; } = "GLOBAL_DEFAULT";
        public int? DocumentId { get; set; }
        public int? TransactionTypeId { get; set; }
        public string? DocumentType { get; set; }
        public string? DocumentSubType { get; set; }
        public string? ReportType { get; set; }
        public int? PrintProfileId { get; set; }
        public bool IsPreview { get; set; }
        public PrintTemplateConfigDto? DraftConfig { get; set; }
        public PrintRuntimeDataDto Data { get; set; } = new();
    }

    public class RenderPrintResponseDto
    {
        public bool Success { get; set; } = true;
        public int HttpStatusCode { get; set; } = 200;
        public string? ErrorMessage { get; set; }
        public string TemplateMode { get; set; } = "visual";
        public string? RenderedHtml { get; set; }
        public string? ScopedCss { get; set; }
        public List<string> EvaluatedHeaders { get; set; } = new();
        public List<List<string>> EvaluatedRows { get; set; } = new();
        public List<string> EvaluatedFooterCells { get; set; } = new();
        public string? TafqeetText { get; set; }
        public string? QrCodeDataUri { get; set; }
        public List<string> Warnings { get; set; } = new();
    }

    public class ConvertVisualToHtmlRequestDto
    {
        public string ReportKey { get; set; } = "GLOBAL_DEFAULT";
        public PrintTemplateConfigDto Config { get; set; } = PrintTemplateConfigDto.CreateDefault();
    }

    public class PrintFieldSnippetDto
    {
        public string Label { get; set; } = string.Empty;
        public string Snippet { get; set; } = string.Empty;
        public string? Description { get; set; }
    }

    public class PrintFieldDictionaryGroupDto
    {
        public string GroupTitle { get; set; } = string.Empty;
        public List<PrintFieldSnippetDto> Items { get; set; } = new();
    }

    public class CustomTemplateStarterDto
    {
        public string Key { get; set; } = string.Empty;
        public string NameAr { get; set; } = string.Empty;
        public string DescriptionAr { get; set; } = string.Empty;
        public string PaperSize { get; set; } = "A4";
        public string Orientation { get; set; } = "portrait";
        public string Html { get; set; } = string.Empty;
        public string Css { get; set; } = string.Empty;
    }
}
