using DinaryPOS.Domain.Common;

namespace DinaryPOS.Domain.Inventory;

public sealed class SalesGroup : AuditableEntity
{
    private readonly List<SalesGroupProduct> _products = [];

    private SalesGroup()
    {
    }

    public string Name { get; private set; } = string.Empty;

    public string? ColorHex { get; private set; }

    public int DisplayOrder { get; private set; }

    public bool IsSystem { get; private set; }

    public IReadOnlyCollection<SalesGroupProduct> Products => _products.AsReadOnly();

    public static Result<SalesGroup> Create(
        string name,
        string? colorHex,
        int displayOrder,
        bool isSystem,
        DateTimeOffset utcNow,
        Guid? explicitId = null)
    {
        var cleanName = name?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(cleanName))
        {
            return Result.Failure<SalesGroup>(
                DomainError.Validation("SalesGroup.EmptyName", "El nombre del grupo de venta es obligatorio."));
        }

        if (cleanName.Length > 80)
        {
            return Result.Failure<SalesGroup>(
                DomainError.Validation("SalesGroup.NameTooLong", "El nombre del grupo de venta no puede exceder 80 caracteres."));
        }

        var group = new SalesGroup
        {
            Id = explicitId ?? Guid.CreateVersion7(),
            Name = cleanName,
            ColorHex = string.IsNullOrWhiteSpace(colorHex) ? null : colorHex.Trim(),
            DisplayOrder = displayOrder,
            IsSystem = isSystem,
            CreatedAtUtc = utcNow,
            UpdatedAtUtc = utcNow,
        };

        return Result.Success(group);
    }

    public Result Rename(string name, string? colorHex, int displayOrder, DateTimeOffset utcNow)
    {
        var cleanName = name?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(cleanName))
        {
            return Result.Failure(
                DomainError.Validation("SalesGroup.EmptyName", "El nombre del grupo de venta es obligatorio."));
        }

        if (cleanName.Length > 80)
        {
            return Result.Failure(
                DomainError.Validation("SalesGroup.NameTooLong", "El nombre del grupo de venta no puede exceder 80 caracteres."));
        }

        Name = cleanName;
        ColorHex = string.IsNullOrWhiteSpace(colorHex) ? null : colorHex.Trim();
        DisplayOrder = displayOrder;
        MarkUpdated(utcNow);
        return Result.Success();
    }
}
