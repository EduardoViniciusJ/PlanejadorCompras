using PlanejadorCompras.Domain.Rules;

namespace PlanejadorCompras.Domain.Entities;

public sealed class ItemQuote
{
    private ItemQuote(
        Guid id,
        Guid shoppingItemId,
        Guid supplierId,
        decimal unitPrice,
        DateTime createdAt)
    {
        Id = id;
        ShoppingItemId = shoppingItemId;
        SupplierId = supplierId;
        UnitPrice = unitPrice;
        CreatedAt = createdAt;
    }

    public Guid Id { get; private set; }

    public Guid ShoppingItemId { get; private set; }

    public Guid SupplierId { get; private set; }

    public decimal UnitPrice { get; private set; }

    public DateTime CreatedAt { get; private set; }

    /// <summary>Last change of the price. Null for quotes never changed after creation.</summary>
    public DateTime? UpdatedAt { get; private set; }

    /// <summary>When the price was last written, by the buyer or by a supplier answer.</summary>
    public DateTime LastModifiedAt => UpdatedAt ?? CreatedAt;

    public static ItemQuote Create(
        Guid shoppingItemId,
        Guid supplierId,
        decimal unitPrice,
        DateTime? createdAtUtc = null)
    {
        ArgumentOutOfRangeException.ThrowIfEqual(shoppingItemId, Guid.Empty);
        ArgumentOutOfRangeException.ThrowIfEqual(supplierId, Guid.Empty);
        EnsureValidUnitPrice(unitPrice);

        return new ItemQuote(
            Guid.NewGuid(),
            shoppingItemId,
            supplierId,
            unitPrice,
            createdAtUtc ?? DateTime.UtcNow);
    }

    public void Update(
        Guid shoppingItemId,
        Guid supplierId,
        decimal unitPrice,
        DateTime? updatedAtUtc = null)
    {
        ArgumentOutOfRangeException.ThrowIfEqual(shoppingItemId, Guid.Empty);
        ArgumentOutOfRangeException.ThrowIfEqual(supplierId, Guid.Empty);
        EnsureValidUnitPrice(unitPrice);

        ShoppingItemId = shoppingItemId;
        SupplierId = supplierId;
        UnitPrice = unitPrice;
        UpdatedAt = updatedAtUtc ?? DateTime.UtcNow;
    }

    private static void EnsureValidUnitPrice(decimal unitPrice)
    {
        if (unitPrice < ItemQuoteRules.MinimumUnitPrice
            || unitPrice > ItemQuoteRules.MaximumUnitPrice)
        {
            throw new ArgumentOutOfRangeException(
                nameof(unitPrice),
                $"Unit price must be between {ItemQuoteRules.MinimumUnitPrice} "
                + $"and {ItemQuoteRules.MaximumUnitPrice}.");
        }
    }
}
