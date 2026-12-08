using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Domain.Expenses;
using DinaryPOS.Domain.Inventory;
using Microsoft.EntityFrameworkCore;

namespace DinaryPOS.Infrastructure.Persistence;

public sealed class DatabaseInitializer : IDatabaseInitializer
{
    public static readonly Guid DefaultPieceUnitId = new("01900000-0000-7000-8000-000000000001");
    public static readonly Guid FavoritesSalesGroupId = new("01900000-0000-7000-8000-000000000101");

    private readonly IDbContextFactory<DinaryPosDbContext> _dbContextFactory;
    private readonly TimeProvider _timeProvider;

    public DatabaseInitializer(
        IDbContextFactory<DinaryPosDbContext> dbContextFactory,
        TimeProvider timeProvider)
    {
        _dbContextFactory = dbContextFactory;
        _timeProvider = timeProvider;
    }

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        await db.Database.MigrateAsync(cancellationToken);

        // Configure SQLite WAL durability and busy tolerance for file-backed databases
        // (ForeignKeys=True and DefaultTimeout=5 are enforced per-connection in SqliteConnectionStringBuilder)
        var connectionString = db.Database.GetConnectionString() ?? string.Empty;
        if (!connectionString.Contains(":memory:", StringComparison.OrdinalIgnoreCase))
        {
            await db.Database.ExecuteSqlRawAsync("PRAGMA journal_mode = WAL;", cancellationToken);
            await db.Database.ExecuteSqlRawAsync("PRAGMA synchronous = NORMAL;", cancellationToken);
        }

        await SeedDefaultUnitsAsync(db, cancellationToken);
        await SeedDefaultSalesGroupsAsync(db, cancellationToken);
        await SeedDefaultExpenseCategoriesAsync(db, cancellationToken);
    }

    private async Task SeedDefaultUnitsAsync(DinaryPosDbContext db, CancellationToken cancellationToken)
    {
        if (await db.UnitsOfMeasure.AnyAsync(cancellationToken))
        {
            return;
        }

        var now = _timeProvider.GetUtcNow();
        var defaults = new (Guid? Id, string Name, string Symbol, bool IsDefault)[]
        {
            (DefaultPieceUnitId, "Pieza", "pz", true),
            (null, "Kilogramo", "kg", false),
            (null, "Gramo", "g", false),
            (null, "Litro", "L", false),
            (null, "Mililitro", "mL", false),
            (null, "Metro", "m", false),
            (null, "Caja", "cja", false),
            (null, "Paquete", "pqt", false),
        };

        foreach (var (id, name, symbol, isDefault) in defaults)
        {
            var unit = UnitOfMeasure.Create(name, symbol, isDefault, now, id).Value;
            db.UnitsOfMeasure.Add(unit);
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    private async Task SeedDefaultSalesGroupsAsync(DinaryPosDbContext db, CancellationToken cancellationToken)
    {
        if (await db.SalesGroups.AnyAsync(g => g.Id == FavoritesSalesGroupId, cancellationToken))
        {
            return;
        }

        var now = _timeProvider.GetUtcNow();
        var favorites = SalesGroup.Create(
            name: "Favoritos",
            colorHex: "#F59E0B",
            displayOrder: 0,
            isSystem: true,
            utcNow: now,
            explicitId: FavoritesSalesGroupId).Value;

        db.SalesGroups.Add(favorites);
        await db.SaveChangesAsync(cancellationToken);
    }

    private async Task SeedDefaultExpenseCategoriesAsync(DinaryPosDbContext db, CancellationToken cancellationToken)
    {
        if (await db.ExpenseCategories.AnyAsync(cancellationToken))
        {
            return;
        }

        var now = _timeProvider.GetUtcNow();
        string[] defaults =
        [
            "Renta",
            "Servicios",
            "Insumos y bolsas",
            "Sueldos",
            "Mantenimiento",
            "Otros",
        ];

        foreach (var name in defaults)
        {
            var category = ExpenseCategory.Create(name, now, isSystem: true).Value;
            db.ExpenseCategories.Add(category);
        }

        await db.SaveChangesAsync(cancellationToken);
    }
}
