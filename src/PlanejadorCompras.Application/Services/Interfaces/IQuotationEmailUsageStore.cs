namespace PlanejadorCompras.Application.Services.Interfaces;

/// <summary>Daily counters of quotation e-mails, per user and per recipient.</summary>
public interface IQuotationEmailUsageStore
{
    /// <summary>
    /// Atomically takes one unit of the counter <paramref name="recipient"/> of the user in the
    /// day. Returns false, without changing anything, when the counter already reached the limit.
    /// </summary>
    Task<bool> TryReserveAsync(
        Guid userId,
        DateOnly day,
        string recipient,
        int limit,
        CancellationToken cancellationToken = default);

    /// <summary>Gives back a unit taken by TryReserveAsync.</summary>
    Task ReleaseAsync(
        Guid userId,
        DateOnly day,
        string recipient,
        CancellationToken cancellationToken = default);
}
