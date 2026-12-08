using DinaryPOS.Application.Features.Inventory.ImportProducts;
using DinaryPOS.Domain.Common;

namespace DinaryPOS.Application.Abstractions.Import;

public sealed record TabularSheetData(
    string Name,
    IReadOnlyList<IReadOnlyList<string>> Rows);

public sealed record TabularWorkbookData(
    string FileName,
    IReadOnlyList<TabularSheetData> Sheets);

public interface ITabularFileReader
{
    Task<Result<TabularWorkbookData>> ReadFileAsync(
        string filePath,
        IProgress<CatalogImportProgress>? progress = null,
        CancellationToken cancellationToken = default);
}
