using DinaryPOS.Domain.Common;

namespace DinaryPOS.Domain.Expenses;

/// <summary>
/// Editable expense classification category (seeded with common categories at startup).
/// </summary>
public sealed class ExpenseCategory : AuditableEntity
{
    private ExpenseCategory()
    {
    }

    public string Name { get; private set; } = string.Empty;

    public bool IsSystem { get; private set; }

    public static Result<ExpenseCategory> Create(
        string name,
        DateTimeOffset utcNow,
        bool isSystem = false,
        Guid? explicitId = null)
    {
        var validation = ValidateName(name);
        if (validation.IsFailure)
        {
            return Result.Failure<ExpenseCategory>(validation.Error);
        }

        var category = new ExpenseCategory
        {
            Id = explicitId ?? Guid.CreateVersion7(),
            Name = validation.Value,
            IsSystem = isSystem,
            CreatedAtUtc = utcNow,
            UpdatedAtUtc = utcNow,
        };

        return Result.Success(category);
    }

    public Result Rename(string name, DateTimeOffset utcNow)
    {
        var validation = ValidateName(name);
        if (validation.IsFailure)
        {
            return Result.Failure(validation.Error);
        }

        Name = validation.Value;
        MarkUpdated(utcNow);
        return Result.Success();
    }

    private static Result<string> ValidateName(string? name)
    {
        var cleanName = name?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(cleanName))
        {
            return Result.Failure<string>(
                DomainError.Validation("ExpenseCategory.EmptyName", "El nombre de la categoría es obligatorio."));
        }

        if (cleanName.Length > 80)
        {
            return Result.Failure<string>(
                DomainError.Validation("ExpenseCategory.NameTooLong", "El nombre de la categoría no puede exceder 80 caracteres."));
        }

        return Result.Success(cleanName);
    }
}
