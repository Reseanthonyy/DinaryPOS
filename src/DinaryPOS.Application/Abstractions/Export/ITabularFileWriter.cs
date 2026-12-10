using DinaryPOS.Domain.Common;

namespace DinaryPOS.Application.Abstractions.Export;

public enum TabularExportFormat
{
    Xlsx = 0,
    Csv = 1,
}

public enum TabularCellKind
{
    Text = 0,
    Number = 1,
}

public readonly record struct TabularCell(
    string Value,
    TabularCellKind Kind = TabularCellKind.Text);

public sealed record TabularExportSheet(
    string Name,
    IReadOnlyList<string> Headers,
    IReadOnlyList<IReadOnlyList<TabularCell>> Rows);

public sealed record TabularExportDocument(
    string SheetName,
    IReadOnlyList<string> Headers,
    IReadOnlyList<IReadOnlyList<TabularCell>> Rows)
{
    public IReadOnlyList<TabularExportSheet>? AdditionalSheets { get; init; }
}

public interface ITabularFileWriter
{
    Task<Result> WriteFileAsync(
        string filePath,
        TabularExportFormat format,
        TabularExportDocument document,
        CancellationToken cancellationToken = default);
}
