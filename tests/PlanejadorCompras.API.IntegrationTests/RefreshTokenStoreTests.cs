using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using PlanejadorCompras.API.BackgroundServices;
using PlanejadorCompras.API.IntegrationTests.Infrastructure;
using PlanejadorCompras.Application.Exceptions;
using PlanejadorCompras.Domain.Entities;
using PlanejadorCompras.Domain.Security;
using PlanejadorCompras.Infrastructure.Persistence;

namespace PlanejadorCompras.API.IntegrationTests;

/// <summary>
/// Refresh token persistence against the real PostgreSQL: concurrent rotation (row version on
/// xmin) and the cleanup of tokens that can never be used again.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class RefreshTokenStoreTests(ApiFixture fixture)
{
    private readonly ApiFactory _api = fixture.Api;

    [Fact]
    public async Task Rotation_ShouldFailForTheSecondWriter_WhenTwoRequestsRotateTheSameToken()
    {
        var browser = _api.CreateBrowser();
        var session = await _api.SignUpAndLoginAsync(browser, AuthTestExtensions.NewEmail("race"));
        var tokenHash = SecretToken.Hash(session.RefreshToken);
        var lifetime = TimeSpan.FromDays(30);
        var now = DateTime.UtcNow;

        // Both "requests" read the token before either of them commits.
        await using var first = ApiFixture.CreateDbContext(fixture.ConnectionString);
        await using var second = ApiFixture.CreateDbContext(fixture.ConnectionString);
        var firstRead = await first.RefreshTokens.SingleAsync(token => token.TokenHash == tokenHash);
        var secondRead = await second.RefreshTokens.SingleAsync(token => token.TokenHash == tokenHash);

        var (firstSuccessor, _) = firstRead.Rotate(now, lifetime);
        first.RefreshTokens.Add(firstSuccessor);
        await new UnitOfWork(first).CommitAsync();

        var (secondSuccessor, _) = secondRead.Rotate(now, lifetime);
        second.RefreshTokens.Add(secondSuccessor);

        // Without the row version the second commit succeeds too and the session forks into two
        // live chains, so a stolen copy could keep refreshing alongside the owner.
        await Assert.ThrowsAsync<ConcurrencyConflictException>(() => new UnitOfWork(second).CommitAsync());

        await using var check = ApiFixture.CreateDbContext(fixture.ConnectionString);
        var sessionId = firstRead.SessionId;
        var active = await check.RefreshTokens
            .Where(token => token.SessionId == sessionId && token.RevokedAt == null)
            .ToListAsync();
        var single = Assert.Single(active);
        Assert.Equal(firstSuccessor.Id, single.Id);

        var rotated = await check.RefreshTokens.SingleAsync(token => token.TokenHash == tokenHash);
        Assert.Equal(firstSuccessor.Id, rotated.ReplacedByTokenId);
    }

    [Fact]
    public async Task Refresh_ShouldStillRotateThroughTheApi_WithTheRowVersion()
    {
        var browser = _api.CreateBrowser();
        await _api.SignUpAndLoginAsync(browser, AuthTestExtensions.NewEmail("rotate"));

        Assert.Equal(HttpStatusCode.NoContent, (await browser.RefreshAsync()).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await browser.RefreshAsync()).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await browser.GetMeAsync()).StatusCode);
    }

    [Fact]
    public async Task Cleanup_ShouldDeleteExpiredAndDeadSessions_ButKeepRotatedTokensOfLiveSessions()
    {
        var email = AuthTestExtensions.NewEmail("cleanup");
        var liveBrowser = _api.CreateBrowser();
        await _api.SignUpAndLoginAsync(liveBrowser, email);
        Assert.Equal(HttpStatusCode.NoContent, (await liveBrowser.RefreshAsync()).StatusCode);

        var loggedOutBrowser = _api.CreateBrowser();
        Assert.Equal(HttpStatusCode.OK, (await loggedOutBrowser.LoginAsync(email)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await loggedOutBrowser.LogoutAsync()).StatusCode);

        Guid userId;
        await using (var db = ApiFixture.CreateDbContext(fixture.ConnectionString))
        {
            var user = await db.Users.SingleAsync(candidate => candidate.Email == email);
            userId = user.Id;

            // A session whose only token expired long ago and was never used again.
            var (expired, _) = RefreshToken.StartSession(
                userId,
                "Sessão antiga",
                DateTime.UtcNow.AddDays(-40),
                TimeSpan.FromDays(30));
            db.RefreshTokens.Add(expired);
            await db.SaveChangesAsync();
        }

        var cleanup = _api.Services.GetServices<IHostedService>().OfType<RefreshTokenCleanupService>().Single();
        var removed = await cleanup.RunOnceAsync(CancellationToken.None);

        await using var check = ApiFixture.CreateDbContext(fixture.ConnectionString);
        var remaining = await check.RefreshTokens
            .Where(token => token.UserId == userId)
            .ToListAsync();

        // Live session: the rotated token (kept to detect reuse) and its active successor.
        Assert.Equal(2, remaining.Count);
        Assert.Single(remaining, token => token.RevokedAt == null && token.ExpiresAt > DateTime.UtcNow);
        Assert.Single(remaining, token => token.RevocationReason == RefreshTokenRevocationReason.Rotated);
        Assert.Single(remaining.Select(token => token.SessionId).Distinct());
        Assert.True(removed >= 2);

        // The live session keeps working after the cleanup.
        Assert.Equal(HttpStatusCode.NoContent, (await liveBrowser.RefreshAsync()).StatusCode);
    }

    [Fact]
    public void RefreshTokens_ShouldBeIndexedBySessionId()
    {
        using var scope = _api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PlanejadorComprasDbContext>();
        var entity = db.Model.FindEntityType(typeof(RefreshToken))!;

        Assert.Contains(
            entity.GetIndexes(),
            index => index.Properties.Select(property => property.Name).SequenceEqual([nameof(RefreshToken.SessionId)]));
    }
}
