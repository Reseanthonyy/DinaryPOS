using DinaryPOS.Domain.Common;

namespace DinaryPOS.Domain.CashRegister;

/// <summary>
/// Cash register shift ("turno / corte de caja") owned by one user until closed.
/// </summary>
public sealed class CashRegisterShift : Entity
{
    private readonly List<CashRegisterMovement> _movements = [];

    private CashRegisterShift()
    {
    }

    public long Folio { get; private set; }

    public Guid? UserId { get; private set; }

    public string? UserNameSnapshot { get; private set; }

    public DateTimeOffset OpenedAtUtc { get; private set; }

    public DateTimeOffset? ClosedAtUtc { get; private set; }

    public CashRegisterShiftStatus Status { get; private set; } = CashRegisterShiftStatus.Open;

    public decimal OpeningFund { get; private set; }

    public decimal? ExpectedCash { get; private set; }

    public decimal? ExpectedCard { get; private set; }

    public decimal? ExpectedTransfer { get; private set; }

    public decimal? CountedCash { get; private set; }

    public decimal? CountedCard { get; private set; }

    public decimal? CountedTransfer { get; private set; }

    public decimal? CashDifference { get; private set; }

    public decimal? CardDifference { get; private set; }

    public decimal? TransferDifference { get; private set; }

    public string? ClosingNotes { get; private set; }

    public IReadOnlyCollection<CashRegisterMovement> Movements => _movements.AsReadOnly();

    public string FolioDisplay => $"#CJ{Folio:D4}";

    public static Result<CashRegisterShift> Open(
        long folio,
        decimal openingFund,
        DateTimeOffset utcNow,
        Guid? userId = null,
        string? userNameSnapshot = null)
    {
        if (folio <= 0)
        {
            return Result.Failure<CashRegisterShift>(
                DomainError.Validation("CashRegister.InvalidFolio", "El folio de caja debe ser mayor a cero."));
        }

        var roundedOpeningFund = RoundCurrency(openingFund);
        if (roundedOpeningFund < 0m)
        {
            return Result.Failure<CashRegisterShift>(
                DomainError.Validation("CashRegister.NegativeOpeningFund", "El fondo inicial no puede ser negativo."));
        }

        var shift = new CashRegisterShift
        {
            Folio = folio,
            OpeningFund = roundedOpeningFund,
            OpenedAtUtc = utcNow,
            Status = CashRegisterShiftStatus.Open,
            UserId = userId,
            UserNameSnapshot = string.IsNullOrWhiteSpace(userNameSnapshot) ? null : userNameSnapshot.Trim(),
        };

        return Result.Success(shift);
    }

    public Result Close(
        decimal expectedCash,
        decimal expectedCard,
        decimal expectedTransfer,
        decimal countedCash,
        decimal countedCard,
        decimal countedTransfer,
        string? closingNotes,
        DateTimeOffset utcNow)
    {
        if (Status == CashRegisterShiftStatus.Closed)
        {
            return Result.Failure(
                DomainError.Conflict("CashRegister.AlreadyClosed", "Esta caja ya fue cerrada anteriormente."));
        }

        var roundedCountedCash = RoundCurrency(countedCash);
        var roundedCountedCard = RoundCurrency(countedCard);
        var roundedCountedTransfer = RoundCurrency(countedTransfer);

        if (roundedCountedCash < 0m || roundedCountedCard < 0m || roundedCountedTransfer < 0m)
        {
            return Result.Failure(
                DomainError.Validation("CashRegister.NegativeCounted", "Los montos contados en arqueo no pueden ser negativos."));
        }

        var cleanNotes = string.IsNullOrWhiteSpace(closingNotes) ? null : closingNotes.Trim();
        if (cleanNotes is not null && cleanNotes.Length > 500)
        {
            return Result.Failure(
                DomainError.Validation("CashRegister.NotesTooLong", "Las notas del corte no pueden exceder 500 caracteres."));
        }

        var roundedExpectedCash = RoundCurrency(expectedCash);
        var roundedExpectedCard = RoundCurrency(expectedCard);
        var roundedExpectedTransfer = RoundCurrency(expectedTransfer);

        ExpectedCash = roundedExpectedCash;
        ExpectedCard = roundedExpectedCard;
        ExpectedTransfer = roundedExpectedTransfer;
        CountedCash = roundedCountedCash;
        CountedCard = roundedCountedCard;
        CountedTransfer = roundedCountedTransfer;
        CashDifference = RoundCurrency(roundedCountedCash - roundedExpectedCash);
        CardDifference = RoundCurrency(roundedCountedCard - roundedExpectedCard);
        TransferDifference = RoundCurrency(roundedCountedTransfer - roundedExpectedTransfer);
        ClosingNotes = cleanNotes;
        ClosedAtUtc = utcNow;
        Status = CashRegisterShiftStatus.Closed;

        return Result.Success();
    }

    private static decimal RoundCurrency(decimal value)
        => Math.Round(value, 2, MidpointRounding.AwayFromZero);
}
