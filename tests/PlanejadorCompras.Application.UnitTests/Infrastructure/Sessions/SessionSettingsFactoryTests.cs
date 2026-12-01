using Microsoft.Extensions.Configuration;
using PlanejadorCompras.Application.Services;
using PlanejadorCompras.Infrastructure.Services;

namespace PlanejadorCompras.Application.UnitTests.Infrastructure.Sessions;

public sealed class SessionSettingsFactoryTests
{
    [Theory]
    [InlineData("0", 0)]
    [InlineData("10", 10)]
    [InlineData("30", 30)]
    public void Create_ShouldAcceptReuseLeeway_FromZeroToThirtySeconds(string configured, int expectedSeconds)
    {
        var settings = SessionSettingsFactory.Create(Configuration(("Authentication:RefreshToken:ReuseLeewaySeconds", configured)));

        Assert.Equal(TimeSpan.FromSeconds(expectedSeconds), settings.RefreshTokenReuseLeeway);
    }

    [Theory]
    [InlineData("31")]
    [InlineData("3600")]
    [InlineData("-1")]
    [InlineData("dez")]
    [InlineData("1.5")]
    public void Create_ShouldRefuseToStart_WhenReuseLeewayIsOutsideTheAllowedRange(string configured)
    {
        // A long leeway would keep accepting a stolen, already rotated refresh token.
        var exception = Assert.Throws<InvalidOperationException>(() =>
            SessionSettingsFactory.Create(Configuration(("Authentication:RefreshToken:ReuseLeewaySeconds", configured))));

        Assert.Contains("ReuseLeewaySeconds", exception.Message);
    }

    [Fact]
    public void Create_ShouldUseDefaults_WhenNothingIsConfigured()
    {
        var settings = SessionSettingsFactory.Create(Configuration());

        Assert.Equal(SessionSettings.Default, settings);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("abc")]
    public void Create_ShouldRefuseToStart_WhenRefreshTokenLifetimeIsInvalid(string configured)
    {
        Assert.Throws<InvalidOperationException>(() =>
            SessionSettingsFactory.Create(Configuration(("Authentication:RefreshToken:ExpiresInDays", configured))));
    }

    private static IConfiguration Configuration(params (string Key, string Value)[] values) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(values.Select(value => new KeyValuePair<string, string?>(value.Key, value.Value)))
            .Build();
}
