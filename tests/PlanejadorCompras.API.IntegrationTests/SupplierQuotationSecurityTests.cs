using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using PlanejadorCompras.API.IntegrationTests.Infrastructure;
using PlanejadorCompras.Domain.Entities;
using PlanejadorCompras.Infrastructure.Services;

namespace PlanejadorCompras.API.IntegrationTests;

/// <summary>
/// Public supplier link and quotation e-mail, end to end against PostgreSQL: the token never
/// reaches the logs, concurrent answers never duplicate prices and the delivery limits hold.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class SupplierQuotationSecurityTests(ApiFixture fixture)
{
    private const string TokenHeader = "X-Quotation-Token";

    private readonly ApiFactory _api = fixture.Api;

    [Fact]
    public async Task PublicLink_ShouldNeverWriteTheTokenToTheLogs()
    {
        var logs = new CapturingLoggerProvider();
        await using var api = _api.WithWebHostBuilder(builder => builder.ConfigureLogging(logging =>
        {
            // Everything, including the per-request messages and scopes that carry the path.
            logging.SetMinimumLevel(LogLevel.Trace);
            logging.AddFilter(_ => true);
            logging.AddProvider(logs);
        }));
        var browser = api.CreateClient();
        browser.DefaultRequestHeaders.Add(ApiFactory.ClientIpHeader, "10.250.0.1");
        browser.DefaultRequestHeaders.Add("X-Requested-With", "XmlHttpRequest");
        var issued = await IssueQuotationAsync(api.Services, browser);

        var read = await PublicGetAsync(browser, issued.Token);
        var answer = await PublicAnswerAsync(browser, issued.Token, issued.ItemId, 12.34m);
        var unknown = await PublicGetAsync(browser, issued.Token[..^4] + "AAAA");

        Assert.Equal(HttpStatusCode.OK, read.StatusCode);
        Assert.Equal(HttpStatusCode.OK, answer.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        // The capture does see request paths: a token in the path would be caught here.
        Assert.Contains(logs.Entries, entry => entry.Contains("/api/public/quotation/response", StringComparison.Ordinal));
        Assert.DoesNotContain(logs.Entries, entry => entry.Contains(issued.Token[..20], StringComparison.Ordinal));
    }

    [Fact]
    public async Task PublicLink_ShouldNotAcceptTheTokenInThePath()
    {
        var browser = _api.CreateBrowser();
        var issued = await IssueQuotationAsync(_api.Services, browser);

        var response = await _api.CreateBrowser().GetAsync($"/api/public/quotation/{issued.Token}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task ConcurrentAnswers_ShouldNeverDuplicateThePriceInThePriceMap()
    {
        var browser = _api.CreateBrowser();
        var issued = await IssueQuotationAsync(_api.Services, browser);

        var responses = await Task.WhenAll(Enumerable.Range(0, 8).Select(index =>
            PublicAnswerAsync(_api.CreateBrowser(), issued.Token, issued.ItemId, 10m + index)));
        var statuses = responses.Select(response => response.StatusCode).ToList();

        Assert.DoesNotContain(HttpStatusCode.InternalServerError, statuses);
        Assert.Contains(HttpStatusCode.OK, statuses);
        Assert.All(statuses, status => Assert.True(
            status is HttpStatusCode.OK or HttpStatusCode.Conflict,
            $"Unexpected status {status}."));

        await using var context = ApiFixture.CreateDbContext(fixture.ConnectionString);
        Assert.Equal(1, await context.ItemQuotes.CountAsync(quote =>
            quote.ShoppingItemId == issued.ShoppingItemId && quote.SupplierId == issued.SupplierId));
        Assert.Equal(1, await context.SupplierQuotationResponseItems.CountAsync(item =>
            item.QuotationRequestItemId == issued.ItemId));
    }

    [Fact]
    public async Task SupplierQuotation_ShouldRejectASaveBasedOnAStaleCopy()
    {
        var browser = _api.CreateBrowser();
        var issued = await IssueQuotationAsync(_api.Services, browser);

        await using var first = ApiFixture.CreateDbContext(fixture.ConnectionString);
        await using var second = ApiFixture.CreateDbContext(fixture.ConnectionString);
        var firstCopy = await first.SupplierQuotations.SingleAsync(quotation => quotation.Id == issued.SupplierQuotationId);
        var secondCopy = await second.SupplierQuotations.SingleAsync(quotation => quotation.Id == issued.SupplierQuotationId);

        firstCopy.MarkViewed(DateTime.UtcNow);
        await first.SaveChangesAsync();
        secondCopy.Revoke(DateTime.UtcNow);

        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => second.SaveChangesAsync());
    }

    [Fact]
    public async Task QuotationDeliveryLimit_ShouldFollowTheUserAcrossAddresses_AndNotBlockOtherUsers()
    {
        var sameAddress = "10.251.0.1";
        var userA = await SignedInClientAsync(sameAddress);
        var path = $"/api/quotation-requests/{Guid.NewGuid()}/supplier-quotations/{Guid.NewGuid()}/link";

        // The policy allows 20 calls per 10 minutes; unknown ids still count.
        for (var call = 0; call < 20; call++)
        {
            Assert.Equal(HttpStatusCode.NotFound, (await userA.Client.PostAsJsonAsync(path, new { })).StatusCode);
        }

        Assert.Equal(HttpStatusCode.TooManyRequests, (await userA.Client.PostAsJsonAsync(path, new { })).StatusCode);

        // Same account from another network: still limited.
        var userAElsewhere = CreateClient("10.251.0.2");
        userAElsewhere.DefaultRequestHeaders.Add("Cookie", userA.Cookies.AccessCookieHeader);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await userAElsewhere.PostAsJsonAsync(path, new { })).StatusCode);

        // Another account behind the same address: not affected.
        var userB = await SignedInClientAsync(sameAddress);
        Assert.Equal(HttpStatusCode.NotFound, (await userB.Client.PostAsJsonAsync(path, new { })).StatusCode);
    }

    [Fact]
    public async Task EmailUsageStore_ShouldNeverPassTheLimit_UnderConcurrency()
    {
        var browser = _api.CreateBrowser();
        var email = AuthTestExtensions.NewEmail("quota");
        await _api.SignUpAndLoginAsync(browser, email);
        Guid userId;
        await using (var lookup = ApiFixture.CreateDbContext(fixture.ConnectionString))
        {
            userId = await lookup.Users.Where(user => user.Email == email).Select(user => user.Id).SingleAsync();
        }

        const int limit = 5;
        var day = new DateOnly(2026, 11, 30);
        using var start = new ManualResetEventSlim(false);
        var attempts = Enumerable.Range(0, 30)
            .Select(_ => Task.Run(async () =>
            {
                await using var context = ApiFixture.CreateDbContext(fixture.ConnectionString);
                start.Wait();
                return await new QuotationEmailUsageStore(context)
                    .TryReserveAsync(userId, day, "fornecedor@example.test", limit);
            }))
            .ToArray();

        start.Set();
        var results = await Task.WhenAll(attempts);

        await using var verification = ApiFixture.CreateDbContext(fixture.ConnectionString);
        Assert.Equal(limit, results.Count(reserved => reserved));
        var row = await verification.QuotationEmailUsages.SingleAsync(usage =>
            usage.UserId == userId && usage.Day == day && usage.Recipient == "fornecedor@example.test");
        Assert.Equal(limit, row.SentCount);

        await new QuotationEmailUsageStore(verification).ReleaseAsync(userId, day, "fornecedor@example.test");
        Assert.True(await new QuotationEmailUsageStore(verification)
            .TryReserveAsync(userId, day, "fornecedor@example.test", limit));
        Assert.False(await new QuotationEmailUsageStore(verification)
            .TryReserveAsync(userId, day, "fornecedor@example.test", limit));
    }

    private HttpClient CreateClient(string ip)
    {
        var client = _api.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            HandleCookies = false
        });
        client.DefaultRequestHeaders.Add(ApiFactory.ClientIpHeader, ip);
        client.DefaultRequestHeaders.Add("X-Requested-With", "XmlHttpRequest");
        return client;
    }

    private async Task<(HttpClient Client, SessionCookies Cookies)> SignedInClientAsync(string ip)
    {
        var email = AuthTestExtensions.NewEmail("delivery");
        var setup = _api.CreateBrowser();
        await _api.RegisterConfirmedAsync(setup, email);
        var login = await setup.LoginAsync(email);
        login.EnsureSuccessStatusCode();
        var cookies = login.ReadSessionCookies();

        var client = CreateClient(ip);
        client.DefaultRequestHeaders.Add("Cookie", cookies.AccessCookieHeader);
        return (client, cookies);
    }

    private static Task<HttpResponseMessage> PublicGetAsync(HttpClient client, string token)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, "/api/public/quotation");
        request.Headers.Add(TokenHeader, token);
        return client.SendAsync(request);
    }

    private static Task<HttpResponseMessage> PublicAnswerAsync(
        HttpClient client,
        string token,
        Guid itemId,
        decimal unitPrice)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/public/quotation/response")
        {
            Content = JsonContent.Create(new { prices = new[] { new { itemId, unitPrice } } })
        };
        request.Headers.Add(TokenHeader, token);
        return client.SendAsync(request);
    }

    /// <summary>Signs a buyer up and issues a request with one item for one supplier.</summary>
    private async Task<IssuedQuotation> IssueQuotationAsync(IServiceProvider services, HttpClient browser)
    {
        var email = AuthTestExtensions.NewEmail("buyer");
        if (services == _api.Services)
        {
            await _api.SignUpAndLoginAsync(browser, email);
        }
        else
        {
            // A derived host shares the database and the captured e-mails of the base one.
            await _api.RegisterConfirmedAsync(_api.CreateBrowser(), email);
            (await browser.LoginAsync(email)).EnsureSuccessStatusCode();
        }

        var supplier = await ReadJsonAsync(await browser.PostAsJsonAsync(
            "/api/suppliers",
            new { name = $"Fornecedor {Guid.NewGuid():N}" }));
        var list = await ReadJsonAsync(await browser.PostAsJsonAsync(
            "/api/shopping-lists",
            new { name = "Lista da cotação" }));
        var listId = list.GetProperty("id").GetGuid();
        var item = await ReadJsonAsync(await browser.PostAsJsonAsync(
            "/api/shopping-items",
            new { shoppingListId = listId, name = "Arroz 5 kg", quantity = 10, unit = "un" }));
        var supplierId = supplier.GetProperty("id").GetGuid();
        var request = await ReadJsonAsync(await browser.PostAsJsonAsync(
            $"/api/shopping-lists/{listId}/quotation-requests",
            new { supplierIds = new[] { supplierId } }));

        var supplierQuotation = request.GetProperty("suppliers")[0];
        var linkUrl = supplierQuotation.GetProperty("linkUrl").GetString()!;
        return new IssuedQuotation(
            linkUrl[(linkUrl.LastIndexOf('/') + 1)..],
            request.GetProperty("items")[0].GetProperty("id").GetGuid(),
            item.GetProperty("id").GetGuid(),
            supplierId,
            supplierQuotation.GetProperty("id").GetGuid());
    }

    private static async Task<JsonElement> ReadJsonAsync(HttpResponseMessage response)
    {
        Assert.True(
            response.IsSuccessStatusCode,
            $"{(int)response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private sealed record IssuedQuotation(
        string Token,
        Guid ItemId,
        Guid ShoppingItemId,
        Guid SupplierId,
        Guid SupplierQuotationId);

    /// <summary>Keeps every message and every scope value written while the host runs.</summary>
    private sealed class CapturingLoggerProvider : ILoggerProvider
    {
        public ConcurrentQueue<string> Entries { get; } = new();

        public ILogger CreateLogger(string categoryName) => new CapturingLogger(this, categoryName);

        public void Dispose()
        {
        }

        private sealed class CapturingLogger(CapturingLoggerProvider provider, string category) : ILogger
        {
            public IDisposable BeginScope<TState>(TState state) where TState : notnull
            {
                provider.Entries.Enqueue($"{category} scope: {Describe(state)}");
                return NullScope.Instance;
            }

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(
                LogLevel logLevel,
                EventId eventId,
                TState state,
                Exception? exception,
                Func<TState, Exception?, string> formatter)
            {
                provider.Entries.Enqueue(
                    $"{category} {logLevel}: {formatter(state, exception)} {Describe(state)} {exception}");
            }

            private static string Describe<TState>(TState state) =>
                state is IEnumerable<KeyValuePair<string, object?>> values
                    ? string.Join(", ", values.Select(pair => $"{pair.Key}={pair.Value}"))
                    : state?.ToString() ?? string.Empty;
        }

        private sealed class NullScope : IDisposable
        {
            public static readonly NullScope Instance = new();

            public void Dispose()
            {
            }
        }
    }
}
