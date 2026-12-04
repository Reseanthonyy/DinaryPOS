using DinaryPOS.Domain.Common;

namespace DinaryPOS.Domain.Inventory;

public sealed class UnitOfMeasure : AuditableEntity
{
    private UnitOfMeasure()
    {
    }

    public string Name { get; private set; } = string.Empty;

    public string Symbol { get; private set; } = string.Empty;

    public bool IsDefault { get; private set; }

    public static Result<UnitOfMeasure> Create(
        string name,
        string symbol,
        bool isDefault,
        DateTimeOffset utcNow,
        Guid? explicitId = null)
    {
        var cleanName = name?.Trim() ?? string.Empty;
        var cleanSymbol = symbol?.Trim() ?? string.Empty;

        if (string.IsNullOrWhiteSpace(cleanName))
        {
            return Result.Failure<UnitOfMeasure>(
                DomainError.Validation("UnitOfMeasure.EmptyName", "El nombre de la unidad de medida es obligatorio."));
        }

        if (string.IsNullOrWhiteSpace(cleanSymbol))
        {
            return Result.Failure<UnitOfMeasure>(
                DomainError.Validation("UnitOfMeasure.EmptySymbol", "El símbolo de la unidad de medida es obligatorio."));
        }

        var unit = new UnitOfMeasure
        {
            Id = explicitId ?? Guid.CreateVersion7(),
            Name = cleanName,
            Symbol = cleanSymbol,
            IsDefault = isDefault,
            CreatedAtUtc = utcNow,
            UpdatedAtUtc = utcNow,
        };

        return Result.Success(unit);
    }
}
