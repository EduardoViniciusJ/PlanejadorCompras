namespace PlanejadorCompras.Application.UseCases.QuotationRequest;

/// <summary>
/// Name the supplier sees for the buyer (public page and e-mail). Accounts created with
/// e-mail and password have no name, and their session name is the e-mail address: that
/// address is never shown to the supplier as a name.
/// </summary>
public static class BuyerDisplayName
{
    public const string Fallback = "Comprador";

    public static string For(string? name) =>
        string.IsNullOrWhiteSpace(name) || name.Contains('@', StringComparison.Ordinal)
            ? Fallback
            : name.Trim();
}
