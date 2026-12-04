namespace DinaryPOS.Application.Modules.Inventory;

/// <summary>
/// Manages local persistence of product images inside the application data directory.
/// </summary>
public interface IProductImageStorage
{
    Task<string> SaveImageAsync(Guid productId, string sourceFilePath, CancellationToken cancellationToken = default);

    string? ResolveAbsolutePath(string? relativePath);

    void DeleteImage(string? relativePath);
}
