using PlanejadorCompras.Application.Services.Interfaces;
using PlanejadorCompras.Domain.Entities;
using PlanejadorCompras.Domain.Rules;

namespace PlanejadorCompras.Application.UseCases.QuotationRequest;

/// <summary>
/// Daily limits of quotation e-mails, kept in the database so that they hold across
/// instances and restarts: a total per user and a smaller one per recipient address.
/// A unit is reserved before sending and given back when the provider fails.
/// </summary>
public sealed class QuotationEmailQuota(IQuotationEmailUsageStore store)
{
    public async Task<QuotationEmailReservation?> TryReserveAsync(
        Guid userId,
        string recipientEmail,
        DateTime utcNow,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(recipientEmail);
        var day = QuotationEmailRules.DayOf(utcNow);
        var recipient = QuotationEmailRules.NormalizeRecipient(recipientEmail);
        if (recipient.Length > QuotationEmailRules.RecipientMaxLength)
        {
            return null;
        }

        if (!await store.TryReserveAsync(
                userId,
                day,
                QuotationEmailUsage.AllRecipients,
                QuotationEmailRules.DailyLimitPerUser,
                cancellationToken))
        {
            return null;
        }

        if (!await store.TryReserveAsync(
                userId,
                day,
                recipient,
                QuotationEmailRules.DailyLimitPerRecipient,
                cancellationToken))
        {
            await store.ReleaseAsync(userId, day, QuotationEmailUsage.AllRecipients, CancellationToken.None);
            return null;
        }

        return new QuotationEmailReservation(userId, day, recipient);
    }

    /// <summary>Gives the units back. Runs even when the request was cancelled.</summary>
    public async Task ReleaseAsync(QuotationEmailReservation reservation)
    {
        ArgumentNullException.ThrowIfNull(reservation);
        await store.ReleaseAsync(reservation.UserId, reservation.Day, reservation.Recipient, CancellationToken.None);
        await store.ReleaseAsync(
            reservation.UserId,
            reservation.Day,
            QuotationEmailUsage.AllRecipients,
            CancellationToken.None);
    }
}

public sealed record QuotationEmailReservation(Guid UserId, DateOnly Day, string Recipient);
