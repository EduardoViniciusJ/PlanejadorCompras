using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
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
                CreateUserFixedWindowPartition(httpContext, 20, TimeSpan.FromMinutes(10)));
            // Burst protection for calls that cost money; the monthly limit per user is
            // enforced separately, in the database.
            options.AddPolicy(AiPolicy, httpContext =>
                CreateFixedWindowPartition(httpContext, 20, TimeSpan.FromMinutes(1)));
            options.AddPolicy(RefreshPolicy, httpContext =>
                CreateFixedWindowPartition(httpContext, 120, TimeSpan.FromMinutes(1)));
        });

        return services;
    }

    private static RateLimitPartition<string> CreateFixedWindowPartition(
        HttpContext context,
        int permitLimit,
        TimeSpan window) =>
        RateLimitPartition.GetFixedWindowLimiter(
            GetClientPartitionKey(context),
            _ => new FixedWindowRateLimiterOptions
            {
                AutoReplenishment = true,
                PermitLimit = permitLimit,
                QueueLimit = 0,
                Window = window
            });

    /// <summary>
    /// Partition by signed-in user, falling back to the client address. Requires the rate
    /// limiter to run after authentication (see ApiApplicationPipeline).
    /// </summary>
    private static RateLimitPartition<string> CreateUserFixedWindowPartition(
        HttpContext context,
        int permitLimit,
        TimeSpan window) =>
        RateLimitPartition.GetFixedWindowLimiter(
            GetUserPartitionKey(context),
            _ => new FixedWindowRateLimiterOptions
            {
                AutoReplenishment = true,
                PermitLimit = permitLimit,
                QueueLimit = 0,
                Window = window
            });

    internal static string GetUserPartitionKey(HttpContext context)
    {
        var user = context.User;
        var userId = user.Identity?.IsAuthenticated == true
            ? user.FindFirst(JwtRegisteredClaimNames.Sub)?.Value
                ?? user.FindFirst(ClaimTypes.NameIdentifier)?.Value
            : null;

        return string.IsNullOrWhiteSpace(userId)
            ? "ip:" + GetClientPartitionKey(context)
            : "user:" + userId;
    }

    private static string GetClientPartitionKey(HttpContext context) =>
        context.Connection.RemoteIpAddress?.ToString()
        ?? context.Request.Headers.UserAgent.ToString()
        ?? "unknown";
}
