using PlanejadorCompras.Domain.Entities;

namespace PlanejadorCompras.Domain.Repositories.RefreshToken;

public interface IRefreshTokenRepository
{
    Task AddAsync(Entities.RefreshToken refreshToken, CancellationToken cancellationToken = default);

    /// <summary>Finds a token by the SHA-256 hash of its raw value, with its user loaded.</summary>
    Task<Entities.RefreshToken?> GetByTokenHashAsync(string tokenHash, CancellationToken cancellationToken = default);

    /// <summary>Finds a token by its id, with its user loaded.</summary>
    Task<Entities.RefreshToken?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>True while the session still has a token that is neither revoked nor expired.</summary>
    Task<bool> IsSessionActiveAsync(Guid sessionId, DateTime nowUtc, CancellationToken cancellationToken = default);

    /// <summary>Revokes every token of one session. Persisted on the next unit-of-work commit.</summary>
    Task RevokeSessionAsync(
        Guid sessionId,
        RefreshTokenRevocationReason reason,
        DateTime nowUtc,
        CancellationToken cancellationToken = default);

    /// <summary>Revokes every session of a user. Persisted on the next unit-of-work commit.</summary>
    Task RevokeAllForUserAsync(
        Guid userId,
        RefreshTokenRevocationReason reason,
        DateTime nowUtc,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Deletes tokens that can never be exchanged again: expired ones, and every token of a session
    /// that has no active token left (logged out, reset or revoked for reuse). Rotated tokens of a
    /// live session are kept, because presenting one of them is how reuse is detected.
    /// Runs immediately, outside the unit of work. With <paramref name="userId"/> it only touches
    /// that user's tokens; without it, every user's.
    /// </summary>
    /// <returns>How many tokens were deleted.</returns>
    Task<int> RemoveStaleAsync(Guid? userId, DateTime nowUtc, CancellationToken cancellationToken = default);
}
