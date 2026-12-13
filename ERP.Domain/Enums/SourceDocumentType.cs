namespace ERP.Domain.Enums
{
    public enum SourceDocumentType
    {
        ManualJV = 1,
        SalesInvoice = 2,
        PurchaseInvoice = 3,
        ReceiptVoucher = 4,
        PaymentVoucher = 5,
        CurrencyRevaluation = 6,
        AssetDepreciation = 7,
        AssetDisposal = 8,
        AssetTransaction = 9,
        ChequeDeposit = 10,
        ChequeCollection = 11,
        ChequeReturn = 12,
        IncomingChequeReceipt = 13,
        OutgoingChequeIssue = 14,
        OutgoingChequeClearance = 15,
        OutgoingChequeReturn = 16
    }
}
