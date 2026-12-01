using Microsoft.EntityFrameworkCore;
using PlanejadorCompras.Application.Exceptions;
using PlanejadorCompras.Domain.Repositories;

namespace PlanejadorCompras.Infrastructure.Persistence;

public sealed class UnitOfWork(PlanejadorComprasDbContext dbContext) : IUnitOfWork
{
    private readonly PlanejadorComprasDbContext _dbContext = dbContext;

    public async Task CommitAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            await _dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException exception)
        {
            throw new ConcurrencyConflictException(exception);
        }
    }

    public void DiscardChanges()
    {
        _dbContext.ChangeTracker.Clear();
    }

    public void Dispose()
    {
        _dbContext.Dispose();
    }
}
