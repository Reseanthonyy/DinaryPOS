using DinaryPOS.Domain.Common;

namespace DinaryPOS.Domain.Inventory;

public sealed class Supplier : AuditableEntity
{
    private Supplier()
    {
    }

    public string Name { get; private set; } = string.Empty;

    public string? ContactName { get; private set; }

    public string? Phone { get; private set; }

    public string? Email { get; private set; }

    public string? Notes { get; private set; }

    public static Result<Supplier> Create(
        string name,
        string? contactName,
        string? phone,
        string? email,
        string? notes,
        DateTimeOffset utcNow)
    {
        var cleanName = name?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(cleanName))
        {
            return Result.Failure<Supplier>(
                DomainError.Validation("Supplier.EmptyName", "El nombre del proveedor es obligatorio."));
        }

        if (cleanName.Length > 150)
        {
            return Result.Failure<Supplier>(
                DomainError.Validation("Supplier.NameTooLong", "El nombre del proveedor no puede exceder 150 caracteres."));
        }

        var supplier = new Supplier
        {
            Name = cleanName,
            ContactName = NormalizeOptional(contactName),
            Phone = NormalizeOptional(phone),
            Email = NormalizeOptional(email),
            Notes = NormalizeOptional(notes),
            CreatedAtUtc = utcNow,
            UpdatedAtUtc = utcNow,
        };

        return Result.Success(supplier);
    }

    public Result Update(
        string name,
        string? contactName,
        string? phone,
        string? email,
        string? notes,
        DateTimeOffset utcNow)
    {
        var cleanName = name?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(cleanName))
        {
            return Result.Failure(
                DomainError.Validation("Supplier.EmptyName", "El nombre del proveedor es obligatorio."));
        }

        if (cleanName.Length > 150)
        {
            return Result.Failure(
                DomainError.Validation("Supplier.NameTooLong", "El nombre del proveedor no puede exceder 150 caracteres."));
        }

        Name = cleanName;
        ContactName = NormalizeOptional(contactName);
        Phone = NormalizeOptional(phone);
        Email = NormalizeOptional(email);
        Notes = NormalizeOptional(notes);
        MarkUpdated(utcNow);
        return Result.Success();
    }

    private static string? NormalizeOptional(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
