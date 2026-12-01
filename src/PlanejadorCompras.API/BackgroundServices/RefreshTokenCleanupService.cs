using System.Globalization;
using PlanejadorCompras.Domain.Repositories.RefreshToken;

namespace PlanejadorCompras.API.BackgroundServices;

/// <summary>
/// Periodically deletes refresh tokens that can never be used again (expired, or from sessions
/// that were logged out or revoked). Logins already clean the user's own tokens; this covers the
/// people who never log in again, so the table does not grow forever.
/// </summary>
public sealed class RefreshTokenCleanupService : BackgroundService
{
    public const string IntervalKey = "Authentication:RefreshToken:CleanupIntervalMinutes";
    private const int DefaultIntervalMinutes = 360;

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<RefreshTokenCleanupService> _logger;
    private readonly TimeSpan _interval;

    public RefreshTokenCleanupService(
        IServiceScopeFactory scopeFactory,
        TimeProvider timeProvider,
        IConfiguration configuration,
        ILogger<RefreshTokenCleanupService> logger)
    {
        _scopeFactory = scopeFactory;
        _timeProvider = timeProvider;
        _logger = logger;
        _interval = ReadInterval(configuration);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (_interval <= TimeSpan.Zero)
        {
            return;
        }

        using var timer = new PeriodicTimer(_interval, _timeProvider);

        do
        {
            await RunOnceAsync(stoppingToken);
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    /// <summary>One cleanup pass. Failures are logged and retried on the next tick.</summary>
    public async Task<int> RunOnceAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var scope = _scopeFactory.CreateScope();
            var repository = scope.ServiceProvider.GetRequiredService<IRefreshTokenRepository>();
            var removed = await repository.RemoveStaleAsync(
                userId: null,
                _timeProvider.GetUtcNow().UtcDateTime,
                cancellationToken);

            if (removed > 0)
            {
                _logger.LogInformation("Removed {Count} stale refresh tokens.", removed);
            }

            return removed;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _logger.LogWarning(exception, "Refresh token cleanup failed; it will run again on the next interval.");
            return 0;
        }
    }

    private static TimeSpan ReadInterval(IConfiguration configuration)
    {
        var raw = configuration[IntervalKey];

        if (string.IsNullOrWhiteSpace(raw))
        {
            return TimeSpan.FromMinutes(DefaultIntervalMinutes);
        }

        if (!int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var minutes) || minutes < 0)
        {
            throw new InvalidOperationException(
                $"Invalid configuration '{IntervalKey}': expected a whole number of minutes (0 turns the cleanup off).");
        }

        return TimeSpan.FromMinutes(minutes);
    }
}
