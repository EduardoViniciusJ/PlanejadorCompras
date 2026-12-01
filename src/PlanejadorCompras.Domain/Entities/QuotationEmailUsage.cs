namespace PlanejadorCompras.Domain.Entities;

/// <summary>
/// Daily counter of quotation e-mails sent by one user. There is one row with the user's
/// total for the day (<see cref="AllRecipients"/>) and one row per recipient address. The
/// counters are only changed through atomic SQL in the usage store.
/// </summary>
public sealed class QuotationEmailUsage
{
    /// <summary>Recipient key of the row that counts every e-mail of the user in the day.</summary>
    public const string AllRecipients = "*";

    private QuotationEmailUsage(
        Guid id,
        Guid userId,
        DateOnly day,
        string recipient,
        int sentCount,
        DateTime updatedAt)
    {
        Id = id;
        UserId = userId;
        Day = day;
        Recipient = recipient;
        SentCount = sentCount;
        UpdatedAt = updatedAt;
    }

    public Guid Id { get; private set; }

    public Guid UserId { get; private set; }

    /// <summary>Calendar day in Brasília time.</summary>
    public DateOnly Day { get; private set; }

    /// <summary>Normalized (trimmed, lower case) address, or <see cref="AllRecipients"/>.</summary>
    public string Recipient { get; private set; }

    public int SentCount { get; private set; }

    public DateTime UpdatedAt { get; private set; }
}
