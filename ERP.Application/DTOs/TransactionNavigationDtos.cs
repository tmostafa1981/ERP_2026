using System;

namespace ERP.Application.DTOs
{
    public enum TransactionEntityKind
    {
        UniversalDocument = 1,
        CashBankVoucher = 2,
        JournalEntry = 3,
        CurrencyRevaluation = 4
    }

    public enum NavigationDirection
    {
        First = 1,
        Previous = 2,
        Next = 3,
        Last = 4
    }

    public class TransactionNavigationRequestDto
    {
        public TransactionEntityKind EntityKind { get; set; }
        public int? CurrentId { get; set; }
        public int? TransactionTypeId { get; set; }
        public int? VoucherType { get; set; }
        public int? FiscalYearId { get; set; }
        public string Mode { get; set; } = "Details"; // "Details" or "Edit"
    }

    public class TransactionNavigationStateDto
    {
        public bool Authorized { get; set; } = true;
        public bool CurrentDocumentExists { get; set; }
        public bool HasAnyDocuments { get; set; }

        public int? CurrentId { get; set; }
        public string? CurrentNumber { get; set; }
        public string? CurrentDate { get; set; }
        public string? TransactionTypeName { get; set; }
        public string? BranchName { get; set; }
        public string? FiscalYearName { get; set; }

        public int? FirstId { get; set; }
        public int? PreviousId { get; set; }
        public int? NextId { get; set; }
        public int? LastId { get; set; }

        public string? FirstUrl { get; set; }
        public string? PreviousUrl { get; set; }
        public string? NextUrl { get; set; }
        public string? LastUrl { get; set; }

        public bool HasPrevious => PreviousId.HasValue;
        public bool HasNext => NextId.HasValue;
        public bool IsFirst => CurrentId.HasValue && FirstId.HasValue && CurrentId.Value == FirstId.Value;
        public bool IsLast => CurrentId.HasValue && LastId.HasValue && CurrentId.Value == LastId.Value;
    }

    public class TransactionSearchResultDto
    {
        public bool Found { get; set; }
        public int? DocumentId { get; set; }
        public string? DocumentNumber { get; set; }
        public string? TargetUrl { get; set; }
        public string? ErrorMessage { get; set; }
    }
}
