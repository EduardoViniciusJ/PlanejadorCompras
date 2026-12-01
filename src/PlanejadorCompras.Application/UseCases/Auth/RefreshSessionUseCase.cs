using PlanejadorCompras.Application.Exceptions;
using PlanejadorCompras.Application.Features.Authentication.Contracts;
using PlanejadorCompras.Application.Services;
using PlanejadorCompras.Domain.Entities;
using PlanejadorCompras.Domain.Repositories;
using PlanejadorCompras.Domain.Repositories.RefreshToken;
using PlanejadorCompras.Domain.Security;

namespace PlanejadorCompras.Application.UseCases.Auth;

/// <summary>
/// Exchanges a refresh token for a new access token and a new refresh token (rotation).
/// A refresh token works once. Presenting one that was already rotated means it was copied, so
/// the whole session is revoked and both the thief and the owner have to log in again.
/// The only exception is a token rotated a moment ago (<see cref="SessionSettings.RefreshTokenReuseLeeway"/>):
/// that is a second tab or a retried request racing the first one, and it gets the successor that
/// was already issued instead of a new one, so a session never forks into two live chains.
/// </summary>
public sealed class RefreshSessionUseCase
{
    private readonly IRefreshTokenRepository _refreshTokenRepository;
    private readonly AuthSessionService _authSessionService;
    private readonly SessionSettings _settings;
    private readonly TimeProvider _timeProvider;
    private readonly IUnitOfWork _unitOfWork;

    public RefreshSessionUseCase(
        IRefreshTokenRepository refreshTokenRepository,
        AuthSessionService authSessionService,
        SessionSettings settings,
        TimeProvider timeProvider,
        IUnitOfWork unitOfWork)
    {
        _refreshTokenRepository = refreshTokenRepository;
        _authSessionService = authSessionService;
        _settings = settings;
        _timeProvider = timeProvider;
        _unitOfWork = unitOfWork;
    }

    public async Task<AuthSessionDto> ExecuteAsync(
        string? rawRefreshToken,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(rawRefreshToken))
        {
            throw SessionExpired();
        }

        var tokenHash = SecretToken.Hash(rawRefreshToken);
        var current = await _refreshTokenRepository.GetByTokenHashAsync(tokenHash, cancellationToken);

        if (current is null)
        {
            throw SessionExpired();
        }

        if (current.IsRevoked)
        {
            return await AnswerRevokedTokenAsync(current, cancellationToken);
        }

        var now = _timeProvider.GetUtcNow().UtcDateTime;

        if (current.IsExpired(now))
        {
            throw SessionExpired();
        }

        try
        {
            var session = await _authSessionService.RotateAsync(current, cancellationToken);
            await _unitOfWork.CommitAsync(cancellationToken);

            return session;
        }
        catch (ConcurrencyConflictException)
        {
            // Another request rotated this same token between our read and our commit (the row
            // version changed), so ours was not saved. Read the token again and answer as if this
            // request had arrived right after the other one.
            _unitOfWork.DiscardChanges();

            var rotated = await _refreshTokenRepository.GetByTokenHashAsync(tokenHash, cancellationToken);

            if (rotated is null || !rotated.IsRevoked)
            {
                throw SessionExpired();
            }

            return await AnswerRevokedTokenAsync(rotated, cancellationToken);
        }
    }

    /// <summary>
    /// A revoked token is either a concurrent refresh of a token rotated a moment ago, answered
    /// with the successor already issued, or a reused copy, which revokes the whole session.
    /// </summary>
    private async Task<AuthSessionDto> AnswerRevokedTokenAsync(
        RefreshToken revoked,
        CancellationToken cancellationToken)
    {
        var now = _timeProvider.GetUtcNow().UtcDateTime;

        if (revoked.WasRotatedWithin(_settings.RefreshTokenReuseLeeway, now)
            && revoked.ReplacedByTokenId is { } successorId)
        {
            // Accepted only while the successor itself is still usable, so a logout, a password
            // reset or a reuse detection that happened in between is never undone.
            var successor = await _refreshTokenRepository.GetByIdAsync(successorId, cancellationToken);

            if (successor is not null
                && successor.SessionId == revoked.SessionId
                && successor.IsActive(now))
            {
                return _authSessionService.ResumeWithSuccessor(successor);
            }
        }

        await _refreshTokenRepository.RevokeSessionAsync(
            revoked.SessionId,
            RefreshTokenRevocationReason.ReuseDetected,
            now,
            cancellationToken);
        await _unitOfWork.CommitAsync(cancellationToken);

        throw new UnauthorizedException(
            "Sua sessão foi encerrada. Faça login novamente.",
            "session_revoked");
    }

    private static UnauthorizedException SessionExpired() =>
        new("Sua sessão expirou. Faça login novamente.", "session_expired");
}
