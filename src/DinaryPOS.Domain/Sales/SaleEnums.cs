namespace DinaryPOS.Domain.Sales;

public enum PaymentMethod
{
    Cash = 0,
    Card = 1,
    Transfer = 2,
    Mixed = 3,
}

public enum SaleStatus
{
    Completed = 0,
    Cancelled = 1,
}
