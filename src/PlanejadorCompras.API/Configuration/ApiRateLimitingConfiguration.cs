using System.IdentityModel.Tokens.Jwt;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using PlanejadorCompras.API.ErrorHandling;

namespace PlanejadorCompras.API.Configuration;

internal static class ApiRateLimitingConfiguration
{
    internal const string LoginPolicy = "auth-login";
    internal const string EmailPolicy = "auth-email";
    internal const string PublicQuotationReadPolicy = "public-quotation-read";
    internal const string PublicQuotationWritePolicy = "public-quotation-write";
    internal const string QuotationDeliveryPolicy = "quotation-delivery";
    internal const string AiPolicy = "ai";
    internal const string RefreshPolicy = "auth-refresh";

    internal static IServiceCollection AddApiRateLimiting(
        this IServiceCollection services)
    {
        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.OnRejected = (context, cancellationToken) =>
                new ValueTask(ApiProblemDetailsWriter.WriteAsync(
                    context.HttpContext,
                    StatusCodes.Status429TooManyRequests,
                    "Muitas tentativas em pouco tempo. Aguarde um instante e tente novamente.",
                    "rate_limited",
                    cancellationToken));

            options.AddPolicy(LoginPolicy, httpContext =>
                CreateFixedWindowPartition(httpContext, 10, TimeSpan.FromMinutes(1)));
            options.AddPolicy(EmailPolicy, httpContext =>
                CreateFixedWindowPartition(httpContext, 5, TimeSpan.FromMinutes(10)));
            // Public supplier link: no login, so the limit per address is what holds back
            // token guessing and automated submissions.
            options.AddPolicy(PublicQuotationReadPolicy, httpContext =>
                CreateFixedWindowPartition(httpContext, 30, TimeSpan.FromMinutes(1)));
            options.AddPolicy(PublicQuotationWritePolicy, httpContext =>
                CreateFixedWindowPartition(httpContext, 10, TimeSpan.FromMinutes(1)));
            // Issuing requests and links can send e-mail to addresses chosen by the user. Counted
            // per account, so changing networks does not reset it and colleagues behind the same
            // address do not share it. The daily e-mail quota is enforced in the database.
            options.AddPolicy(QuotationDeliveryPolicy, httpContext =>
                CreateFixedWindowPartition(GetUserPartitionKey(httpContext), 20, TimeSpan.FromMinutes(10)));
            // Burst protection for calls that cost money; the monthly limit per user is
            // enforced separately, in the database. Counted per account, not per address:
            // colleagues behind the same office NAT (or a proxy that is not trusted) must not
            // share one budget, and one person cannot get more by changing networks.
            options.AddPolicy(AiPolicy, httpContext =>
                CreateFixedWindowPartition(GetUserPartitionKey(httpContext), 20, TimeSpan.FromMinutes(1)));
            options.AddPolicy(RefreshPolicy, httpContext =>
                CreateFixedWindowPartition(httpContext, 120, TimeSpan.FromMinutes(1)));
        });

        return services;
    }

    private static RateLimitPartition<string> CreateFixedWindowPartition(
        HttpContext context,
        int permitLimit,
        TimeSpan window) =>
        CreateFixedWindowPartition(GetClientPartitionKey(context), permitLimit, window);

    private static RateLimitPartition<string> CreateFixedWindowPartition(
        string partitionKey,
        int permitLimit,
        TimeSpan window) =>
        RateLimitPartition.GetFixedWindowLimiter(
            partitionKey,
            _ => new FixedWindowRateLimiterOptions
            {
                AutoReplenishment = true,
                PermitLimit = permitLimit,
                QueueLimit = 0,
                Window = window
            });

    /// <summary>
    /// The authenticated account (the rate limiter runs after authentication). Falls back to the
    /// client address only if an anonymous request ever reaches a per-user policy.
    /// </summary>
    internal static string GetUserPartitionKey(HttpContext context)
    {
        var userId = context.User.Identity?.IsAuthenticated == true
            ? context.User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value
            : null;

        return string.IsNullOrWhiteSpace(userId)
            ? GetClientPartitionKey(context)
            : $"user:{userId}";
    }

    /// <summary>
    /// The client address. Without one (never the case behind Kestrel, which always knows the
    /// peer) every such request shares a single bucket: the User-Agent is chosen by the client,
    /// so keying on it would hand out a fresh bucket for every made-up value.
    /// </summary>
    internal static string GetClientPartitionKey(HttpContext context) =>
        context.Connection.RemoteIpAddress is { } address
            ? $"ip:{address}"
            : "ip:unknown";
}
