using DinaryPOS.Domain.Common;

namespace DinaryPOS.Domain.Settings;

/// <summary>
/// Singleton store profile used in printed and exported tickets.
/// </summary>
public sealed class BusinessProfile : AuditableEntity
{
    public static readonly Guid SingletonId = new("11111111-1111-1111-1111-111111111111");

    public const int MaxBusinessNameLength = 150;
    public const int MaxTaxIdLength = 30;
    public const int MaxAddressLength = 300;
    public const int MaxPhoneLength = 40;
    public const int MaxTicketHeaderLength = 300;
    public const int MaxTicketFooterLength = 300;
    public const int MaxLogoRelativePathLength = 300;

    public const string DefaultBusinessName = "Mi Negocio";
    public const string DefaultTicketFooter = "¡Gracias por su compra!";

    private BusinessProfile()
    {
    }

    public string BusinessName { get; private set; } = DefaultBusinessName;

    public string? TaxId { get; private set; }

    public string? Address { get; private set; }

    public string? Phone { get; private set; }

    public string? TicketHeader { get; private set; }

    public string? TicketFooter { get; private set; }

    public string? LogoRelativePath { get; private set; }

    public static BusinessProfile CreateDefault(DateTimeOffset utcNow)
        => new()
        {
            Id = SingletonId,
            BusinessName = DefaultBusinessName,
            TicketFooter = DefaultTicketFooter,
            CreatedAtUtc = utcNow,
            UpdatedAtUtc = utcNow,
            IsActive = true,
        };

    public Result Update(
        string businessName,
        string? taxId,
        string? address,
        string? phone,
        string? ticketHeader,
        string? ticketFooter,
        string? logoRelativePath,
        DateTimeOffset utcNow)
    {
        var normalizedName = (businessName ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(normalizedName))
        {
            return Result.Failure(DomainError.Validation(
                "BusinessProfile.NameRequired",
                "El nombre comercial del negocio es obligatorio."));
        }

        if (normalizedName.Length > MaxBusinessNameLength)
        {
            return Result.Failure(DomainError.Validation(
                "BusinessProfile.NameTooLong",
                $"El nombre comercial no puede exceder {MaxBusinessNameLength} caracteres."));
        }

        var normalizedTaxId = NormalizeOptional(taxId);
        if (normalizedTaxId is not null && normalizedTaxId.Length > MaxTaxIdLength)
        {
            return Result.Failure(DomainError.Validation(
                "BusinessProfile.TaxIdTooLong",
                $"El RFC no puede exceder {MaxTaxIdLength} caracteres."));
        }

        var normalizedAddress = NormalizeOptional(address);
        if (normalizedAddress is not null && normalizedAddress.Length > MaxAddressLength)
        {
            return Result.Failure(DomainError.Validation(
                "BusinessProfile.AddressTooLong",
                $"La dirección no puede exceder {MaxAddressLength} caracteres."));
        }

        var normalizedPhone = NormalizeOptional(phone);
        if (normalizedPhone is not null && normalizedPhone.Length > MaxPhoneLength)
        {
            return Result.Failure(DomainError.Validation(
                "BusinessProfile.PhoneTooLong",
                $"El teléfono no puede exceder {MaxPhoneLength} caracteres."));
        }

        var normalizedHeader = NormalizeOptional(ticketHeader);
        if (normalizedHeader is not null && normalizedHeader.Length > MaxTicketHeaderLength)
        {
            return Result.Failure(DomainError.Validation(
                "BusinessProfile.HeaderTooLong",
                $"El encabezado del ticket no puede exceder {MaxTicketHeaderLength} caracteres."));
        }

        var normalizedFooter = NormalizeOptional(ticketFooter);
        if (normalizedFooter is not null && normalizedFooter.Length > MaxTicketFooterLength)
        {
            return Result.Failure(DomainError.Validation(
                "BusinessProfile.FooterTooLong",
                $"El pie de ticket no puede exceder {MaxTicketFooterLength} caracteres."));
        }

        var normalizedLogoPath = NormalizeOptional(logoRelativePath);
        if (normalizedLogoPath is not null && normalizedLogoPath.Length > MaxLogoRelativePathLength)
        {
            return Result.Failure(DomainError.Validation(
                "BusinessProfile.LogoPathTooLong",
                "La ruta del logotipo es demasiado larga."));
        }

        BusinessName = normalizedName;
        TaxId = normalizedTaxId;
        Address = normalizedAddress;
        Phone = normalizedPhone;
        TicketHeader = normalizedHeader;
        TicketFooter = normalizedFooter;
        LogoRelativePath = normalizedLogoPath;
        MarkUpdated(utcNow);

        return Result.Success();
    }

    private static string? NormalizeOptional(string? value)
    {
        var trimmed = value?.Trim();
        return string.IsNullOrEmpty(trimmed) ? null : trimmed;
    }
}
