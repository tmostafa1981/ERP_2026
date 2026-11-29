namespace ERP.Domain.Enums
{
    public enum ChequeOperationType : byte
    {
        Received = 1,
        PlacedInPortfolio = 2,
        Deposited = 3,
        PartialCollection = 4,
        FullCollection = 5,
        Returned = 6,
        Cancelled = 7
    }

    public enum ChequeCollectionMethod : byte
    {
        Bank = 1,
        Cashbox = 2
    }
}
