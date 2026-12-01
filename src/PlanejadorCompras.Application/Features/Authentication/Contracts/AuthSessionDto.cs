namespace PlanejadorCompras.Application.Features.Authentication.Contracts;

/// <summary>
/// Credentials of a login session: a short-lived access token (JWT) and the raw rotating refresh
/// token. Both only ever travel to the browser as HttpOnly cookies.
/// <see cref="RefreshToken"/> is null when the browser already holds the current refresh token
/// (a concurrent refresh answered with the successor another request just issued): the refresh
/// cookie must then be left untouched.
/// </summary>
public sealed record AuthSessionDto(
    string AccessToken,
    DateTime AccessTokenExpiresAtUtc,
    string? RefreshToken,
    DateTime RefreshTokenExpiresAtUtc);
