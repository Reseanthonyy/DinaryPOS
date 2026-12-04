using DinaryPOS.Domain.Common;

namespace DinaryPOS.Domain.Inventory;

public sealed class Category : AuditableEntity
{
    private Category()
    {
    }

    public string Name { get; private set; } = string.Empty;

    public string? Description { get; private set; }

    public static Result<Category> Create(string name, string? description, DateTimeOffset utcNow)
    {
        var cleanName = name?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(cleanName))
        {
            return Result.Failure<Category>(
                DomainError.Validation("Category.EmptyName", "El nombre de la categoría es obligatorio."));
        }

        if (cleanName.Length > 100)
        {
            return Result.Failure<Category>(
                DomainError.Validation("Category.NameTooLong", "El nombre de la categoría no puede exceder 100 caracteres."));
        }

        var category = new Category
        {
            Name = cleanName,
            Description = NormalizeOptional(description),
            CreatedAtUtc = utcNow,
            UpdatedAtUtc = utcNow,
        };

        return Result.Success(category);
    }

    public Result Update(string name, string? description, DateTimeOffset utcNow)
    {
        var cleanName = name?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(cleanName))
        {
            return Result.Failure(
                DomainError.Validation("Category.EmptyName", "El nombre de la categoría es obligatorio."));
        }

        if (cleanName.Length > 100)
        {
            return Result.Failure(
                DomainError.Validation("Category.NameTooLong", "El nombre de la categoría no puede exceder 100 caracteres."));
        }

        Name = cleanName;
        Description = NormalizeOptional(description);
        MarkUpdated(utcNow);
        return Result.Success();
    }

    private static string? NormalizeOptional(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
