using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Application.Common.Pagination;
using DinaryPOS.Application.Features.Expenses.ConfirmRecurringPayment;
using DinaryPOS.Application.Features.Expenses.GetExpenseCategories;
using DinaryPOS.Application.Features.Expenses.GetExpenses;
using DinaryPOS.Application.Features.Expenses.GetRecurringExpenses;
using DinaryPOS.Application.Features.Expenses.ProcessDueRecurringExpenses;
using DinaryPOS.Application.Features.Expenses.SaveExpense;
using DinaryPOS.Application.Features.Expenses.SaveExpenseCategory;
using DinaryPOS.Application.Features.Expenses.SaveRecurringExpense;
using DinaryPOS.Domain.Common;
using DinaryPOS.Domain.Expenses;
using Microsoft.EntityFrameworkCore;

namespace DinaryPOS.Infrastructure.Persistence.Repositories;

internal sealed class ExpenseRepository : IExpenseRepository
{
    private const int MaxAutoCatchUpPeriods = 12;
    private const int SqlChunkSize = 500;
    private readonly IDbContextFactory<DinaryPosDbContext> _dbContextFactory;

    public ExpenseRepository(IDbContextFactory<DinaryPosDbContext> dbContextFactory)
    {
        _dbContextFactory = dbContextFactory;
    }

    private sealed record ExpenseSearchCandidate(
        Guid Id,
        string Concept,
        string CategoryName,
        string? UserName,
        string? Notes,
        decimal Amount);

    public async Task<IReadOnlyList<ExpenseCategoryDto>> GetCategoriesAsync(
        CancellationToken cancellationToken = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        return await db.ExpenseCategories
            .AsNoTracking()
            .OrderBy(c => c.Name)
            .Select(c => new ExpenseCategoryDto(
                c.Id,
                c.Name,
                c.IsSystem,
                db.Expenses.Count(e => e.ExpenseCategoryId == c.Id) +
                db.RecurringExpenses.Count(r => r.ExpenseCategoryId == c.Id)))
            .ToListAsync(cancellationToken);
    }

    public async Task<Result<Guid>> SaveCategoryAsync(
        SaveExpenseCategoryRequest request,
        DateTimeOffset utcNow,
        CancellationToken cancellationToken = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var normalizedTarget = SearchTextHelper.Normalize(request.Name);
        var existingCategories = await db.ExpenseCategories
            .AsNoTracking()
            .Select(c => new { c.Id, c.Name })
            .ToListAsync(cancellationToken);

        if (existingCategories.Any(c =>
            c.Id != request.Id &&
            SearchTextHelper.Normalize(c.Name) == normalizedTarget))
        {
            return Result.Failure<Guid>(
                DomainError.Conflict("ExpenseCategory.DuplicateName", "Ya existe una categoría de gasto con ese nombre."));
        }

        if (request.Id.HasValue)
        {
            var category = await db.ExpenseCategories
                .FirstOrDefaultAsync(c => c.Id == request.Id.Value, cancellationToken);

            if (category is null)
            {
                return Result.Failure<Guid>(
                    DomainError.NotFound("ExpenseCategory.NotFound", "No se encontró la categoría seleccionada."));
            }

            var renameResult = category.Rename(request.Name, utcNow);
            if (renameResult.IsFailure)
            {
                return Result.Failure<Guid>(renameResult.Error);
            }

            await db.SaveChangesAsync(cancellationToken);
            return Result.Success(category.Id);
        }

        var createResult = ExpenseCategory.Create(request.Name, utcNow);
        if (createResult.IsFailure)
        {
            return Result.Failure<Guid>(createResult.Error);
        }

        db.ExpenseCategories.Add(createResult.Value);
        await db.SaveChangesAsync(cancellationToken);
        return Result.Success(createResult.Value.Id);
    }

    public async Task<Result> DeleteCategoryAsync(
        Guid categoryId,
        CancellationToken cancellationToken = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        var exists = await db.ExpenseCategories
            .AsNoTracking()
            .AnyAsync(c => c.Id == categoryId, cancellationToken);

        if (!exists)
        {
            return Result.Failure(
                DomainError.NotFound("ExpenseCategory.NotFound", "No se encontró la categoría seleccionada."));
        }

        await db.Expenses
            .Where(e => e.ExpenseCategoryId == categoryId)
            .ExecuteUpdateAsync(s => s.SetProperty(e => e.ExpenseCategoryId, (Guid?)null), cancellationToken);

        await db.RecurringExpenses
            .Where(r => r.ExpenseCategoryId == categoryId)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.ExpenseCategoryId, (Guid?)null), cancellationToken);

        await db.ExpenseCategories
            .Where(c => c.Id == categoryId)
            .ExecuteDeleteAsync(cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return Result.Success();
    }

    public async Task<ExpensesQueryResult> GetExpensesAsync(
        ExpensesFilter filter,
        PageRequest? pageRequest = null,
        CancellationToken cancellationToken = default)
    {
        return await Task.Run(async () =>
        {
            var pageSize = pageRequest?.NormalizedPageSize;
            var requestedPage = pageRequest?.NormalizedPageNumber ?? 1;

            if (filter.FromDate.HasValue && filter.ToDate.HasValue && filter.FromDate.Value > filter.ToDate.Value)
            {
                return new ExpensesQueryResult([], 0, 0m, 1, pageSize);
            }

            await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

            var baseQuery = db.Expenses.AsNoTracking();

            if (filter.FromDate.HasValue)
            {
                var fromDate = filter.FromDate.Value;
                baseQuery = baseQuery.Where(e => e.ExpenseDate >= fromDate);
            }

            if (filter.ToDate.HasValue)
            {
                var toDate = filter.ToDate.Value;
                baseQuery = baseQuery.Where(e => e.ExpenseDate <= toDate);
            }

            if (filter.CategoryId.HasValue)
            {
                var categoryId = filter.CategoryId.Value;
                baseQuery = baseQuery.Where(e => e.ExpenseCategoryId == categoryId);
            }

            if (!string.IsNullOrWhiteSpace(filter.SearchText))
            {
                var term = SearchTextHelper.Normalize(filter.SearchText);

                var candidates = await baseQuery
                    .OrderByDescending(e => e.ExpenseDate)
                    .ThenByDescending(e => e.CreatedAtUtc)
                    .ThenByDescending(e => e.Id)
                    .LeftJoin(
                        db.ExpenseCategories.AsNoTracking(),
                        e => e.ExpenseCategoryId,
                        c => (Guid?)c.Id,
                        (e, c) => new ExpenseSearchCandidate(
                            e.Id,
                            e.Concept,
                            c != null ? c.Name : "Sin categoría",
                            e.UserNameSnapshot,
                            e.Notes,
                            e.Amount))
                    .ToListAsync(cancellationToken);

                cancellationToken.ThrowIfCancellationRequested();

                var matched = candidates
                    .Where(c => MatchesCandidate(c, term))
                    .ToList();

                var totalMatched = matched.Count;
                var totalMatchedAmount = Math.Round(matched.Sum(c => c.Amount), 2, MidpointRounding.AwayFromZero);
                var totalMatchedPages = pageSize is > 0
                    ? Math.Max(1, (int)Math.Ceiling(totalMatched / (double)pageSize.Value))
                    : 1;
                var clampedMatchedPage = Math.Clamp(requestedPage, 1, totalMatchedPages);

                IEnumerable<ExpenseSearchCandidate> pagedCandidates = matched;
                if (pageSize is > 0)
                {
                    pagedCandidates = matched
                        .Skip((clampedMatchedPage - 1) * pageSize.Value)
                        .Take(pageSize.Value);
                }

                var pageIds = pagedCandidates.Select(c => c.Id).ToList();
                if (pageIds.Count == 0)
                {
                    return new ExpensesQueryResult([], totalMatched, totalMatchedAmount, clampedMatchedPage, pageSize);
                }

                var hydratedMap = new Dictionary<Guid, ExpenseDto>(pageIds.Count);
                for (var offset = 0; offset < pageIds.Count; offset += SqlChunkSize)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var chunkIds = pageIds.GetRange(offset, Math.Min(SqlChunkSize, pageIds.Count - offset));
                    var chunkDtos = await ProjectExpenses(
                        db,
                        db.Expenses.AsNoTracking().Where(e => chunkIds.Contains(e.Id)))
                        .ToListAsync(cancellationToken);

                    foreach (var dto in chunkDtos)
                    {
                        hydratedMap[dto.Id] = dto;
                    }
                }

                var orderedRows = new List<ExpenseDto>(pageIds.Count);
                foreach (var id in pageIds)
                {
                    if (hydratedMap.TryGetValue(id, out var dto))
                    {
                        orderedRows.Add(dto);
                    }
                }

                return new ExpensesQueryResult(
                    orderedRows,
                    totalMatched,
                    totalMatchedAmount,
                    clampedMatchedPage,
                    pageSize);
            }

            var totalCount = await baseQuery.CountAsync(cancellationToken);
            var totalPages = pageSize is > 0
                ? Math.Max(1, (int)Math.Ceiling(totalCount / (double)pageSize.Value))
                : 1;
            var clampedPage = Math.Clamp(requestedPage, 1, totalPages);

            if (totalCount == 0)
            {
                return new ExpensesQueryResult([], 0, 0m, clampedPage, pageSize);
            }

            var totalAmount = Math.Round(
                await baseQuery.SumAsync(e => e.Amount, cancellationToken),
                2,
                MidpointRounding.AwayFromZero);

            IQueryable<Expense> pagedQuery = baseQuery
                .OrderByDescending(e => e.ExpenseDate)
                .ThenByDescending(e => e.CreatedAtUtc)
                .ThenByDescending(e => e.Id);

            if (pageSize is > 0)
            {
                pagedQuery = pagedQuery
                    .Skip((clampedPage - 1) * pageSize.Value)
                    .Take(pageSize.Value);
            }

            var rows = await ProjectExpenses(db, pagedQuery).ToListAsync(cancellationToken);
            return new ExpensesQueryResult(rows, totalCount, totalAmount, clampedPage, pageSize);
        }, cancellationToken);
    }

    private static IQueryable<ExpenseDto> ProjectExpenses(
        DinaryPosDbContext db,
        IQueryable<Expense> query)
        => query.LeftJoin(
            db.ExpenseCategories.AsNoTracking(),
            e => e.ExpenseCategoryId,
            c => (Guid?)c.Id,
            (e, c) => new ExpenseDto(
                e.Id,
                e.Concept,
                e.ExpenseCategoryId,
                c != null ? c.Name : "Sin categoría",
                e.Amount,
                e.ExpenseDate,
                e.Frequency,
                e.Notes,
                e.RecurringExpenseId,
                e.UserNameSnapshot,
                e.CashRegisterMovementId,
                e.CashRegisterFolioSnapshot));

    private static bool MatchesCandidate(ExpenseSearchCandidate c, string term) =>
        SearchTextHelper.Matches(c.Concept, term) ||
        SearchTextHelper.Matches(c.CategoryName, term) ||
        SearchTextHelper.Matches(c.UserName, term) ||
        SearchTextHelper.Matches(c.Notes, term);

    public async Task<Result<Guid>> SaveExpenseAsync(
        SaveExpenseRequest request,
        DateTimeOffset utcNow,
        CancellationToken cancellationToken = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var validCategoryId = await ResolveValidCategoryIdAsync(db, request.CategoryId, cancellationToken);
        if (request.CategoryId.HasValue && !validCategoryId.HasValue)
        {
            return Result.Failure<Guid>(
                DomainError.NotFound("ExpenseCategory.NotFound", "La categoría seleccionada ya no existe."));
        }

        if (request.Id.HasValue)
        {
            var existing = await db.Expenses
                .FirstOrDefaultAsync(e => e.Id == request.Id.Value, cancellationToken);

            if (existing is null)
            {
                return Result.Failure<Guid>(
                    DomainError.NotFound("Expense.NotFound", "No se encontró el gasto seleccionado."));
            }

            var updateResult = existing.Update(
                request.Concept,
                validCategoryId,
                request.Amount,
                request.ExpenseDate,
                request.Frequency,
                request.Notes,
                utcNow);

            if (updateResult.IsFailure)
            {
                return Result.Failure<Guid>(updateResult.Error);
            }

            await db.SaveChangesAsync(cancellationToken);
            return Result.Success(existing.Id);
        }

        var createResult = Expense.Create(
            request.Concept,
            validCategoryId,
            request.Amount,
            request.ExpenseDate,
            request.Frequency,
            request.Notes,
            utcNow,
            userId: request.UserId,
            userNameSnapshot: request.UserNameSnapshot);

        if (createResult.IsFailure)
        {
            return Result.Failure<Guid>(createResult.Error);
        }

        db.Expenses.Add(createResult.Value);
        await db.SaveChangesAsync(cancellationToken);
        return Result.Success(createResult.Value.Id);
    }

    public async Task<Result> DeleteExpenseAsync(
        Guid expenseId,
        CancellationToken cancellationToken = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var target = await db.Expenses
            .AsNoTracking()
            .Where(e => e.Id == expenseId)
            .Select(e => new { e.Id, e.CashRegisterMovementId })
            .FirstOrDefaultAsync(cancellationToken);

        if (target is null)
        {
            return Result.Failure(DomainError.NotFound("Expense.NotFound", "No se encontró el gasto seleccionado."));
        }

        if (target.CashRegisterMovementId.HasValue)
        {
            return Result.Failure(DomainError.Conflict(
                "Expense.CashRegisterDeleteBlocked",
                "No se puede eliminar un gasto registrado desde un retiro de caja porque forma parte de un corte de caja."));
        }

        await db.Expenses
            .Where(e => e.Id == expenseId)
            .ExecuteDeleteAsync(cancellationToken);

        return Result.Success();
    }

    public async Task<IReadOnlyList<RecurringExpenseDto>> GetRecurringExpensesAsync(
        CancellationToken cancellationToken = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        return await db.RecurringExpenses
            .AsNoTracking()
            .OrderByDescending(r => r.IsActive)
            .ThenBy(r => r.NextDueDate)
            .ThenBy(r => r.Concept)
            .LeftJoin(
                db.ExpenseCategories.AsNoTracking(),
                r => r.ExpenseCategoryId,
                c => (Guid?)c.Id,
                (r, c) => new RecurringExpenseDto(
                    r.Id,
                    r.Concept,
                    r.ExpenseCategoryId,
                    c != null ? c.Name : "Sin categoría",
                    r.IsFixedAmount,
                    r.DefaultAmount,
                    r.Period,
                    r.NextDueDate,
                    r.AutoRegister,
                    r.IsActive,
                    r.Notes,
                    r.LastProcessedDueDate))
            .ToListAsync(cancellationToken);
    }

    public async Task<Result<Guid>> SaveRecurringExpenseAsync(
        SaveRecurringExpenseRequest request,
        DateOnly localToday,
        DateTimeOffset utcNow,
        CancellationToken cancellationToken = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var validCategoryId = await ResolveValidCategoryIdAsync(db, request.CategoryId, cancellationToken);
        if (request.CategoryId.HasValue && !validCategoryId.HasValue)
        {
            return Result.Failure<Guid>(
                DomainError.NotFound("ExpenseCategory.NotFound", "La categoría seleccionada ya no existe."));
        }

        if (request.Id.HasValue)
        {
            var existing = await db.RecurringExpenses
                .FirstOrDefaultAsync(r => r.Id == request.Id.Value, cancellationToken);

            if (existing is null)
            {
                return Result.Failure<Guid>(
                    DomainError.NotFound("RecurringExpense.NotFound", "No se encontró el gasto programado."));
            }

            var updateResult = existing.Update(
                request.Concept,
                validCategoryId,
                request.IsFixedAmount,
                request.DefaultAmount,
                request.Period,
                request.NextDueDate,
                request.AutoRegister,
                request.Notes,
                utcNow);

            if (updateResult.IsFailure)
            {
                return Result.Failure<Guid>(updateResult.Error);
            }

            await db.SaveChangesAsync(cancellationToken);
            return Result.Success(existing.Id);
        }

        if (request.NextDueDate < localToday)
        {
            return Result.Failure<Guid>(
                DomainError.Validation(
                    "RecurringExpense.PastDueDate",
                    "La fecha del próximo vencimiento no puede ser anterior a hoy."));
        }

        var createResult = RecurringExpense.Create(
            request.Concept,
            validCategoryId,
            request.IsFixedAmount,
            request.DefaultAmount,
            request.Period,
            request.NextDueDate,
            request.AutoRegister,
            request.Notes,
            utcNow);

        if (createResult.IsFailure)
        {
            return Result.Failure<Guid>(createResult.Error);
        }

        db.RecurringExpenses.Add(createResult.Value);
        await db.SaveChangesAsync(cancellationToken);
        return Result.Success(createResult.Value.Id);
    }

    public async Task<Result> DeleteRecurringExpenseAsync(
        Guid recurringExpenseId,
        CancellationToken cancellationToken = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        var exists = await db.RecurringExpenses
            .AsNoTracking()
            .AnyAsync(r => r.Id == recurringExpenseId, cancellationToken);

        if (!exists)
        {
            return Result.Failure(
                DomainError.NotFound("RecurringExpense.NotFound", "No se encontró el gasto programado."));
        }

        await db.Expenses
            .Where(e => e.RecurringExpenseId == recurringExpenseId)
            .ExecuteUpdateAsync(s => s.SetProperty(e => e.RecurringExpenseId, (Guid?)null), cancellationToken);

        await db.RecurringExpenses
            .Where(r => r.Id == recurringExpenseId)
            .ExecuteDeleteAsync(cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return Result.Success();
    }

    public async Task<Result> SetRecurringActiveAsync(
        Guid recurringExpenseId,
        bool isActive,
        DateOnly localToday,
        DateTimeOffset utcNow,
        CancellationToken cancellationToken = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var existing = await db.RecurringExpenses
            .FirstOrDefaultAsync(r => r.Id == recurringExpenseId, cancellationToken);

        if (existing is null)
        {
            return Result.Failure(
                DomainError.NotFound("RecurringExpense.NotFound", "No se encontró el gasto programado."));
        }

        if (isActive)
        {
            existing.Reactivate(localToday, utcNow);
        }
        else
        {
            existing.Deactivate(utcNow);
        }

        await db.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }

    public async Task<RecurringProcessSummaryDto> ProcessDueRecurringExpensesAsync(
        DateOnly localToday,
        DateTimeOffset utcNow,
        CancellationToken cancellationToken = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        var activeRules = await db.RecurringExpenses
            .Where(r => r.IsActive)
            .OrderBy(r => r.NextDueDate)
            .ThenBy(r => r.Concept)
            .ToListAsync(cancellationToken);

        var autoRegisteredCount = 0;
        var autoRegisteredTotal = 0m;

        var autoRuleIds = activeRules
            .Where(r => r.IsFixedAmount && r.AutoRegister && r.DefaultAmount is > 0m && r.NextDueDate <= localToday)
            .Select(r => r.Id)
            .ToList();

        var existingPeriods = autoRuleIds.Count > 0
            ? await db.Expenses
                .AsNoTracking()
                .Where(e => e.RecurringExpenseId.HasValue && autoRuleIds.Contains(e.RecurringExpenseId.Value) && e.RecurringPeriodDate.HasValue)
                .Select(e => new { Id = e.RecurringExpenseId!.Value, Period = e.RecurringPeriodDate!.Value })
                .ToListAsync(cancellationToken)
            : [];

        var existingPeriodSet = existingPeriods
            .Select(x => (x.Id, x.Period))
            .ToHashSet();

        foreach (var rule in activeRules)
        {
            if (!rule.IsFixedAmount || !rule.AutoRegister || rule.DefaultAmount is not > 0m)
            {
                continue;
            }

            var iterations = 0;
            while (rule.NextDueDate <= localToday && iterations < MaxAutoCatchUpPeriods)
            {
                iterations++;
                var dueDate = rule.NextDueDate;

                if (!existingPeriodSet.Contains((rule.Id, dueDate)))
                {
                    var createResult = Expense.Create(
                        concept: rule.Concept,
                        expenseCategoryId: rule.ExpenseCategoryId,
                        amount: rule.DefaultAmount.Value,
                        expenseDate: dueDate,
                        frequency: rule.DefaultExpenseFrequency,
                        notes: rule.Notes,
                        utcNow: utcNow,
                        recurringExpenseId: rule.Id,
                        recurringPeriodDate: dueDate,
                        userId: null,
                        userNameSnapshot: "Automático");

                    if (createResult.IsSuccess)
                    {
                        db.Expenses.Add(createResult.Value);
                        existingPeriodSet.Add((rule.Id, dueDate));
                        autoRegisteredCount++;
                        autoRegisteredTotal += createResult.Value.Amount;
                    }
                }

                rule.AdvanceDueDate(dueDate, utcNow);
            }
        }

        if (db.ChangeTracker.HasChanges())
        {
            await db.SaveChangesAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);

        var categories = await db.ExpenseCategories
            .AsNoTracking()
            .ToDictionaryAsync(c => c.Id, c => c.Name, cancellationToken);

        var reminders = activeRules
            .Where(r => !(r.IsFixedAmount && r.AutoRegister) &&
                        RecurrenceScheduleCalculator.IsWithinReminderWindow(r.NextDueDate, localToday))
            .OrderBy(r => r.NextDueDate)
            .ThenBy(r => r.Concept)
            .Select(r => new DueRecurringExpenseDto(
                Id: r.Id,
                Concept: r.Concept,
                CategoryId: r.ExpenseCategoryId,
                CategoryName: r.ExpenseCategoryId.HasValue && categories.TryGetValue(r.ExpenseCategoryId.Value, out var catName)
                    ? catName
                    : "Sin categoría",
                IsFixedAmount: r.IsFixedAmount,
                DefaultAmount: r.DefaultAmount,
                Period: r.Period,
                DueDate: r.NextDueDate,
                IsOverdue: r.NextDueDate < localToday,
                Notes: r.Notes))
            .ToList();

        return new RecurringProcessSummaryDto(
            AutoRegisteredCount: autoRegisteredCount,
            AutoRegisteredTotal: Math.Round(autoRegisteredTotal, 2, MidpointRounding.AwayFromZero),
            PendingReminders: reminders);
    }

    public async Task<Result<Guid>> ConfirmRecurringPaymentAsync(
        ConfirmRecurringPaymentRequest request,
        DateTimeOffset utcNow,
        CancellationToken cancellationToken = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        var rule = await db.RecurringExpenses
            .FirstOrDefaultAsync(r => r.Id == request.RecurringExpenseId, cancellationToken);

        if (rule is null)
        {
            return Result.Failure<Guid>(
                DomainError.NotFound("RecurringExpense.NotFound", "No se encontró el gasto programado."));
        }

        var periodDate = rule.NextDueDate;
        var alreadyExists = await db.Expenses
            .AsNoTracking()
            .AnyAsync(
                e => e.RecurringExpenseId == rule.Id && e.RecurringPeriodDate == periodDate,
                cancellationToken);

        var effectiveNotes = string.IsNullOrWhiteSpace(request.Notes) ? rule.Notes : request.Notes.Trim();
        var expenseResult = Expense.Create(
            concept: rule.Concept,
            expenseCategoryId: rule.ExpenseCategoryId,
            amount: request.Amount,
            expenseDate: request.ExpenseDate,
            frequency: rule.DefaultExpenseFrequency,
            notes: effectiveNotes,
            utcNow: utcNow,
            recurringExpenseId: alreadyExists ? null : rule.Id,
            recurringPeriodDate: alreadyExists ? null : periodDate,
            userId: request.UserId,
            userNameSnapshot: request.UserNameSnapshot);

        if (expenseResult.IsFailure)
        {
            return Result.Failure<Guid>(expenseResult.Error);
        }

        db.Expenses.Add(expenseResult.Value);
        rule.AdvanceDueDate(periodDate, utcNow);

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return Result.Success(expenseResult.Value.Id);
    }

    public async Task<Result> SkipRecurringPeriodAsync(
        Guid recurringExpenseId,
        DateTimeOffset utcNow,
        CancellationToken cancellationToken = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var rule = await db.RecurringExpenses
            .FirstOrDefaultAsync(r => r.Id == recurringExpenseId, cancellationToken);

        if (rule is null)
        {
            return Result.Failure(
                DomainError.NotFound("RecurringExpense.NotFound", "No se encontró el gasto programado."));
        }

        rule.AdvanceDueDate(rule.NextDueDate, utcNow);
        await db.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }

    private static async Task<Guid?> ResolveValidCategoryIdAsync(
        DinaryPosDbContext db,
        Guid? categoryId,
        CancellationToken cancellationToken)
    {
        if (!categoryId.HasValue)
        {
            return null;
        }

        var exists = await db.ExpenseCategories
            .AsNoTracking()
            .AnyAsync(c => c.Id == categoryId.Value, cancellationToken);

        return exists ? categoryId.Value : null;
    }
}
