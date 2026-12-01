using Microsoft.EntityFrameworkCore;
using PlanejadorCompras.Application.Services.Interfaces;
using PlanejadorCompras.Infrastructure.Persistence;

namespace PlanejadorCompras.Infrastructure.Services;

/// <summary>
/// Daily quotation e-mail counters. Reserving is a single statement, so PostgreSQL serializes
/// concurrent requests on the row and a counter can never pass its limit.
/// </summary>
public sealed class QuotationEmailUsageStore(PlanejadorComprasDbContext context)
    : IQuotationEmailUsageStore
{
    public async Task<bool> TryReserveAsync(
        Guid userId,
        DateOnly day,
        string recipient,
        int limit,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(recipient);
        if (limit <= 0)
        {
            return false;
        }

        var id = Guid.NewGuid();

        // The conflicting row is locked and its latest count is checked against the limit;
        // when the limit was reached no row is updated and nothing is returned.
        var counts = await context.Database
            .SqlQuery<int>($"""
                INSERT INTO "QuotationEmailUsages" ("Id", "UserId", "Day", "Recipient", "SentCount", "UpdatedAt")
                VALUES ({id}, {userId}, {day}, {recipient}, 1, now())
                ON CONFLICT ("UserId", "Day", "Recipient") DO UPDATE
                    SET "SentCount" = "QuotationEmailUsages"."SentCount" + 1, "UpdatedAt" = now()
                    WHERE "QuotationEmailUsages"."SentCount" < {limit}
                RETURNING "SentCount" AS "Value"
                """)
            .ToListAsync(cancellationToken);

        return counts.Count == 1;
    }

    public async Task ReleaseAsync(
        Guid userId,
        DateOnly day,
        string recipient,
        CancellationToken cancellationToken = default) =>
        await context.Database.ExecuteSqlAsync(
            $"""
            UPDATE "QuotationEmailUsages"
            SET "SentCount" = "SentCount" - 1, "UpdatedAt" = now()
            WHERE "UserId" = {userId} AND "Day" = {day} AND "Recipient" = {recipient} AND "SentCount" > 0
            """,
            cancellationToken);
}
