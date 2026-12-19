using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using DinaryPOS.Application.Abstractions.Printing;

namespace DinaryPOS.Infrastructure.Printing;

public sealed class SystemPrinterDiscovery : ISystemPrinterDiscovery
{
    public async Task<IReadOnlyList<string>> GetInstalledPrintersAsync(CancellationToken cancellationToken = default)
    {
        if (OperatingSystem.IsWindows())
        {
            return await Task.Run(GetWindowsPrinters, cancellationToken);
        }

        if (OperatingSystem.IsLinux())
        {
            return await GetLinuxCupsPrintersAsync(cancellationToken);
        }

        return [];
    }

    private static async Task<IReadOnlyList<string>> GetLinuxCupsPrintersAsync(CancellationToken cancellationToken)
    {
        try
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = "lpstat",
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            };
            startInfo.ArgumentList.Add("-a");

            using var process = Process.Start(startInfo);
            if (process is null)
            {
                return [];
            }

            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(5));

            var output = await process.StandardOutput.ReadToEndAsync(timeoutCts.Token);
            await process.WaitForExitAsync(timeoutCts.Token);

            if (process.ExitCode != 0 || string.IsNullOrWhiteSpace(output))
            {
                return [];
            }

            var printers = new List<string>();
            foreach (var rawLine in output.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
            {
                var spaceIdx = rawLine.IndexOf(' ');
                var name = (spaceIdx > 0 ? rawLine[..spaceIdx] : rawLine).Trim();
                if (!string.IsNullOrWhiteSpace(name))
                {
                    printers.Add(name);
                }
            }

            return printers
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(p => p, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
        catch (Exception ex) when (ex is Win32Exception or IOException or OperationCanceledException)
        {
            return [];
        }
    }

    [SupportedOSPlatform("windows")]
    private static IReadOnlyList<string> GetWindowsPrinters()
    {
        const uint PrinterEnumLocal = 0x00000002;
        const uint PrinterEnumConnections = 0x00000004;
        const uint Flags = PrinterEnumLocal | PrinterEnumConnections;
        const uint Level = 4;

        uint needed = 0;
        uint returned = 0;

        _ = EnumPrintersW(Flags, null, Level, IntPtr.Zero, 0, out needed, out returned);
        if (needed == 0)
        {
            return [];
        }

        var buffer = Marshal.AllocHGlobal((int)needed);
        try
        {
            if (!EnumPrintersW(Flags, null, Level, buffer, needed, out needed, out returned))
            {
                return [];
            }

            var structSize = Marshal.SizeOf<PrinterInfo4>();
            var printers = new List<string>((int)returned);
            for (var i = 0; i < returned; i++)
            {
                var ptr = IntPtr.Add(buffer, i * structSize);
                var info = Marshal.PtrToStructure<PrinterInfo4>(ptr);
                if (!string.IsNullOrWhiteSpace(info.PrinterName))
                {
                    printers.Add(info.PrinterName.Trim());
                }
            }

            return printers
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(p => p, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct PrinterInfo4
    {
        public string PrinterName;
        public string ServerName;
        public uint Attributes;
    }

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("winspool.drv", EntryPoint = "EnumPrintersW", SetLastError = true, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumPrintersW(
        uint flags,
        string? name,
        uint level,
        IntPtr pPrinterEnum,
        uint cbBuf,
        out uint pcbNeeded,
        out uint pcReturned);
}
