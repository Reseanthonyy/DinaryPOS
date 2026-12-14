using DinaryPOS.Application.Features.SalesGroups.GetSalesGroups;
using DinaryPOS.Domain.Inventory;

namespace DinaryPOS.Application.Abstractions.Persistence;

public interface ISalesGroupRepository
{
    Task<IReadOnlyList<SalesGroupListItemDto>> GetListAsync(
        SalesGroupFilter filter,
        CancellationToken cancellationToken = default);

    Task<SalesGroup?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    Task<bool> NameExistsAsync(
        string name,
        Guid? excludeSalesGroupId = null,
        CancellationToken cancellationToken = default);

    Task<int> GetNextDisplayOrderAsync(CancellationToken cancellationToken = default);

    Task AddAsync(SalesGroup salesGroup, CancellationToken cancellationToken = default);

    Task UpdateAsync(SalesGroup salesGroup, CancellationToken cancellationToken = default);

    Task DeleteAsync(Guid id, CancellationToken cancellationToken = default);
}
