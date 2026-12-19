namespace DinaryPOS.Application.Abstractions.Storage;

public interface IBusinessLogoStorage
{
    Task<string> SaveLogoAsync(string sourceFilePath, CancellationToken cancellationToken = default);

    string? ResolveAbsolutePath(string? relativePath);

    void DeleteLogo(string? relativePath);
}
