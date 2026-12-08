namespace DinaryPOS.Domain.Shrinkage;

/// <summary>
/// Pure stock deduction and rounding helpers for inventory shrinkage.
/// </summary>
public static class ShrinkageStockCalculator
{
    public static decimal RoundQuantity(decimal value)
        => Math.Round(value, 4, MidpointRounding.AwayFromZero);

    public static decimal RoundCurrency(decimal value)
        => Math.Round(value, 2, MidpointRounding.AwayFromZero);

    /// <summary>
    /// Computes how many units are actually deducted from stock on completion,
    /// flooring stock at zero without adding phantom stock if stock was already negative.
    /// </summary>
    public static decimal ComputeStockDeduction(decimal currentStock, decimal shrinkageQuantity)
    {
        if (shrinkageQuantity <= 0m || currentStock <= 0m)
        {
            return 0m;
        }

        return RoundQuantity(Math.Min(currentStock, shrinkageQuantity));
    }
}
