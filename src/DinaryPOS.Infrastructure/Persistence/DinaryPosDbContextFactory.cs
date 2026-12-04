using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace DinaryPOS.Infrastructure.Persistence;

internal sealed class DinaryPosDbContextFactory : IDesignTimeDbContextFactory<DinaryPosDbContext>
{
    public DinaryPosDbContext CreateDbContext(string[] args)
    {
        var optionsBuilder = new DbContextOptionsBuilder<DinaryPosDbContext>();
        optionsBuilder.UseSqlite("Data Source=dinarypos-design.db");
        return new DinaryPosDbContext(optionsBuilder.Options);
    }
}
