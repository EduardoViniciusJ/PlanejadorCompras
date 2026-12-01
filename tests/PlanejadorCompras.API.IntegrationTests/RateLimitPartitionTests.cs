using System.Net;
using PlanejadorCompras.API.IntegrationTests.Infrastructure;

namespace PlanejadorCompras.API.IntegrationTests;

/// <summary>How requests are grouped by the rate limiter (audit findings M-N1 and B-N3).</summary>
[Collection(ApiCollection.Name)]
public sealed class RateLimitPartitionTests(ApiFixture fixture)
{
    private const int AiRequestsPerMinute = 20;
    private const int LoginRequestsPerMinute = 10;

    private readonly ApiFactory _api = fixture.Api;

    [Fact]
    public async Task AiLimit_IsCountedPerAccount_NotPerAddress()
    {
        // Two colleagues behind the same office address.
        const string sharedAddress = "172.16.99.1";
        var first = await SignedInBrowserAsync(sharedAddress);
        var second = await SignedInBrowserAsync(sharedAddress);

        for (var attempt = 0; attempt < AiRequestsPerMinute; attempt++)
        {
            Assert.NotEqual(HttpStatusCode.TooManyRequests, (await DraftListAsync(first)).StatusCode);
        }

        var blocked = await DraftListAsync(first);
        Assert.Equal(HttpStatusCode.TooManyRequests, blocked.StatusCode);
        Assert.Equal("rate_limited", await blocked.ReadErrorCodeAsync());

        // The first person's burst does not use up the second person's budget.
        Assert.NotEqual(HttpStatusCode.TooManyRequests, (await DraftListAsync(second)).StatusCode);
    }

    [Fact]
    public async Task AnonymousLimit_WithoutClientAddress_IsNotResetByChangingTheUserAgent()
    {
        // The test server has no remote address unless the test gives one, which is exactly the
        // case being checked: the client-chosen User-Agent must not become the partition key.
        var statuses = new List<HttpStatusCode>();

        for (var attempt = 0; attempt <= LoginRequestsPerMinute; attempt++)
        {
            var client = _api.CreateRawClient();
            client.DefaultRequestHeaders.Remove(ApiFactory.ClientIpHeader);
            client.DefaultRequestHeaders.UserAgent.ParseAdd($"agente-{Guid.NewGuid():N}/1.0");

            statuses.Add((await client.LoginAsync(AuthTestExtensions.NewEmail("sem-ip"), "qualquer-senha-1")).StatusCode);
        }

        Assert.Equal(HttpStatusCode.TooManyRequests, statuses[^1]);
    }

    private async Task<HttpClient> SignedInBrowserAsync(string address)
    {
        var browser = _api.CreateBrowser();
        await _api.SignUpAndLoginAsync(browser, AuthTestExtensions.NewEmail("ia"));

        browser.DefaultRequestHeaders.Remove(ApiFactory.ClientIpHeader);
        browser.DefaultRequestHeaders.Add(ApiFactory.ClientIpHeader, address);

        return browser;
    }

    private static Task<HttpResponseMessage> DraftListAsync(HttpClient client) =>
        client.PostAsync(
            "/api/ai/shopping-list-draft",
            new MultipartFormDataContent { { new StringContent("arroz, feijão e óleo"), "text" } });
}
