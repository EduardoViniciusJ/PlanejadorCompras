using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using PlanejadorCompras.API.IntegrationTests.Infrastructure;

namespace PlanejadorCompras.API.IntegrationTests;

/// <summary>
/// A registration whose confirmation e-mail failed must not leave the account stuck, and the
/// resend route must not reveal which addresses have an account.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class EmailConfirmationResendTests(ApiFixture fixture)
{
    private const string ResendPath = "/api/auth/resend-confirmation";

    private readonly ApiFactory _api = fixture.Api;

    [Fact]
    public async Task Register_ShouldAnswerNormally_WhenTheConfirmationEmailFails_AndResendShouldUnblockTheAccount()
    {
        var browser = _api.CreateBrowser();
        var email = AuthTestExtensions.NewEmail("stuck");
        _api.Emails.FailDeliveriesTo(email);

        // The e-mail provider is down: the account is created, but the answer is the same as
        // always (a 500 here would also reveal that this address was new).
        var register = await browser.RegisterAsync(email);
        Assert.Equal(HttpStatusCode.OK, register.StatusCode);
        Assert.Empty(_api.Emails.SentTo(email));

        var login = await browser.LoginAsync(email);
        Assert.Equal(HttpStatusCode.Forbidden, login.StatusCode);
        Assert.Equal("email_not_confirmed", await login.ReadErrorCodeAsync());

        _api.Emails.RestoreDeliveriesTo(email);
        var resend = await browser.PostAsJsonAsync(ResendPath, new { email });
        Assert.Equal(HttpStatusCode.OK, resend.StatusCode);
        Assert.Single(_api.Emails.SentTo(email));

        var confirmation = await browser.PostAsJsonAsync(
            "/api/auth/confirm-email",
            new { token = _api.Emails.LastTokenSentTo(email) });
        Assert.Equal(HttpStatusCode.OK, confirmation.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await browser.LoginAsync(email)).StatusCode);
    }

    [Fact]
    public async Task Resend_ShouldAnswerTheSameWay_ForUnknownConfirmedAndPendingAccounts()
    {
        var pending = AuthTestExtensions.NewEmail("pending");
        var confirmed = AuthTestExtensions.NewEmail("confirmed");
        var unknown = AuthTestExtensions.NewEmail("unknown");

        // Registrations come from other clients, so this one's rate limit only counts the resends.
        (await _api.CreateBrowser().RegisterAsync(pending)).EnsureSuccessStatusCode();
        await _api.RegisterConfirmedAsync(_api.CreateBrowser(), confirmed);
        var sentBefore = (_api.Emails.SentTo(pending).Count, _api.Emails.SentTo(confirmed).Count);

        var client = _api.CreateBrowser();
        var forUnknown = await client.PostAsJsonAsync(ResendPath, new { email = unknown });
        var forConfirmed = await client.PostAsJsonAsync(ResendPath, new { email = confirmed });
        var forPending = await client.PostAsJsonAsync(ResendPath, new { email = pending });

        Assert.Equal(HttpStatusCode.OK, forUnknown.StatusCode);
        Assert.Equal(HttpStatusCode.OK, forConfirmed.StatusCode);
        Assert.Equal(HttpStatusCode.OK, forPending.StatusCode);

        var unknownBody = await ReadMessageAsync(forUnknown);
        Assert.Equal(unknownBody, await ReadMessageAsync(forConfirmed));
        Assert.Equal(unknownBody, await ReadMessageAsync(forPending));

        Assert.Empty(_api.Emails.SentTo(unknown));
        Assert.Equal(sentBefore.Item2, _api.Emails.SentTo(confirmed).Count);
        // Registered a moment ago: still inside the cooldown, so no second e-mail yet.
        Assert.Equal(sentBefore.Item1, _api.Emails.SentTo(pending).Count);
    }

    [Fact]
    public async Task Resend_ShouldSendAtMostOneEmailPerCooldown_ToTheSameAccount()
    {
        var email = AuthTestExtensions.NewEmail("flood");
        _api.Emails.FailDeliveriesTo(email);
        (await _api.CreateBrowser().RegisterAsync(email)).EnsureSuccessStatusCode();
        _api.Emails.RestoreDeliveriesTo(email);

        // Different clients (IPs), so the per-IP rate limit is not what stops them.
        for (var attempt = 0; attempt < 3; attempt++)
        {
            var response = await _api.CreateBrowser().PostAsJsonAsync(ResendPath, new { email });
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }

        // The failed registration left no token (its link never arrived), so the first resend
        // goes out right away; the next ones fall inside the cooldown.
        Assert.Single(_api.Emails.SentTo(email));
    }

    [Fact]
    public async Task Resend_ShouldBeRateLimitedPerClient()
    {
        var client = _api.CreateBrowser();
        HttpResponseMessage? last = null;

        for (var attempt = 0; attempt < 6; attempt++)
        {
            last = await client.PostAsJsonAsync(ResendPath, new { email = AuthTestExtensions.NewEmail("limit") });
        }

        Assert.Equal(HttpStatusCode.TooManyRequests, last!.StatusCode);
    }

    private static async Task<string?> ReadMessageAsync(HttpResponseMessage response)
    {
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        return body.GetProperty("message").GetString();
    }
}
