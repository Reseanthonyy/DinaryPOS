using DinaryPOS.Application.Abstractions.Persistence;

namespace DinaryPOS.Application.Features.SalesGroups.GetSalesGroups;

public sealed record SalesGroupFilter(string? SearchText = null);

public sealed record SalesGroupListItemDto(
    Guid Id,
    string Name,
    string? ColorHex,
    int DisplayOrder,
    bool IsSystem,
    int ProductCount);

public sealed class GetSalesGroupsHandler
{
    private readonly ISalesGroupRepository _repository;

    public GetSalesGroupsHandler(ISalesGroupRepository repository)
    {
        _repository = repository;
    }

    public Task<IReadOnlyList<SalesGroupListItemDto>> HandleAsync(
        SalesGroupFilter filter,
        CancellationToken cancellationToken = default)
        => _repository.GetListAsync(filter, cancellationToken);
}
