namespace DinaryPOS.Application.Abstractions.Printing;

public interface ISystemPrinterDiscovery
{
    Task<IReadOnlyList<string>> GetInstalledPrintersAsync(CancellationToken cancellationToken = default);
}
