using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Application.Common.Pagination;
using DinaryPOS.Application.Features.CashRegister;
using DinaryPOS.Domain.CashRegister;
using DinaryPOS.Domain.Common;
using DinaryPOS.Domain.Expenses;
using DinaryPOS.Domain.Purchases;
using Microsoft.EntityFrameworkCore;

namespace DinaryPOS.Infrastructure.Persistence.Repositories;

internal sealed class CashRegisterRepository : ICashRegisterRepository
{
    private readonly IDbContextFactory<DinaryPosDbContext> _dbContextFactory;

    public CashRegisterRepository(IDbContextFactory<DinaryPosDbContext> dbContextFactory)
    {
        _dbContextFactory = dbContextFactory;
    }

    public Task<ActiveCashRegisterDto?> GetActiveShiftForUserAsync(
        Guid? userId,
        CancellationToken cancellationToken = default)
        => Task.Run<ActiveCashRegisterDto?>(async () =>
        {
            await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

            var shift = await FindOpenShiftQuery(db, userId)
                .OrderByDescending(s => s.OpenedAtUtc)
                .FirstOrDefaultAsync(cancellationToken);

            if (shift is null)
            {
                return null;
            }

            var breakdown = await ComputeLiveBreakdownAsync(db, shift, cancellationToken);
            return new ActiveCashRegisterDto(
                ShiftId: shift.Id,
                Folio: shift.Folio,
                FolioDisplay: shift.FolioDisplay,
                OpenedAtUtc: shift.OpenedAtUtc,
                UserId: shift.UserId,
                UserName: shift.UserNameSnapshot,
                OpeningFund: shift.OpeningFund,
                CurrentAvailableCash: breakdown.ExpectedTotal.Cash,
                ExpectedCard: breakdown.ExpectedTotal.Card,
                ExpectedTransfer: breakdown.ExpectedTotal.Transfer);
        }, cancellationToken);

    public Task<Result<ActiveCashRegisterDto>> OpenShiftAsync(
        decimal openingFund,
        DateTimeOffset utcNow,
        Guid? userId,
        string? userNameSnapshot,
        CancellationToken cancellationToken = default)
        => Task.Run(async () =>
        {
            await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

            var alreadyOpen = await FindOpenShiftQuery(db, userId)
                .AnyAsync(cancellationToken);

            if (alreadyOpen)
            {
                return Result.Failure<ActiveCashRegisterDto>(
                    DomainError.Conflict(
                        "CashRegister.AlreadyOpen",
                        "El usuario ya tiene una caja abierta. Cierra tu corte actual antes de abrir uno nuevo."));
            }

            var maxFolio = await db.CashRegisterShifts
                .AsNoTracking()
                .Select(s => (long?)s.Folio)
                .MaxAsync(cancellationToken);
            var nextFolio = (maxFolio ?? 0L) + 1L;

            var openResult = CashRegisterShift.Open(nextFolio, openingFund, utcNow, userId, userNameSnapshot);
            if (openResult.IsFailure)
            {
                return Result.Failure<ActiveCashRegisterDto>(openResult.Error);
            }

            var shift = openResult.Value;
            db.CashRegisterShifts.Add(shift);
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            return Result.Success(new ActiveCashRegisterDto(
                ShiftId: shift.Id,
                Folio: shift.Folio,
                FolioDisplay: shift.FolioDisplay,
                OpenedAtUtc: shift.OpenedAtUtc,
                UserId: shift.UserId,
                UserName: shift.UserNameSnapshot,
                OpeningFund: shift.OpeningFund,
                CurrentAvailableCash: shift.OpeningFund,
                ExpectedCard: 0m,
                ExpectedTransfer: 0m));
        }, cancellationToken);

    public Task<Result<CashRegisterMovementDto>> DepositCashAsync(
        Guid shiftId,
        decimal amount,
        string concept,
        string? notes,
        DateTimeOffset utcNow,
        Guid? userId,
        string? userNameSnapshot,
        CancellationToken cancellationToken = default)
        => Task.Run(async () =>
        {
            await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

            var shift = await db.CashRegisterShifts
                .AsNoTracking()
                .FirstOrDefaultAsync(s => s.Id == shiftId, cancellationToken);

            if (shift is null)
            {
                return Result.Failure<CashRegisterMovementDto>(
                    DomainError.NotFound("CashRegister.NotFound", "No se encontró la caja seleccionada."));
            }

            if (shift.Status != CashRegisterShiftStatus.Open)
            {
                return Result.Failure<CashRegisterMovementDto>(
                    DomainError.Conflict("CashRegister.AlreadyClosed", "No se pueden registrar depósitos en una caja cerrada."));
            }

            var effectiveConcept = string.IsNullOrWhiteSpace(concept)
                ? "Depósito de efectivo en caja"
                : concept;

            var movementResult = CashRegisterMovement.CreateDeposit(
                shiftId: shift.Id,
                amount: amount,
                concept: effectiveConcept,
                notes: notes,
                utcNow: utcNow,
                userId: userId,
                userNameSnapshot: userNameSnapshot);

            if (movementResult.IsFailure)
            {
                return Result.Failure<CashRegisterMovementDto>(movementResult.Error);
            }

            var movement = movementResult.Value;
            db.CashRegisterMovements.Add(movement);
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            return Result.Success(MapMovement(movement));
        }, cancellationToken);

    public Task<Result<CashRegisterMovementDto>> WithdrawCashAsync(
        WithdrawCashCommand command,
        DateTimeOffset utcNow,
        CancellationToken cancellationToken = default)
        => Task.Run(async () =>
        {
            await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

            var shift = await db.CashRegisterShifts
                .AsNoTracking()
                .FirstOrDefaultAsync(s => s.Id == command.ShiftId, cancellationToken);

            if (shift is null)
            {
                return Result.Failure<CashRegisterMovementDto>(
                    DomainError.NotFound("CashRegister.NotFound", "No se encontró la caja seleccionada."));
            }

            if (shift.Status != CashRegisterShiftStatus.Open)
            {
                return Result.Failure<CashRegisterMovementDto>(
                    DomainError.Conflict("CashRegister.AlreadyClosed", "No se pueden registrar retiros en una caja cerrada."));
            }

            var breakdown = await ComputeLiveBreakdownAsync(db, shift, cancellationToken);
            var availableCash = breakdown.ExpectedTotal.Cash;

            decimal effectiveAmount;
            string effectiveConcept;
            Guid? purchaseId = null;
            string? purchaseFolioSnapshot = null;
            string? expenseCategoryNameSnapshot = null;
            Expense? createdExpense = null;

            switch (command.Reason)
            {
                case CashWithdrawalReason.PurchasePayment:
                    if (!command.PurchaseId.HasValue || command.PurchaseId.Value == Guid.Empty)
                    {
                        return Result.Failure<CashRegisterMovementDto>(
                            DomainError.Validation("CashRegister.MissingPurchase", "Selecciona la compra concluida que vas a pagar."));
                    }

                    var purchase = await db.Purchases
                        .AsNoTracking()
                        .FirstOrDefaultAsync(p => p.Id == command.PurchaseId.Value, cancellationToken);

                    if (purchase is null || purchase.Status != PurchaseStatus.Completed)
                    {
                        return Result.Failure<CashRegisterMovementDto>(
                            DomainError.NotFound("CashRegister.PurchaseNotFound", "La compra seleccionada no existe o no está concluida."));
                    }

                    if (purchase.Total <= 0m)
                    {
                        return Result.Failure<CashRegisterMovementDto>(
                            DomainError.Validation("CashRegister.ZeroPurchaseTotal", "La compra seleccionada tiene total $0.00 y no requiere retiro de efectivo."));
                    }

                    var alreadyPaid = await db.CashRegisterMovements
                        .AsNoTracking()
                        .AnyAsync(m => m.PurchaseId == purchase.Id, cancellationToken);

                    if (alreadyPaid)
                    {
                        return Result.Failure<CashRegisterMovementDto>(
                            DomainError.Conflict(
                                "CashRegister.PurchaseAlreadyPaid",
                                $"La compra {purchase.FolioDisplay} ya fue liquidada desde caja anteriormente."));
                    }

                    effectiveAmount = purchase.Total;
                    purchaseId = purchase.Id;
                    purchaseFolioSnapshot = purchase.FolioDisplay;
                    effectiveConcept = string.IsNullOrWhiteSpace(purchase.SupplierNameSnapshot)
                        ? $"Pago de compra {purchase.FolioDisplay}"
                        : $"Pago de compra {purchase.FolioDisplay} · {purchase.SupplierNameSnapshot}";
                    break;

                case CashWithdrawalReason.OperatingExpense:
                    effectiveAmount = RoundCurrency(command.Amount);
                    effectiveConcept = command.Concept?.Trim() ?? string.Empty;

                    if (command.ExpenseCategoryId.HasValue)
                    {
                        var category = await db.ExpenseCategories
                            .AsNoTracking()
                            .Where(c => c.Id == command.ExpenseCategoryId.Value)
                            .Select(c => new { c.Id, c.Name })
                            .FirstOrDefaultAsync(cancellationToken);

                        if (category is null)
                        {
                            return Result.Failure<CashRegisterMovementDto>(
                                DomainError.NotFound("ExpenseCategory.NotFound", "La categoría de gasto seleccionada ya no existe."));
                        }

                        expenseCategoryNameSnapshot = category.Name;
                    }

                    break;

                default:
                    effectiveAmount = RoundCurrency(command.Amount);
                    effectiveConcept = string.IsNullOrWhiteSpace(command.Concept)
                        ? "Retiro parcial de efectivo"
                        : command.Concept.Trim();
                    break;
            }

            if (effectiveAmount <= 0m)
            {
                return Result.Failure<CashRegisterMovementDto>(
                    DomainError.Validation("CashRegister.InvalidAmount", "El importe del retiro debe ser mayor a cero."));
            }

            if (effectiveAmount > availableCash)
            {
                return Result.Failure<CashRegisterMovementDto>(
                    DomainError.Validation(
                        "CashRegister.InsufficientCash",
                        $"Efectivo insuficiente en caja (${availableCash:N2} disponibles). Agrega efectivo al fondo de caja antes de retirar ${effectiveAmount:N2}."));
            }

            var movementResult = CashRegisterMovement.CreateWithdrawal(
                shiftId: shift.Id,
                reason: command.Reason,
                amount: effectiveAmount,
                concept: effectiveConcept,
                notes: command.Notes,
                utcNow: utcNow,
                userId: command.UserId,
                userNameSnapshot: command.UserNameSnapshot,
                purchaseId: purchaseId,
                purchaseFolioSnapshot: purchaseFolioSnapshot,
                expenseId: null,
                expenseCategoryNameSnapshot: expenseCategoryNameSnapshot);

            if (movementResult.IsFailure)
            {
                return Result.Failure<CashRegisterMovementDto>(movementResult.Error);
            }

            var movement = movementResult.Value;

            if (command.Reason == CashWithdrawalReason.OperatingExpense)
            {
                var expenseResult = Expense.Create(
                    concept: movement.Concept,
                    expenseCategoryId: command.ExpenseCategoryId,
                    amount: movement.Amount,
                    expenseDate: command.LocalDate,
                    notes: movement.Notes,
                    utcNow: utcNow,
                    userId: command.UserId,
                    userNameSnapshot: command.UserNameSnapshot,
                    cashRegisterMovementId: movement.Id,
                    cashRegisterFolioSnapshot: shift.FolioDisplay);

                if (expenseResult.IsFailure)
                {
                    return Result.Failure<CashRegisterMovementDto>(expenseResult.Error);
                }

                createdExpense = expenseResult.Value;
                movement.LinkExpense(createdExpense.Id);
                db.Expenses.Add(createdExpense);
            }

            db.CashRegisterMovements.Add(movement);
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            return Result.Success(MapMovement(movement));
        }, cancellationToken);

    public Task<Result<CashRegisterCutDetailDto>> CloseShiftAsync(
        CloseCashRegisterCommand command,
        DateTimeOffset utcNow,
        CancellationToken cancellationToken = default)
        => Task.Run(async () =>
        {
            await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

            var shift = await db.CashRegisterShifts
                .FirstOrDefaultAsync(s => s.Id == command.ShiftId, cancellationToken);

            if (shift is null)
            {
                return Result.Failure<CashRegisterCutDetailDto>(
                    DomainError.NotFound("CashRegister.NotFound", "No se encontró la caja seleccionada."));
            }

            var breakdown = await ComputeLiveBreakdownAsync(db, shift, cancellationToken);

            var closeResult = shift.Close(
                expectedCash: breakdown.ExpectedTotal.Cash,
                expectedCard: breakdown.ExpectedTotal.Card,
                expectedTransfer: breakdown.ExpectedTotal.Transfer,
                countedCash: command.CountedCash,
                countedCard: command.CountedCard,
                countedTransfer: command.CountedTransfer,
                closingNotes: command.ClosingNotes,
                utcNow: utcNow);

            if (closeResult.IsFailure)
            {
                return Result.Failure<CashRegisterCutDetailDto>(closeResult.Error);
            }

            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            return Result.Success(BuildDetailDto(shift, breakdown));
        }, cancellationToken);

    public Task<IReadOnlyList<CashRegisterCutListItemDto>> GetOpenShiftsAsync(
        CancellationToken cancellationToken = default)
        => Task.Run<IReadOnlyList<CashRegisterCutListItemDto>>(async () =>
        {
            await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

            var shifts = await db.CashRegisterShifts
                .AsNoTracking()
                .Where(s => s.Status == CashRegisterShiftStatus.Open)
                .OrderByDescending(s => s.OpenedAtUtc)
                .ThenByDescending(s => s.Folio)
                .ToListAsync(cancellationToken);

            if (shifts.Count == 0)
            {
                return [];
            }

            var list = new List<CashRegisterCutListItemDto>(shifts.Count);
            foreach (var shift in shifts)
            {
                var breakdown = await ComputeLiveBreakdownAsync(db, shift, cancellationToken);
                list.Add(new CashRegisterCutListItemDto(
                    ShiftId: shift.Id,
                    Folio: shift.Folio,
                    FolioDisplay: shift.FolioDisplay,
                    OpenedAtUtc: shift.OpenedAtUtc,
                    ClosedAtUtc: shift.ClosedAtUtc,
                    Status: shift.Status,
                    UserId: shift.UserId,
                    UserName: shift.UserNameSnapshot,
                    OpeningFund: shift.OpeningFund,
                    Expected: breakdown.ExpectedTotal,
                    Counted: null,
                    Difference: null));
            }

            return list;
        }, cancellationToken);

    public Task<PagedResult<CashRegisterCutListItemDto>> GetClosedShiftsPageAsync(
        PageRequest pageRequest,
        CancellationToken cancellationToken = default)
        => Task.Run(async () =>
        {
            await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

            var baseQuery = db.CashRegisterShifts
                .AsNoTracking()
                .Where(s => s.Status == CashRegisterShiftStatus.Closed);

            var totalCount = await baseQuery.CountAsync(cancellationToken);
            var pageSize = pageRequest.NormalizedPageSize;
            var totalPages = pageSize is > 0 && totalCount > 0
                ? (int)Math.Ceiling(totalCount / (double)pageSize.Value)
                : 1;
            var clampedPage = Math.Clamp(pageRequest.NormalizedPageNumber, 1, totalPages);

            if (totalCount == 0)
            {
                return new PagedResult<CashRegisterCutListItemDto>([], 0, clampedPage, pageSize);
            }

            IQueryable<CashRegisterShift> pagedQuery = baseQuery
                .OrderByDescending(s => s.ClosedAtUtc)
                .ThenByDescending(s => s.Folio);

            if (pageSize is > 0)
            {
                pagedQuery = pagedQuery
                    .Skip((clampedPage - 1) * pageSize.Value)
                    .Take(pageSize.Value);
            }

            var shifts = await pagedQuery.ToListAsync(cancellationToken);
            var rows = shifts.Select(s => new CashRegisterCutListItemDto(
                ShiftId: s.Id,
                Folio: s.Folio,
                FolioDisplay: s.FolioDisplay,
                OpenedAtUtc: s.OpenedAtUtc,
                ClosedAtUtc: s.ClosedAtUtc,
                Status: s.Status,
                UserId: s.UserId,
                UserName: s.UserNameSnapshot,
                OpeningFund: s.OpeningFund,
                Expected: new CashRegisterChannelTotals(s.ExpectedCash ?? 0m, s.ExpectedCard ?? 0m, s.ExpectedTransfer ?? 0m),
                Counted: new CashRegisterChannelTotals(s.CountedCash ?? 0m, s.CountedCard ?? 0m, s.CountedTransfer ?? 0m),
                Difference: new CashRegisterChannelTotals(s.CashDifference ?? 0m, s.CardDifference ?? 0m, s.TransferDifference ?? 0m)))
                .ToList();

            return new PagedResult<CashRegisterCutListItemDto>(rows, totalCount, clampedPage, pageSize);
        }, cancellationToken);

    public Task<CashRegisterCutDetailDto?> GetCutDetailAsync(
        Guid shiftId,
        CancellationToken cancellationToken = default)
        => Task.Run<CashRegisterCutDetailDto?>(async () =>
        {
            await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

            var shift = await db.CashRegisterShifts
                .AsNoTracking()
                .FirstOrDefaultAsync(s => s.Id == shiftId, cancellationToken);

            if (shift is null)
            {
                return null;
            }

            var breakdown = await ComputeLiveBreakdownAsync(db, shift, cancellationToken);
            return BuildDetailDto(shift, breakdown);
        }, cancellationToken);

    public Task<IReadOnlyList<UnpaidPurchaseOptionDto>> GetUnpaidCompletedPurchasesAsync(
        CancellationToken cancellationToken = default)
        => Task.Run<IReadOnlyList<UnpaidPurchaseOptionDto>>(async () =>
        {
            await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

            var paidPurchaseIdsQuery = db.CashRegisterMovements
                .AsNoTracking()
                .Where(m => m.PurchaseId.HasValue)
                .Select(m => m.PurchaseId!.Value);

            var raw = await db.Purchases
                .AsNoTracking()
                .Where(p => p.Status == PurchaseStatus.Completed && !paidPurchaseIdsQuery.Contains(p.Id))
                .Select(p => new
                {
                    p.Id,
                    p.Folio,
                    CompletedAt = p.CompletedAtUtc ?? p.UpdatedAtUtc,
                    p.SupplierNameSnapshot,
                    p.Total,
                })
                .ToListAsync(cancellationToken);

            return raw
                .Where(p => p.Total > 0m)
                .OrderByDescending(p => p.CompletedAt)
                .ThenByDescending(p => p.Folio)
                .Select(p => new UnpaidPurchaseOptionDto(
                    Id: p.Id,
                    Folio: p.Folio,
                    FolioDisplay: $"#C{p.Folio:D5}",
                    CompletedAtUtc: p.CompletedAt,
                    SupplierName: p.SupplierNameSnapshot,
                    Total: p.Total))
                .ToList();
        }, cancellationToken);

    private static IQueryable<CashRegisterShift> FindOpenShiftQuery(DinaryPosDbContext db, Guid? userId)
    {
        var query = db.CashRegisterShifts
            .AsNoTracking()
            .Where(s => s.Status == CashRegisterShiftStatus.Open);

        return userId.HasValue
            ? query.Where(s => s.UserId == userId.Value)
            : query.Where(s => s.UserId == null);
    }

    private static async Task<ShiftBreakdown> ComputeLiveBreakdownAsync(
        DinaryPosDbContext db,
        CashRegisterShift shift,
        CancellationToken cancellationToken)
    {
        var sales = await db.Sales
            .AsNoTracking()
            .Where(s => s.CashRegisterShiftId == shift.Id)
            .Select(s => new
            {
                s.Id,
                s.Folio,
                s.SoldAtUtc,
                s.CustomerNameSnapshot,
                s.UserNameSnapshot,
                s.PaymentMethod,
                s.Status,
                s.CashAmount,
                s.CardAmount,
                s.TransferAmount,
                s.ChangeAmount,
                s.RefundedAmount,
            })
            .ToListAsync(cancellationToken);

        decimal salesCash = 0m;
        decimal salesCard = 0m;
        decimal salesTransfer = 0m;

        var settledSalesList = new List<CashRegisterSettledSaleDto>(sales.Count);

        foreach (var sale in sales
                     .OrderByDescending(s => s.SoldAtUtc)
                     .ThenByDescending(s => s.Folio))
        {
            var netCash = Math.Max(0m, sale.CashAmount - sale.ChangeAmount);
            salesCash += netCash;
            salesCard += sale.CardAmount;
            salesTransfer += sale.TransferAmount;

            settledSalesList.Add(new CashRegisterSettledSaleDto(
                Id: sale.Id,
                Folio: sale.Folio,
                FolioDisplay: $"#{sale.Folio:D6}",
                SoldAtUtc: sale.SoldAtUtc,
                CustomerName: sale.CustomerNameSnapshot,
                UserName: sale.UserNameSnapshot,
                PaymentMethod: sale.PaymentMethod,
                Status: sale.Status,
                SettledAmount: RoundCurrency(netCash + sale.CardAmount + sale.TransferAmount),
                RefundedAmount: sale.RefundedAmount));
        }

        var movements = await db.CashRegisterMovements
            .AsNoTracking()
            .Where(m => m.CashRegisterShiftId == shift.Id)
            .OrderByDescending(m => m.OccurredAtUtc)
            .ToListAsync(cancellationToken);

        var depositsList = new List<CashRegisterMovementDto>();
        var refundsList = new List<CashRegisterMovementDto>();
        var withdrawalsList = new List<CashRegisterMovementDto>();

        decimal depositsCash = 0m;
        decimal withdrawalsCash = 0m;
        decimal refundsCash = 0m;
        decimal refundsCard = 0m;
        decimal refundsTransfer = 0m;

        foreach (var movement in movements)
        {
            var dto = MapMovement(movement);
            switch (movement.Type)
            {
                case CashRegisterMovementType.CashDeposit:
                    depositsCash += movement.Amount;
                    depositsList.Add(dto);
                    break;

                case CashRegisterMovementType.CashWithdrawal:
                    withdrawalsCash += movement.Amount;
                    withdrawalsList.Add(dto);
                    break;

                case CashRegisterMovementType.SaleRefund:
                    refundsList.Add(dto);
                    switch (movement.PaymentChannel)
                    {
                        case CashPaymentChannel.Card:
                            refundsCard += movement.Amount;
                            break;
                        case CashPaymentChannel.Transfer:
                            refundsTransfer += movement.Amount;
                            break;
                        default:
                            refundsCash += movement.Amount;
                            break;
                    }

                    break;
            }
        }

        var openingTotals = new CashRegisterChannelTotals(RoundCurrency(shift.OpeningFund), 0m, 0m);
        var depositTotals = new CashRegisterChannelTotals(RoundCurrency(depositsCash), 0m, 0m);
        var salesTotals = new CashRegisterChannelTotals(RoundCurrency(salesCash), RoundCurrency(salesCard), RoundCurrency(salesTransfer));
        var refundTotals = new CashRegisterChannelTotals(RoundCurrency(refundsCash), RoundCurrency(refundsCard), RoundCurrency(refundsTransfer));
        var withdrawalTotals = new CashRegisterChannelTotals(RoundCurrency(withdrawalsCash), 0m, 0m);

        var expectedCash = RoundCurrency(openingTotals.Cash + depositTotals.Cash + salesTotals.Cash - refundTotals.Cash - withdrawalTotals.Cash);
        var expectedCard = RoundCurrency(salesTotals.Card - refundTotals.Card);
        var expectedTransfer = RoundCurrency(salesTotals.Transfer - refundTotals.Transfer);

        return new ShiftBreakdown(
            OpeningFund: openingTotals,
            Deposits: depositTotals,
            SettledSales: salesTotals,
            RefundsAndCancellations: refundTotals,
            PartialWithdrawals: withdrawalTotals,
            ExpectedTotal: new CashRegisterChannelTotals(expectedCash, expectedCard, expectedTransfer),
            DepositsList: depositsList,
            RefundsList: refundsList,
            WithdrawalsList: withdrawalsList,
            SettledSalesList: settledSalesList);
    }

    private static CashRegisterCutDetailDto BuildDetailDto(CashRegisterShift shift, ShiftBreakdown breakdown)
    {
        var expected = shift.Status == CashRegisterShiftStatus.Closed && shift.ExpectedCash.HasValue
            ? new CashRegisterChannelTotals(
                shift.ExpectedCash.Value,
                shift.ExpectedCard ?? 0m,
                shift.ExpectedTransfer ?? 0m)
            : breakdown.ExpectedTotal;

        CashRegisterChannelTotals? counted = shift.Status == CashRegisterShiftStatus.Closed && shift.CountedCash.HasValue
            ? new CashRegisterChannelTotals(
                shift.CountedCash.Value,
                shift.CountedCard ?? 0m,
                shift.CountedTransfer ?? 0m)
            : null;

        CashRegisterChannelTotals? difference = shift.Status == CashRegisterShiftStatus.Closed && shift.CashDifference.HasValue
            ? new CashRegisterChannelTotals(
                shift.CashDifference.Value,
                shift.CardDifference ?? 0m,
                shift.TransferDifference ?? 0m)
            : null;

        return new CashRegisterCutDetailDto(
            ShiftId: shift.Id,
            Folio: shift.Folio,
            FolioDisplay: shift.FolioDisplay,
            OpenedAtUtc: shift.OpenedAtUtc,
            ClosedAtUtc: shift.ClosedAtUtc,
            Status: shift.Status,
            UserId: shift.UserId,
            UserName: shift.UserNameSnapshot,
            ClosingNotes: shift.ClosingNotes,
            OpeningFund: breakdown.OpeningFund,
            Deposits: breakdown.Deposits,
            SettledSales: breakdown.SettledSales,
            RefundsAndCancellations: breakdown.RefundsAndCancellations,
            PartialWithdrawals: breakdown.PartialWithdrawals,
            ExpectedTotal: expected,
            CountedTotal: counted,
            DifferenceTotal: difference,
            DepositsList: breakdown.DepositsList,
            RefundsList: breakdown.RefundsList,
            WithdrawalsList: breakdown.WithdrawalsList,
            SettledSalesList: breakdown.SettledSalesList);
    }

    private static CashRegisterMovementDto MapMovement(CashRegisterMovement movement)
        => new(
            Id: movement.Id,
            ShiftId: movement.CashRegisterShiftId,
            Type: movement.Type,
            WithdrawalReason: movement.WithdrawalReason,
            PaymentChannel: movement.PaymentChannel,
            Amount: movement.Amount,
            Concept: movement.Concept,
            Notes: movement.Notes,
            PurchaseId: movement.PurchaseId,
            PurchaseFolioSnapshot: movement.PurchaseFolioSnapshot,
            ExpenseId: movement.ExpenseId,
            ExpenseCategoryNameSnapshot: movement.ExpenseCategoryNameSnapshot,
            SaleId: movement.SaleId,
            SaleFolioSnapshot: movement.SaleFolioSnapshot,
            UserName: movement.UserNameSnapshot,
            OccurredAtUtc: movement.OccurredAtUtc);

    private static decimal RoundCurrency(decimal value)
        => Math.Round(value, 2, MidpointRounding.AwayFromZero);

    private sealed record ShiftBreakdown(
        CashRegisterChannelTotals OpeningFund,
        CashRegisterChannelTotals Deposits,
        CashRegisterChannelTotals SettledSales,
        CashRegisterChannelTotals RefundsAndCancellations,
        CashRegisterChannelTotals PartialWithdrawals,
        CashRegisterChannelTotals ExpectedTotal,
        IReadOnlyList<CashRegisterMovementDto> DepositsList,
        IReadOnlyList<CashRegisterMovementDto> RefundsList,
        IReadOnlyList<CashRegisterMovementDto> WithdrawalsList,
        IReadOnlyList<CashRegisterSettledSaleDto> SettledSalesList);
}
