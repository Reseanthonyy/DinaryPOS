using DinaryPOS.Domain.Common;

namespace DinaryPOS.Domain.Sales;

/// <summary>
/// Lightweight customer directory record assignable to point-of-sale tickets.
/// </summary>
public sealed class Customer : AuditableEntity
{
    private Customer()
    {
    }

    public string Name { get; private set; } = string.Empty;

    public string? Phone { get; private set; }

    public string? Email { get; private set; }

    public static Result<Customer> Create(
        string name,
        string? phone,
        string? email,
        DateTimeOffset utcNow)
    {
        var cleanName = name?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(cleanName))
        {
            return Result.Failure<Customer>(
                DomainError.Validation("Customer.EmptyName", "El nombre del cliente es obligatorio."));
        }

        if (cleanName.Length > 150)
        {
            return Result.Failure<Customer>(
                DomainError.Validation("Customer.NameTooLong", "El nombre del cliente no puede exceder 150 caracteres."));
        }

        var customer = new Customer
        {
            Name = cleanName,
            Phone = NormalizeOptional(phone),
            Email = NormalizeOptional(email),
            CreatedAtUtc = utcNow,
            UpdatedAtUtc = utcNow,
        };

        return Result.Success(customer);
    }

    private static string? NormalizeOptional(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
