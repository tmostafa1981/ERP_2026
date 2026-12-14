using System;
using System.Collections.Generic;
using ERP.Domain.Enums;

namespace ERP.Application.DTOs
{
    public class ChequeListFilterDto
    {
        public string? Search { get; set; }
        public string? ChequeNumber { get; set; }
        public string? CustomerSearch { get; set; }
        public int? BankId { get; set; }
        public int? DepositBankAccountId { get; set; }
        public ChequeStatus? Status { get; set; }
        public DateTime? ChequeDateFrom { get; set; }
        public DateTime? ChequeDateTo { get; set; }
        public DateTime? DueDateFrom { get; set; }
        public DateTime? DueDateTo { get; set; }
        public string? VoucherNumber { get; set; }
        public int? BranchId { get; set; }
        public int Start { get; set; } = 0;
        public int Length { get; set; } = 25;
    }

    public class ChequePagedResultDto
    {
        public int TotalRecords { get; set; }
        public int FilteredRecords { get; set; }
        public List<ChequeListItemDto> Data { get; set; } = new();
    }

    public class ChequeListItemDto
    {
        public int Id { get; set; }
        public string ChequeNumber { get; set; } = string.Empty;
        public int? CustomerId { get; set; }
        public string? CustomerCode { get; set; }
        public string? CustomerName { get; set; }
        public string? BankName { get; set; }
        public string? BankBranchName { get; set; }
        public string? DrawerName { get; set; }
        public DateTime? ChequeDate { get; set; }
        public DateTime DueDate { get; set; }
        public string CurrencyCode { get; set; } = "EGP";
        public bool IsBaseCurrency { get; set; }
        public decimal ExchangeRate { get; set; }
        public decimal OriginalAmountForeign { get; set; }
        public decimal OriginalAmountLocal { get; set; }
        public decimal CollectedAmountForeign { get; set; }
        public decimal ReturnedAmountForeign { get; set; }
        public decimal RemainingAmountForeign { get; set; }
        public ChequeStatus Status { get; set; }
        public string StatusText { get; set; } = string.Empty;
        public int BranchId { get; set; }
        public string BranchName { get; set; } = string.Empty;
        public int? VoucherHeaderId { get; set; }
        public string VoucherNumber { get; set; } = string.Empty;
        public int? IncomingChequeReceiptId { get; set; }
        public string? ReceiptNumber { get; set; }
        public string? DepositBankAccountName { get; set; }
    }

    public class ChequeDetailsDto
    {
        public int Id { get; set; }
        public string RowVersionBase64 { get; set; } = string.Empty;
        public string ChequeNumber { get; set; } = string.Empty;
        public int? CustomerId { get; set; }
        public string? CustomerCode { get; set; }
        public string? CustomerName { get; set; }
        public int? BankId { get; set; }
        public string? BankName { get; set; }
        public string? BankBranchName { get; set; }
        public string? DrawerName { get; set; }
        public DateTime? ChequeDate { get; set; }
        public DateTime DueDate { get; set; }
        public int CurrencyId { get; set; }
        public string CurrencyCode { get; set; } = "EGP";
        public bool IsBaseCurrency { get; set; }
        public decimal ExchangeRate { get; set; }
        public decimal OriginalAmountForeign { get; set; }
        public decimal OriginalAmountLocal { get; set; }
        public decimal CollectedAmountForeign { get; set; }
        public decimal CollectedAmountLocal { get; set; }
        public decimal ReturnedAmountForeign { get; set; }
        public decimal ReturnedAmountLocal { get; set; }
        public decimal RemainingAmountForeign { get; set; }
        public decimal RemainingAmountLocal { get; set; }
        public ChequeStatus Status { get; set; }
        public string StatusText { get; set; } = string.Empty;
        public int BranchId { get; set; }
        public string BranchName { get; set; } = string.Empty;
        public int? VoucherHeaderId { get; set; }
        public string VoucherNumber { get; set; } = string.Empty;
        public int? IncomingChequeReceiptId { get; set; }
        public string? ReceiptNumber { get; set; }
        public string? AttachmentPath { get; set; }
        public int ReceivedAccountId { get; set; }
        public string ReceivedAccountName { get; set; } = string.Empty;
        public int? DepositBankAccountId { get; set; }
        public string? DepositBankAccountName { get; set; }
        public DateTime? DepositedAt { get; set; }
        public string? Notes { get; set; }
        public string? CancellationReason { get; set; }

        public List<ChequeCollectionItemDto> Collections { get; set; } = new();
        public List<ChequeReturnItemDto> Returns { get; set; } = new();
        public List<ChequeHistoryItemDto> Histories { get; set; } = new();
    }

    public class ChequeCollectionItemDto
    {
        public int Id { get; set; }
        public string CollectionNumber { get; set; } = string.Empty;
        public string? BankReferenceNumber { get; set; }
        public DateTime CollectionDate { get; set; }
        public ChequeCollectionMethod CollectionMethod { get; set; }
        public string CollectionMethodText { get; set; } = string.Empty;
        public int TargetAccountId { get; set; }
        public string TargetAccountName { get; set; } = string.Empty;
        public decimal AmountForeign { get; set; }
        public decimal AmountLocal { get; set; }
        public decimal ReturnedAmountForeign { get; set; }
        public decimal ReturnableAmountForeign => AmountForeign - ReturnedAmountForeign;
        public int? JournalEntryHeaderId { get; set; }
        public string? JournalEntryNumber { get; set; }
        public string? Notes { get; set; }
        public string? CreatedByUserId { get; set; }
    }

    public class ChequeReturnItemDto
    {
        public int Id { get; set; }
        public string ReturnNumber { get; set; } = string.Empty;
        public DateTime ReturnDate { get; set; }
        public int? ChequeCollectionId { get; set; }
        public string? CollectionNumber { get; set; }
        public string? BankName { get; set; }
        public string ReturnReason { get; set; } = string.Empty;
        public decimal AmountForeign { get; set; }
        public decimal AmountLocal { get; set; }
        public decimal BankFeeAmountForeign { get; set; }
        public decimal BankFeeAmountLocal { get; set; }
        public bool ReopenChequeBalance { get; set; }
        public int? JournalEntryHeaderId { get; set; }
        public string? JournalEntryNumber { get; set; }
        public string? Notes { get; set; }
    }

    public class ChequeHistoryItemDto
    {
        public int Id { get; set; }
        public DateTime OperationDate { get; set; }
        public ChequeOperationType OperationType { get; set; }
        public string OperationTypeText { get; set; } = string.Empty;
        public ChequeStatus OldStatus { get; set; }
        public ChequeStatus NewStatus { get; set; }
        public string OldStatusText { get; set; } = string.Empty;
        public string NewStatusText { get; set; } = string.Empty;
        public decimal AmountForeign { get; set; }
        public decimal AmountLocal { get; set; }
        public string? ReferenceType { get; set; }
        public int? ReferenceId { get; set; }
        public string? ReferenceNumber { get; set; }
        public int? JournalEntryHeaderId { get; set; }
        public string? AccountName { get; set; }
        public string? Notes { get; set; }
        public string? CreatedByUserId { get; set; }
    }

    public class CreateChequeDepositDto
    {
        public DateTime DepositDate { get; set; } = DateTime.UtcNow.Date;
        public int? BankId { get; set; }
        public int BankAccountId { get; set; }
        public string? DepositSlipNumber { get; set; }
        public string? AttachmentPath { get; set; }
        public string? Notes { get; set; }
        public List<int> ChequeIds { get; set; } = new();
    }

    public class CreateChequeCollectionDto
    {
        public DateTime CollectionDate { get; set; } = DateTime.UtcNow.Date;
        public int ChequeId { get; set; }
        public ChequeCollectionMethod CollectionMethod { get; set; } = ChequeCollectionMethod.Bank;
        public int TargetAccountId { get; set; }
        public string? BankReferenceNumber { get; set; }
        public decimal AmountForeign { get; set; }
        public decimal? ExchangeRate { get; set; }
        public string? Notes { get; set; }
    }

    public class BatchCollectChequeLineDto
    {
        public int ChequeId { get; set; }
        public decimal AmountForeign { get; set; }
        public decimal? ExchangeRate { get; set; }
    }

    public class BatchCollectChequesDto
    {
        public DateTime CollectionDate { get; set; } = DateTime.UtcNow.Date;
        public ChequeCollectionMethod CollectionMethod { get; set; } = ChequeCollectionMethod.Bank;
        public int TargetAccountId { get; set; }
        public string? BankReferenceNumber { get; set; }
        public string? Notes { get; set; }
        public List<BatchCollectChequeLineDto> Items { get; set; } = new();
    }

    public class BatchChequeCollectionResultDto
    {
        public bool Success { get; set; }
        public string Message { get; set; } = string.Empty;
        public int CollectedCount { get; set; }
        public decimal TotalCollectedForeign { get; set; }
        public List<string> CollectionNumbers { get; set; } = new();
        public List<int> JournalEntryIds { get; set; } = new();
    }

    public class CreateChequeReturnDto
    {
        public DateTime ReturnDate { get; set; } = DateTime.UtcNow.Date;
        public int ChequeId { get; set; }
        public int? ChequeCollectionId { get; set; }
        public int? BankId { get; set; }
        public string ReturnReason { get; set; } = string.Empty;
        public decimal AmountForeign { get; set; }
        public decimal BankFeeAmountForeign { get; set; }
        public int? BankFeeAccountId { get; set; }
        public int? FeeBankAccountId { get; set; }
        public string? AttachmentPath { get; set; }
        public bool ReopenChequeBalance { get; set; } = true;
        public bool ReturnToCustomer { get; set; } = false;
        public string? Notes { get; set; }
    }

    public class CreateIncomingChequeReceiptDto
    {
        public DateTime ReceiptDate { get; set; } = DateTime.UtcNow.Date;
        public int CustomerId { get; set; }
        public int? ReceivedAccountId { get; set; }
        public int? CurrencyId { get; set; }
        public decimal? ExchangeRate { get; set; }
        public string? Notes { get; set; }
        public string? AttachmentPath { get; set; }
        public List<CreateIncomingChequeLineDto> Cheques { get; set; } = new();
    }

    public class CreateIncomingChequeLineDto
    {
        public string ChequeNumber { get; set; } = string.Empty;
        public int? BankId { get; set; }
        public string? BankName { get; set; }
        public string? BankBranchName { get; set; }
        public string? DrawerName { get; set; }
        public DateTime? ChequeDate { get; set; }
        public DateTime DueDate { get; set; }
        public decimal AmountForeign { get; set; }
        public decimal? ExchangeRate { get; set; }
        public string? Notes { get; set; }
        public string? AttachmentPath { get; set; }
    }

    public class IncomingChequeReceiptDetailsDto
    {
        public int Id { get; set; }
        public string ReceiptNumber { get; set; } = string.Empty;
        public DateTime ReceiptDate { get; set; }
        public int BranchId { get; set; }
        public string BranchName { get; set; } = string.Empty;
        public int CustomerId { get; set; }
        public string CustomerCode { get; set; } = string.Empty;
        public string CustomerName { get; set; } = string.Empty;
        public string CustomerAccountName { get; set; } = string.Empty;
        public string ReceivedAccountName { get; set; } = string.Empty;
        public string CurrencyCode { get; set; } = "EGP";
        public decimal ExchangeRate { get; set; }
        public decimal TotalAmountForeign { get; set; }
        public decimal TotalAmountLocal { get; set; }
        public string? Notes { get; set; }
        public string? AttachmentPath { get; set; }
        public int? JournalEntryHeaderId { get; set; }
        public string? JournalEntryNumber { get; set; }
        public DateTime CreatedAt { get; set; }
        public string? CreatedByUserId { get; set; }
        public List<ChequeListItemDto> Cheques { get; set; } = new();
    }

    public class EditChequeDto
    {
        public int ChequeId { get; set; }
        public string ChequeNumber { get; set; } = string.Empty;
        public DateTime? ChequeDate { get; set; }
        public DateTime DueDate { get; set; }
        public int? BankId { get; set; }
        public string? BankName { get; set; }
        public string? BankBranchName { get; set; }
        public string? DrawerName { get; set; }
        public int? ReceivedAccountId { get; set; }
        public decimal? OriginalAmountForeign { get; set; }
        public string? Notes { get; set; }
    }

    public class ChequeOperationResultDto
    {
        public bool Success { get; set; }
        public string Message { get; set; } = string.Empty;
        public int? OperationId { get; set; }
        public string? OperationNumber { get; set; }
        public int? JournalEntryHeaderId { get; set; }
    }
}
