using manna_backend.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace manna_backend.Data;

public static class DbContextTransactionExtensions
{
    public static async Task<IDbContextTransaction?> BeginTransactionIfSupportedAsync(
        this AppDbContext db,
        CancellationToken cancellationToken = default)
    {
        if (!db.Database.IsRelational())
            return null;

        return await db.Database.BeginTransactionAsync(cancellationToken);
    }
}
