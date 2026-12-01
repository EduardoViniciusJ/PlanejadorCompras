using PlanejadorCompras.Application.Exceptions;
using PlanejadorCompras.Application.Features.Ai;
using PlanejadorCompras.Application.Features.Ai.Contracts;
using PlanejadorCompras.Application.Services.Interfaces;

namespace PlanejadorCompras.Application.UseCases.Ai;

/// <summary>
/// Single door for every AI call: checks configuration, takes one unit of the user's
/// monthly quota before calling the provider and gives it back when the call fails.
/// The limit is the same for every user; there are no plans.
/// </summary>
public sealed class AiUsageService(
    IAiClient aiClient,
    IAiUsageStore usageStore,
    ICurrentUser currentUser,
    AiSettings settings,
    TimeProvider timeProvider)
{
    public bool IsEnabled => settings.IsConfigured && aiClient.IsConfigured;

    public void EnsureEnabled()
    {
        if (!IsEnabled)
        {
            throw new AiNotConfiguredException();
        }
    }

    public async Task<AiStatusResponseDto> GetStatusAsync(CancellationToken cancellationToken = default)
    {
        var period = CurrentPeriod();
        var limit = Math.Max(settings.MonthlyLimitPerUser, 0);
        var used = await usageStore.GetUsedAsync(currentUser.UserId, period, cancellationToken);

        return new AiStatusResponseDto(
            IsEnabled,
            used,
            limit,
            Math.Max(limit - used, 0),
            period.AddMonths(1),
            settings.EffectiveMaxFileBytes,
            settings.MaxInputCharacters);
    }

    /// <summary>
    /// Runs one provider call under the monthly limit. The quota unit is reserved first, so
    /// concurrent requests cannot go over the limit. It is given back only when the provider
    /// answered with an error, which is not billed. Every other outcome counts: an answer
    /// (even an unusable one), a timeout or a network failure.
    /// </summary>
    /// <param name="cancellationToken">
    /// Only cancels the reservation. Once reserved, the provider call runs under the server's
    /// own deadline (<see cref="AiSettings.ProviderCallTimeout"/>), not the caller's token: a
    /// client that disconnects mid-call would otherwise get the use back for a billed call.
    /// </param>
    public async Task<string> CompleteJsonAsync(AiJsonRequest request, CancellationToken cancellationToken = default)
    {
        EnsureEnabled();

        var userId = currentUser.UserId;
        var period = CurrentPeriod();
        var limit = Math.Max(settings.MonthlyLimitPerUser, 0);

        if (limit == 0 || !await usageStore.TryReserveAsync(userId, period, limit, cancellationToken))
        {
            throw new AiUsageLimitExceededException(limit, period.AddMonths(1));
        }

        using var deadline = new CancellationTokenSource(settings.ProviderCallTimeout);

        try
        {
            return await aiClient.CompleteJsonAsync(request, deadline.Token);
        }
        catch (AiProviderException exception) when (!exception.MayHaveBeenBilled)
        {
            await usageStore.ReleaseAsync(userId, period, CancellationToken.None);
            throw;
        }
        catch (OperationCanceledException exception) when (deadline.IsCancellationRequested)
        {
            throw AiProviderException.Interrupted(exception);
        }
    }

    private DateOnly CurrentPeriod()
    {
        var now = timeProvider.GetUtcNow();
        return new DateOnly(now.Year, now.Month, 1);
    }
}
