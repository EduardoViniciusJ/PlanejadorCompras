namespace PlanejadorCompras.Domain.Rules;

/// <summary>
/// Limits on the quotation e-mails a user can send. The addresses are typed by the user, so
/// without limits the feature could be used to send unsolicited e-mail in our name.
/// </summary>
public static class QuotationEmailRules
{
    /// <summary>E-mails one user can send in a day (Brasília), to all recipients together.</summary>
    public const int DailyLimitPerUser = 100;

    /// <summary>E-mails one user can send to the same address in a day.</summary>
    public const int DailyLimitPerRecipient = 5;

    /// <summary>A new link is not e-mailed to a supplier who received one less than this ago.</summary>
    public static readonly TimeSpan ResendCooldown = TimeSpan.FromMinutes(10);

    public const int RecipientMaxLength = SupplierRules.EmailMaxLength;

    /// <summary>Calendar day of <paramref name="utcNow"/> for a buyer in Brazil.</summary>
    public static DateOnly DayOf(DateTime utcNow) =>
        DateOnly.FromDateTime(utcNow + SupplierQuotationRules.DeadlineUtcOffset);

    public static string NormalizeRecipient(string email) =>
        email.Trim().ToLowerInvariant();
}
