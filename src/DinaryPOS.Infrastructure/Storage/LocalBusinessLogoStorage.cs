using DinaryPOS.Application.Abstractions.Storage;

namespace DinaryPOS.Infrastructure.Storage;

public sealed class LocalBusinessLogoStorage : IBusinessLogoStorage
{
    private readonly string _baseDataDirectory;

    public LocalBusinessLogoStorage(string? baseDataDirectory = null)
    {
        _baseDataDirectory = baseDataDirectory ?? AppPaths.DataDirectory;
    }

    public async Task<string> SaveLogoAsync(
        string sourceFilePath,
        CancellationToken cancellationToken = default)
    {
        if (!File.Exists(sourceFilePath))
        {
            throw new FileNotFoundException("El archivo de logotipo seleccionado no existe.", sourceFilePath);
        }

        var brandingDir = Path.Combine(_baseDataDirectory, "branding");
        Directory.CreateDirectory(brandingDir);

        var extension = Path.GetExtension(sourceFilePath);
        if (string.IsNullOrWhiteSpace(extension))
        {
            extension = ".png";
        }

        var fileName = $"logo_{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}{extension.ToLowerInvariant()}";
        var relativePath = Path.Combine("branding", fileName);
        var destinationPath = Path.Combine(_baseDataDirectory, relativePath);

        await using var source = File.OpenRead(sourceFilePath);
        await using var destination = File.Create(destinationPath);
        await source.CopyToAsync(destination, cancellationToken);

        return relativePath.Replace('\\', '/');
    }

    public string? ResolveAbsolutePath(string? relativePath)
    {
        if (string.IsNullOrWhiteSpace(relativePath))
        {
            return null;
        }

        var normalized = relativePath.Replace('/', Path.DirectorySeparatorChar);
        var fullPath = Path.Combine(_baseDataDirectory, normalized);
        return File.Exists(fullPath) ? fullPath : null;
    }

    public void DeleteLogo(string? relativePath)
    {
        var fullPath = ResolveAbsolutePath(relativePath);
        if (fullPath is null)
        {
            return;
        }

        try
        {
            File.Delete(fullPath);
        }
        catch (IOException)
        {
            // Ignore transient file locks (e.g. preview image still open in UI)
        }
    }
}
