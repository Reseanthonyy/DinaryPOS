using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using DinaryPOS.Application.Abstractions.Printing;

namespace DinaryPOS.Infrastructure.Printing;

public sealed class OsRawPrinterTransport : IRawPrinterTransport
{
    public Task SendRawAsync(
        string printerName,
        byte[] payload,
        string documentName,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(printerName))
        {
            throw new InvalidOperationException("No se ha seleccionado ninguna impresora.");
        }

        ArgumentNullException.ThrowIfNull(payload);
        if (payload.Length == 0)
        {
            throw new InvalidOperationException("El documento de impresión está vacío.");
        }

        if (OperatingSystem.IsWindows())
        {
            return Task.Run(() =>
            {
                if (OperatingSystem.IsWindows())
                {
                    SendWindowsRaw(printerName, payload, documentName);
                }
            }, cancellationToken);
        }

        if (OperatingSystem.IsLinux())
        {
            return SendLinuxCupsRawAsync(printerName, payload, documentName, cancellationToken);
        }

        throw new PlatformNotSupportedException("La impresión térmica directa solo está disponible en Windows y Linux.");
    }

    private static async Task SendLinuxCupsRawAsync(
        string printerName,
        byte[] payload,
        string documentName,
        CancellationToken cancellationToken)
    {
        var tempFile = Path.Combine(Path.GetTempPath(), $"dinarypos_ticket_{Guid.NewGuid():N}.bin");
        try
        {
            await File.WriteAllBytesAsync(tempFile, payload, cancellationToken);

            var startInfo = new ProcessStartInfo
            {
                FileName = "lp",
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            };
            startInfo.ArgumentList.Add("-d");
            startInfo.ArgumentList.Add(printerName);
            startInfo.ArgumentList.Add("-o");
            startInfo.ArgumentList.Add("raw");
            startInfo.ArgumentList.Add("-t");
            startInfo.ArgumentList.Add(string.IsNullOrWhiteSpace(documentName) ? "DinaryPOS Ticket" : documentName);
            startInfo.ArgumentList.Add(tempFile);

            using var process = Process.Start(startInfo)
                ?? throw new InvalidOperationException("No se pudo iniciar el comando de impresión CUPS (lp).");

            var errorOutput = await process.StandardError.ReadToEndAsync(cancellationToken);
            await process.WaitForExitAsync(cancellationToken);

            if (process.ExitCode != 0)
            {
                var detail = string.IsNullOrWhiteSpace(errorOutput)
                    ? $"Código de salida {process.ExitCode}."
                    : errorOutput.Trim();
                throw new IOException($"No se pudo enviar el ticket a la impresora '{printerName}'. {detail}");
            }
        }
        catch (Win32Exception ex)
        {
            throw new IOException("No se encontró el servicio de impresión CUPS (lp) en este equipo Linux.", ex);
        }
        finally
        {
            try
            {
                if (File.Exists(tempFile))
                {
                    File.Delete(tempFile);
                }
            }
            catch (IOException)
            {
                // Best-effort temp cleanup
            }
        }
    }

    [SupportedOSPlatform("windows")]
    private static void SendWindowsRaw(string printerName, byte[] payload, string documentName)
    {
        if (!OpenPrinterW(printerName.Normalize(), out var printerHandle, IntPtr.Zero))
        {
            var err = Marshal.GetLastWin32Error();
            throw new IOException($"No se pudo abrir la impresora '{printerName}' (error Win32 {err}).");
        }

        try
        {
            var docInfo = new DocInfo
            {
                DocName = string.IsNullOrWhiteSpace(documentName) ? "DinaryPOS Ticket" : documentName,
                DataType = "RAW",
            };

            if (!StartDocPrinterW(printerHandle, 1, ref docInfo))
            {
                var err = Marshal.GetLastWin32Error();
                throw new IOException($"No se pudo iniciar el trabajo de impresión en '{printerName}' (error Win32 {err}).");
            }

            try
            {
                if (!StartPagePrinter(printerHandle))
                {
                    var err = Marshal.GetLastWin32Error();
                    throw new IOException($"No se pudo iniciar la página en '{printerName}' (error Win32 {err}).");
                }

                try
                {
                    var unmanagedBytes = Marshal.AllocCoTaskMem(payload.Length);
                    try
                    {
                        Marshal.Copy(payload, 0, unmanagedBytes, payload.Length);
                        if (!WritePrinter(printerHandle, unmanagedBytes, payload.Length, out var written) || written <= 0)
                        {
                            var err = Marshal.GetLastWin32Error();
                            throw new IOException($"No se pudieron escribir datos en '{printerName}' (error Win32 {err}).");
                        }
                    }
                    finally
                    {
                        Marshal.FreeCoTaskMem(unmanagedBytes);
                    }
                }
                finally
                {
                    _ = EndPagePrinter(printerHandle);
                }
            }
            finally
            {
                _ = EndDocPrinter(printerHandle);
            }
        }
        finally
        {
            _ = ClosePrinter(printerHandle);
        }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DocInfo
    {
        public string DocName;
        public string? OutputFile;
        public string DataType;
    }

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("winspool.drv", EntryPoint = "OpenPrinterW", SetLastError = true, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool OpenPrinterW(string pPrinterName, out IntPtr phPrinter, IntPtr pDefault);

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("winspool.drv", EntryPoint = "ClosePrinter", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ClosePrinter(IntPtr hPrinter);

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("winspool.drv", EntryPoint = "StartDocPrinterW", SetLastError = true, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool StartDocPrinterW(IntPtr hPrinter, int level, [In] ref DocInfo pDocInfo);

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("winspool.drv", EntryPoint = "EndDocPrinter", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EndDocPrinter(IntPtr hPrinter);

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("winspool.drv", EntryPoint = "StartPagePrinter", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool StartPagePrinter(IntPtr hPrinter);

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("winspool.drv", EntryPoint = "EndPagePrinter", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EndPagePrinter(IntPtr hPrinter);

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("winspool.drv", EntryPoint = "WritePrinter", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool WritePrinter(IntPtr hPrinter, IntPtr pBytes, int dwCount, out int dwWritten);
}
