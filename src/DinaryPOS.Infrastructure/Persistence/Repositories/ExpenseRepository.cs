using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Application.Common.Pagination;
using DinaryPOS.Application.Features.Expenses.GetExpenseCategories;
using DinaryPOS.Application.Features.Expenses.GetExpenses;
using DinaryPOS.Application.Features.Expenses.SaveExpense;
using DinaryPOS.Application.Features.Expenses.SaveExpenseCategory;
using DinaryPOS.Domain.Common;
using DinaryPOS.Domain.Expenses;
using Microsoft.EntityFrameworkCore;

namespace DinaryPOS.Infrastructure.Persistence.Repositories;

internal sealed class ExpenseRepository : IExpenseRepository
{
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
                db.Expenses.Count(e => e.ExpenseCategoryId == c.Id)))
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
                e.Notes,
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
