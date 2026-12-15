namespace DinaryPOS.Domain.CashRegister;

public enum CashRegisterShiftStatus
{
    Open = 0,
    Closed = 1,
}

public enum CashRegisterMovementType
{
    CashDeposit = 0,
    CashWithdrawal = 1,
    SaleRefund = 2,
}

public enum CashWithdrawalReason
{
    PurchasePayment = 0,
    OperatingExpense = 1,
    GeneralWithdrawal = 2,
}

public enum CashPaymentChannel
{
    Cash = 0,
    Card = 1,
    Transfer = 2,
}
