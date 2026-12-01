namespace PlanejadorCompras.Domain.Repositories;

public interface IUnitOfWork : IDisposable
{
    Task CommitAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Forgets every pending change and every loaded entity, so the next read sees the database as
    /// it is now. Used after a commit lost a concurrency race.
    /// </summary>
    void DiscardChanges();
}
