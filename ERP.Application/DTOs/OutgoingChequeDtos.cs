using System;
using System.Collections.Generic;
using ERP.Domain.Enums;

namespace ERP.Application.DTOs
{
    public class OutgoingChequeFilterDto
    {
        public string? Search { get; set; }
        public string? ChequeNumber { get; set; }
        public int? VendorId { get; set; }
        public int? BankAccountId { get; set; }
        public OutgoingChequeStatus? Status { get; set; }
        public DateTime? DueDateFrom { get; set; }
        public DateTime? DueDateTo { get; set; }
        public int Start { get; set; } = 0;
        public int Length { get; set; } = 25;
    }

    public class OutgoingChequePagedResultDto
    {
        public int TotalRecords { get; set; }
        public int FilteredRecords { get; set; }
        public List<OutgoingChequeListItemDto> Data { get; set; } = new();
    }

    public class OutgoingChequeListItemDto
    {
        public int Id { get; set; }
        public int OutgoingChequeIssueId { get; set; }
        public string IssueNumber { get; set; } = string.Empty;
        public DateTime IssueDate { get; set; }
        public string ChequeNumber { get; set; } = string.Empty;
        public int VendorId { get; set; }
        public string VendorCode { get; set; } = string.Empty;
        public string VendorName { get; set; } = string.Empty;
        public string? BankName { get; set; }
        public string BankAccountName { get; set; } = string.Empty;
        public string? PayeeName { get; set; }
        public DateTime? ChequeDate { get; set; }
        public DateTime DueDate { get; set; }
        public string CurrencyCode { get; set; } = "EGP";
        public decimal ExchangeRate { get; set; }
        public decimal AmountForeign { get; set; }
        public decimal AmountLocal { get; set; }
        public OutgoingChequeStatus Status { get; set; }
        public string StatusText { get; set; } = string.Empty;
        public DateTime? ClearedAt { get; set; }
        public string? ClearanceReference { get; set; }
        public DateTime? ReturnedAt { get; set; }
        public string? ReturnReason { get; set; }
        public string BranchName { get; set; } = string.Empty;
    }

    public class CreateOutgoingChequeIssueDto
    {
        public DateTime IssueDate { get; set; } = DateTime.UtcNow.Date;
        public int VendorId { get; set; }
        public int? CurrencyId { get; set; }
        public decimal? ExchangeRate { get; set; }
        public string? Notes { get; set; }
        public string? AttachmentPath { get; set; }
        public List<CreateOutgoingChequeLineDto> Cheques { get; set; } = new();
    }

    public class CreateOutgoingChequeLineDto
    {
        public string ChequeNumber { get; set; } = string.Empty;
        public int BankAccountId { get; set; }
        public int? BankId { get; set; }
        public string? BankName { get; set; }
        public string? PayeeName { get; set; }
        public DateTime? ChequeDate { get; set; }
        public DateTime DueDate { get; set; }
        public decimal AmountForeign { get; set; }
        public string? Notes { get; set; }
    }

    public class ClearOutgoingChequeDto
    {
        public int OutgoingChequeId { get; set; }
        public DateTime ClearDate { get; set; } = DateTime.UtcNow.Date;
        public int? BankAccountId { get; set; }
        public string? ClearanceReference { get; set; }
        public string? Notes { get; set; }
    }

    public class ReturnOutgoingChequeDto
    {
        public int OutgoingChequeId { get; set; }
        public DateTime ReturnDate { get; set; } = DateTime.UtcNow.Date;
        public string ReturnReason { get; set; } = string.Empty;
        public decimal BankFeeAmountForeign { get; set; }
        public int? BankFeeAccountId { get; set; }
        public string? Notes { get; set; }
    }

    public class OutgoingChequeIssueDetailsDto
    {
        public int Id { get; set; }
        public string IssueNumber { get; set; } = string.Empty;
        public DateTime IssueDate { get; set; }
        public string BranchName { get; set; } = string.Empty;
        public int VendorId { get; set; }
        public string VendorCode { get; set; } = string.Empty;
        public string VendorName { get; set; } = string.Empty;
        public string VendorAccountName { get; set; } = string.Empty;
        public string NotesPayableAccountName { get; set; } = string.Empty;
        public string CurrencyCode { get; set; } = "EGP";
        public decimal ExchangeRate { get; set; }
        public decimal TotalAmountForeign { get; set; }
        public decimal TotalAmountLocal { get; set; }
        public string? Notes { get; set; }
        public string? AttachmentPath { get; set; }
        public int? JournalEntryHeaderId { get; set; }
        public string? JournalEntryNumber { get; set; }
        public List<OutgoingChequeListItemDto> Cheques { get; set; } = new();
    }

    public class OutgoingChequeEditDto
    {
        public int Id { get; set; }
        public int OutgoingChequeIssueId { get; set; }
        public string IssueNumber { get; set; } = string.Empty;
        public DateTime IssueDate { get; set; }
        public string BranchName { get; set; } = string.Empty;
        public int VendorId { get; set; }
        public string VendorDisplay { get; set; } = string.Empty;
        public string ChequeNumber { get; set; } = string.Empty;
        public DateTime? ChequeDate { get; set; }
        public DateTime DueDate { get; set; }
        public int? BankId { get; set; }
        public int BankAccountId { get; set; }
        public string BankAccountDisplay { get; set; } = string.Empty;
        public int NotesPayableAccountId { get; set; }
        public string NotesPayableAccountDisplay { get; set; } = string.Empty;
        public string? BankName { get; set; }
        public string? PayeeName { get; set; }
        public string CurrencyCode { get; set; } = "EGP";
        public decimal ExchangeRate { get; set; }
        public decimal AmountForeign { get; set; }
        public decimal AmountLocal { get; set; }
        public OutgoingChequeStatus Status { get; set; }
        public string StatusText { get; set; } = string.Empty;
        public string? Notes { get; set; }
    }

    public class EditOutgoingChequeDto
    {
        public int OutgoingChequeId { get; set; }
        public string ChequeNumber { get; set; } = string.Empty;
        public DateTime? ChequeDate { get; set; }
        public DateTime DueDate { get; set; }
        public int BankAccountId { get; set; }
        public int? NotesPayableAccountId { get; set; }
        public int? BankId { get; set; }
        public string? BankName { get; set; }
        public string? PayeeName { get; set; }
        public decimal? AmountForeign { get; set; }
        public string? Notes { get; set; }
    }
}
