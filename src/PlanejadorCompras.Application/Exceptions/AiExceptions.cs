using System.Net;

namespace PlanejadorCompras.Application.Exceptions;

public sealed class AiNotConfiguredException : AppException
{
    public AiNotConfiguredException()
        : base(
            "IA não configurada neste servidor.",
            HttpStatusCode.ServiceUnavailable,
            "ai_not_configured")
    {
    }
}

public sealed class AiUsageLimitExceededException : AppException
{
    public AiUsageLimitExceededException(int limit, DateOnly renewsOn)
        : base(
            $"Você já usou os {limit} usos de IA deste mês. O limite renova em {renewsOn:dd/MM/yyyy}.",
            HttpStatusCode.TooManyRequests,
            "ai_usage_limit_exceeded")
    {
        Limit = limit;
        RenewsOn = renewsOn;
    }

    public int Limit { get; }

    public DateOnly RenewsOn { get; }

    public override IReadOnlyDictionary<string, object?> Extensions =>
        new Dictionary<string, object?>
        {
            ["limit"] = Limit,
            ["renewsOn"] = RenewsOn.ToString("yyyy-MM-dd")
        };
}

/// <summary>
/// The provider call failed. When the provider itself answered with an error (rejected key,
/// overload, invalid request) nothing was billed and the use is given back. When the call was
/// interrupted (timeout, network failure) the provider may have processed and billed it, so
/// the use stays counted; otherwise abandoning calls halfway would make the limit free to bypass.
/// </summary>
public sealed class AiProviderException : AppException
{
    private const string UnavailableMessage = "A IA está indisponível no momento. Tente novamente em instantes.";

    private AiProviderException(
        string message,
        HttpStatusCode statusCode,
        string errorCode,
        bool mayHaveBeenBilled,
        Exception? innerException)
        : base(message, statusCode, errorCode, innerException)
    {
        MayHaveBeenBilled = mayHaveBeenBilled;
    }

    /// <summary>False only when the provider answered with an error, which it does not bill.</summary>
    public bool MayHaveBeenBilled { get; }

    /// <summary>The provider refused the call (key, permission, model): nothing was billed.</summary>
    public static AiProviderException Unavailable(Exception? innerException = null) =>
        new(UnavailableMessage, HttpStatusCode.ServiceUnavailable, "ai_unavailable", false, innerException);

    /// <summary>The call did not complete (timeout, network): it may have been billed.</summary>
    public static AiProviderException Interrupted(Exception? innerException = null) =>
        new(UnavailableMessage, HttpStatusCode.ServiceUnavailable, "ai_unavailable", true, innerException);

    public static AiProviderException Busy(Exception? innerException = null) =>
        new(
            "A IA está sobrecarregada no momento. Tente novamente em alguns minutos.",
            HttpStatusCode.ServiceUnavailable,
            "ai_busy",
            false,
            innerException);

    public static AiProviderException Rejected(Exception? innerException = null) =>
        new(
            "A IA não conseguiu processar este conteúdo. Confira o arquivo ou envie o texto.",
            HttpStatusCode.UnprocessableEntity,
            "ai_rejected_input",
            false,
            innerException);
}

/// <summary>The provider answered, but the answer cannot be used. The use is counted.</summary>
public sealed class AiUnusableResponseException : AppException
{
    private AiUnusableResponseException(string message, string errorCode, Exception? innerException)
        : base(message, HttpStatusCode.UnprocessableEntity, errorCode, innerException)
    {
    }

    public static AiUnusableResponseException Unreadable(Exception? innerException = null) =>
        new(
            "A IA não conseguiu ler este conteúdo. Tente outro arquivo ou cole o texto.",
            "ai_unusable_response",
            innerException);

    public static AiUnusableResponseException TooLong() =>
        new(
            "O conteúdo é longo demais para uma leitura só. Envie em partes menores.",
            "ai_response_truncated",
            null);
}
