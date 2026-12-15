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

    public string? Notes { get; private set; }

    public static Result<Customer> Create(
        string name,
        string? phone,
        string? email,
        DateTimeOffset utcNow,
        string? notes = null)
    {
        var validation = ValidateFields(name, phone, email, notes);
        if (validation.IsFailure)
        {
            return Result.Failure<Customer>(validation.Error);
        }

        var customer = new Customer
        {
            Name = name!.Trim(),
            Phone = NormalizeOptional(phone),
            Email = NormalizeOptional(email),
            Notes = NormalizeOptional(notes),
            CreatedAtUtc = utcNow,
            UpdatedAtUtc = utcNow,
        };

        return Result.Success(customer);
    }

    public Result Update(
        string name,
        string? phone,
        string? email,
        string? notes,
        DateTimeOffset utcNow)
    {
        var validation = ValidateFields(name, phone, email, notes);
        if (validation.IsFailure)
        {
            return validation;
        }

        Name = name!.Trim();
        Phone = NormalizeOptional(phone);
        Email = NormalizeOptional(email);
        Notes = NormalizeOptional(notes);
        UpdatedAtUtc = utcNow;
        return Result.Success();
    }

    public void Deactivate(DateTimeOffset utcNow)
    {
        IsActive = false;
        UpdatedAtUtc = utcNow;
    }

    private static Result ValidateFields(string? name, string? phone, string? email, string? notes)
    {
        var cleanName = name?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(cleanName))
        {
            return Result.Failure(
                DomainError.Validation("Customer.EmptyName", "El nombre del cliente es obligatorio."));
        }

        if (cleanName.Length > 150)
        {
            return Result.Failure(
                DomainError.Validation("Customer.NameTooLong", "El nombre del cliente no puede exceder 150 caracteres."));
        }

        var cleanPhone = NormalizeOptional(phone);
        if (cleanPhone is not null && cleanPhone.Length > 40)
        {
            return Result.Failure(
                DomainError.Validation("Customer.PhoneTooLong", "El teléfono no puede exceder 40 caracteres."));
        }

        var cleanEmail = NormalizeOptional(email);
        if (cleanEmail is not null && cleanEmail.Length > 150)
        {
            return Result.Failure(
                DomainError.Validation("Customer.EmailTooLong", "El correo no puede exceder 150 caracteres."));
        }

        var cleanNotes = NormalizeOptional(notes);
        if (cleanNotes is not null && cleanNotes.Length > 500)
        {
            return Result.Failure(
                DomainError.Validation("Customer.NotesTooLong", "Las notas no pueden exceder 500 caracteres."));
        }

        return Result.Success();
    }

    private static string? NormalizeOptional(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
