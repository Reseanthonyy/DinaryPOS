namespace DinaryPOS.Application.Features.Settings;

public sealed record BusinessProfileDto(
    string BusinessName,
    string? TaxId,
    string? Address,
    string? Phone,
    string? TicketHeader,
    string? TicketFooter,
    string? LogoRelativePath,
    string? LogoAbsolutePath);

public sealed record SaveBusinessProfileRequest(
    string BusinessName,
    string? TaxId,
    string? Address,
    string? Phone,
    string? TicketHeader,
    string? TicketFooter,
    string? NewLogoSourceFilePath = null,
    bool RemoveLogo = false);
