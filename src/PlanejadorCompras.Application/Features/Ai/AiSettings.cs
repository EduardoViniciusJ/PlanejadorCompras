namespace PlanejadorCompras.Application.Features.Ai;

/// <summary>
/// AI limits and provider options, read from the "Ai" configuration section.
/// The API key itself never leaves the infrastructure layer.
/// </summary>
public sealed record AiSettings
{
    public const string DefaultModel = "claude-haiku-5-5";
    public const int DefaultMonthlyLimitPerUser = 20;
    public const int DefaultTimeoutSeconds = 60;
    public const long DefaultMaxFileBytes = 5 * 1024 * 1024;
    public const long HardMaxFileBytes = 10 * 1024 * 1024;
    public const int DefaultMaxInputCharacters = 20_000;
    public const int DefaultMaxOutputTokens = 16_000;
    public const int DefaultMaxPdfPages = 20;

    public bool IsConfigured { get; init; }

    public string Model { get; init; } = DefaultModel;

    /// <summary>Reasoning effort sent to the provider; empty omits the parameter.</summary>
    public string Effort { get; init; } = "low";

    public int MonthlyLimitPerUser { get; init; } = DefaultMonthlyLimitPerUser;

    public int TimeoutSeconds { get; init; } = DefaultTimeoutSeconds;

    public long MaxFileBytes { get; init; } = DefaultMaxFileBytes;

    /// <summary>The file limit actually enforced: never above <see cref="HardMaxFileBytes"/>.</summary>
    public long EffectiveMaxFileBytes => Math.Clamp(MaxFileBytes, 1, HardMaxFileBytes);

    /// <summary>
    /// Deadline of one provider call, owned by the server. The caller's cancellation is not used:
    /// a request the client abandons keeps running so it is counted like any billed call.
    /// The default covers the provider timeout twice (the SDK retries once) plus a margin.
    /// </summary>
    public TimeSpan ProviderCallTimeout { get; init; } = ProviderCallTimeoutFor(DefaultTimeoutSeconds);

    public static TimeSpan ProviderCallTimeoutFor(int timeoutSeconds) =>
        TimeSpan.FromSeconds(Math.Clamp(timeoutSeconds, 5, 600) * 2 + 10);

    public int MaxInputCharacters { get; init; } = DefaultMaxInputCharacters;

    public int MaxOutputTokens { get; init; } = DefaultMaxOutputTokens;

    public int MaxPdfPages { get; init; } = DefaultMaxPdfPages;
}
