using System.Globalization;
using Microsoft.Extensions.Configuration;
using PlanejadorCompras.Application.Services;

namespace PlanejadorCompras.Infrastructure.Services;

/// <summary>
/// Reads the refresh token settings. A value that is present but invalid stops the API at startup
/// instead of silently falling back to a default nobody chose.
/// </summary>
public static class SessionSettingsFactory
{
    public const string LifetimeKey = "Authentication:RefreshToken:ExpiresInDays";
    public const string ReuseLeewayKey = "Authentication:RefreshToken:ReuseLeewaySeconds";

    /// <summary>
    /// Upper bound of the reuse leeway. Inside the window a rotated refresh token still gets the
    /// session's current access token, so a stolen copy is only ever accepted for this long.
    /// </summary>
    public const int MaximumReuseLeewaySeconds = 30;

    public static SessionSettings Create(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        var defaults = SessionSettings.Default;

        var lifetime = ReadInteger(configuration, LifetimeKey, minimum: 1, maximum: 365) is { } days
            ? TimeSpan.FromDays(days)
            : defaults.RefreshTokenLifetime;

        var leeway = ReadInteger(configuration, ReuseLeewayKey, minimum: 0, maximum: MaximumReuseLeewaySeconds) is { } seconds
            ? TimeSpan.FromSeconds(seconds)
            : defaults.RefreshTokenReuseLeeway;

        return new SessionSettings(lifetime, leeway);
    }

    private static int? ReadInteger(IConfiguration configuration, string key, int minimum, int maximum)
    {
        var raw = configuration[key];

        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        if (!int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value)
            || value < minimum
            || value > maximum)
        {
            throw new InvalidOperationException(
                $"Invalid configuration '{key}': expected a whole number from {minimum} to {maximum}.");
        }

        return value;
    }
}
