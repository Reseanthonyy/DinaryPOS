using DinaryPOS.Application.Abstractions.Storage;

namespace DinaryPOS.Infrastructure.Storage;

public sealed class LocalProductImageStorage : IProductImageStorage
{
    private readonly string _baseDataDirectory;

    public LocalProductImageStorage(string? baseDataDirectory = null)
    {
        _baseDataDirectory = baseDataDirectory ?? AppPaths.DataDirectory;
    }

    public async Task<string> SaveImageAsync(
        Guid productId,
        string sourceFilePath,
        CancellationToken cancellationToken = default)
    {
        if (!File.Exists(sourceFilePath))
        {
            throw new FileNotFoundException("El archivo de imagen seleccionado no existe.", sourceFilePath);
        }

        var imagesDir = Path.Combine(_baseDataDirectory, "images");
        Directory.CreateDirectory(imagesDir);

        var extension = Path.GetExtension(sourceFilePath);
        if (string.IsNullOrWhiteSpace(extension))
        {
            extension = ".png";
        }

        // Include a short unique suffix so Avalonia image bindings refresh immediately on replacement
        var fileName = $"{productId:N}_{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}{extension.ToLowerInvariant()}";
        var relativePath = Path.Combine("images", fileName);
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

    public void DeleteImage(string? relativePath)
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
            // Ignore transient file locks (e.g. thumbnail still open in UI)
        }
    }
}
