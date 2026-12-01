using Dokoon.BuildingBlocks.Application;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Dokoon.BuildingBlocks.Infrastructure.Persistence;

public sealed class EfUnitOfWork<TContext>(TContext context) : IUnitOfWork where TContext : DbContext
{
    private IDbContextTransaction? _transaction;

    public async Task BeginAsync(CancellationToken ct)
    {
        if (_transaction is not null)
        {
            throw new InvalidOperationException("A transaction is already open; commands must not be nested.");
        }

        _transaction = await context.Database.BeginTransactionAsync(ct);
    }

    public async Task CommitAsync(CancellationToken ct)
    {
        var transaction = _transaction ?? throw new InvalidOperationException("No open transaction.");
        await context.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        await CloseAsync();
    }

    public async Task RollbackAsync(CancellationToken ct)
    {
        if (_transaction is null)
        {
            return;
        }

        await _transaction.RollbackAsync(ct);
        context.ChangeTracker.Clear();
        await CloseAsync();
    }

    private async Task CloseAsync()
    {
        await _transaction!.DisposeAsync();
        _transaction = null;
    }
}
