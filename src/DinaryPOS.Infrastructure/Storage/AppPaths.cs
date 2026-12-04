namespace DinaryPOS.Infrastructure.Storage;

/// <summary>
/// Resolves cross-platform storage directories for Windows (%LOCALAPPDATA%\DinaryPOS)
/// and Linux (~/.local/share/DinaryPOS).
/// </summary>
public static class AppPaths
{
    public static string DataDirectory
    {
        get
        {
            var baseDir = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            var appDir = Path.Combine(baseDir, "DinaryPOS");
            Directory.CreateDirectory(appDir);
            return appDir;
        }
    }

    public static string DatabasePath => Path.Combine(DataDirectory, "dinarypos.db");

    public static string ImagesDirectory
    {
        get
        {
            var imagesDir = Path.Combine(DataDirectory, "images");
            Directory.CreateDirectory(imagesDir);
            return imagesDir;
        }
    }

    public static string LogsDirectory
    {
        get
        {
            var logsDir = Path.Combine(DataDirectory, "logs");
            Directory.CreateDirectory(logsDir);
            return logsDir;
        }
    }
}
