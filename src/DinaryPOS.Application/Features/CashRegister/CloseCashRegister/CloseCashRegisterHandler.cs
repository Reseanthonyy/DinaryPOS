using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Domain.Common;

namespace DinaryPOS.Application.Features.CashRegister.CloseCashRegister;

public sealed record CloseCashRegisterRequest(
    Guid ShiftId,
    decimal CountedCash,
    decimal CountedCard = 0m,
    decimal CountedTransfer = 0m,
    string? ClosingNotes = null);

public sealed class CloseCashRegisterHandler
{
    private readonly ICashRegisterRepository _repository;
    private readonly TimeProvider _timeProvider;

    public CloseCashRegisterHandler(
        ICashRegisterRepository repository,
        TimeProvider timeProvider)
    {
        _repository = repository;
        _timeProvider = timeProvider;
    }

    public Task<Result<CashRegisterCutDetailDto>> HandleAsync(
        CloseCashRegisterRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        return _repository.CloseShiftAsync(
            new CloseCashRegisterCommand(
                request.ShiftId,
                request.CountedCash,
                request.CountedCard,
                request.CountedTransfer,
                request.ClosingNotes),
            _timeProvider.GetUtcNow(),
            cancellationToken);
    }
}
