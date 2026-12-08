namespace DinaryPOS.Domain.Expenses;

public enum ExpenseFrequency
{
    OneTime = 0,
    FixedMonthly = 1,
    VariableMonthly = 2,
}

public enum RecurrencePeriod
{
    Weekly = 0,
    Biweekly = 1,
    Monthly = 2,
    Bimonthly = 3,
    Annual = 4,
}
