using Moq;
using PlanejadorCompras.Application.Features.Authentication.Contracts;
using PlanejadorCompras.Application.Services.Interfaces;
using PlanejadorCompras.Application.UseCases.Auth;
using PlanejadorCompras.Domain.Entities;
using PlanejadorCompras.Domain.Repositories;
using PlanejadorCompras.Domain.Repositories.User;

namespace PlanejadorCompras.Application.UnitTests.UseCases.Auth;

public sealed class ResendEmailConfirmationUseCaseTests
{
    private const string Email = "pessoa@example.test";

    private readonly Mock<IUserRepository> _users = new();
    private readonly Mock<IUserTokenRepository> _tokens = new();
    private readonly Mock<IEmailService> _emails = new();
    private readonly Mock<IFrontendUrlService> _urls = new();
    private readonly Mock<IUnitOfWork> _unitOfWork = new();

    public ResendEmailConfirmationUseCaseTests()
    {
        _urls.Setup(x => x.BuildEmailConfirmationUrl(It.IsAny<string>()))
            .Returns((string token) => $"https://app.example.test/confirmar-email?token={token}");
    }

    [Fact]
    public async Task ExecuteAsync_ShouldReplaceTheTokenAndSend_WhenTheLastLinkIsOlderThanTheCooldown()
    {
        var user = PendingUser();
        LastLinkIssued(DateTime.UtcNow - EmailConfirmationSender.ResendCooldown - TimeSpan.FromMinutes(1));

        var sent = await CreateUseCase().ExecuteAsync(new ResendEmailConfirmationRequestDto(Email));

        Assert.True(sent);
        _tokens.Verify(x => x.RemoveByUserAndTypeAsync(user.Id, EmailConfirmationSender.TokenType, It.IsAny<CancellationToken>()), Times.Once);
        _tokens.Verify(x => x.AddAsync(It.Is<UserToken>(token => token.UserId == user.Id), It.IsAny<CancellationToken>()), Times.Once);
        _emails.Verify(x => x.SendEmailAsync(Email, It.IsAny<string>(), It.Is<string>(body => body.Contains("token=")), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ExecuteAsync_ShouldSendNothing_WhenALinkWasIssuedInsideTheCooldown()
    {
        PendingUser();
        LastLinkIssued(DateTime.UtcNow - TimeSpan.FromSeconds(30));

        var sent = await CreateUseCase().ExecuteAsync(new ResendEmailConfirmationRequestDto(Email));

        Assert.True(sent);
        VerifyNothingSent();
    }

    [Fact]
    public async Task ExecuteAsync_ShouldSendNothing_ForAGoogleAccountWithoutPassword()
    {
        var user = User.CreateGoogleUser("google-1", Email);
        _users.Setup(x => x.GetByEmailAsync(Email, It.IsAny<CancellationToken>())).ReturnsAsync(user);

        await CreateUseCase().ExecuteAsync(new ResendEmailConfirmationRequestDto(Email));

        VerifyNothingSent();
    }

    [Fact]
    public async Task ExecuteAsync_ShouldReturnFalseAndDropTheToken_WhenTheProviderFails()
    {
        PendingUser();
        _emails.Setup(x => x.SendEmailAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new HttpRequestException("provider down"));

        var sent = await CreateUseCase().ExecuteAsync(new ResendEmailConfirmationRequestDto(Email));

        // No exception: the public answer must stay the same. The token whose link never arrived
        // is removed so it does not start the cooldown.
        Assert.False(sent);
        _tokens.Verify(x => x.Remove(It.IsAny<UserToken>()), Times.Once);
        _unitOfWork.Verify(x => x.CommitAsync(It.IsAny<CancellationToken>()), Times.Exactly(2));
    }

    private User PendingUser()
    {
        var user = User.CreateManualUser(Email, "hash-bcrypt");
        _users.Setup(x => x.GetByEmailAsync(Email, It.IsAny<CancellationToken>())).ReturnsAsync(user);
        return user;
    }

    private void LastLinkIssued(DateTime issuedAtUtc) =>
        _tokens.Setup(x => x.GetLatestExpirationAsync(It.IsAny<Guid>(), EmailConfirmationSender.TokenType, It.IsAny<CancellationToken>()))
            .ReturnsAsync(issuedAtUtc + EmailConfirmationSender.TokenValidity);

    private void VerifyNothingSent()
    {
        _emails.Verify(x => x.SendEmailAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        _tokens.Verify(x => x.AddAsync(It.IsAny<UserToken>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    private ResendEmailConfirmationUseCase CreateUseCase() => new(
        _users.Object,
        new EmailConfirmationSender(_tokens.Object, _emails.Object, _urls.Object, _unitOfWork.Object));
}
