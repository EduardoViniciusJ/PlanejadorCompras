using PlanejadorCompras.Application.Services.Interfaces;
using PlanejadorCompras.Domain.Entities;
using PlanejadorCompras.Domain.Repositories;
using PlanejadorCompras.Domain.Repositories.User;

namespace PlanejadorCompras.Application.UseCases.Auth;

/// <summary>
/// Issues e-mail confirmation links. Shared by registration and by "resend confirmation", so both
/// create the same kind of token and send the same message.
/// </summary>
public sealed class EmailConfirmationSender
{
    public const string TokenType = "EmailConfirmation";
    public static readonly TimeSpan TokenValidity = TimeSpan.FromHours(24);

    /// <summary>
    /// Minimum time between two confirmation e-mails to the same account, whatever IP asks for
    /// them, so the resend route cannot be used to flood someone's inbox.
    /// </summary>
    public static readonly TimeSpan ResendCooldown = TimeSpan.FromMinutes(2);

    private readonly IUserTokenRepository _userTokenRepository;
    private readonly IEmailService _emailService;
    private readonly IFrontendUrlService _frontendUrlService;
    private readonly IUnitOfWork _unitOfWork;

    public EmailConfirmationSender(
        IUserTokenRepository userTokenRepository,
        IEmailService emailService,
        IFrontendUrlService frontendUrlService,
        IUnitOfWork unitOfWork)
    {
        _userTokenRepository = userTokenRepository;
        _emailService = emailService;
        _frontendUrlService = frontendUrlService;
        _unitOfWork = unitOfWork;
    }

    /// <summary>
    /// Replaces the user's confirmation tokens with a new one, commits (together with anything the
    /// caller added, such as the new user) and e-mails the link.
    /// </summary>
    /// <returns>
    /// False when the e-mail provider failed. The token is then deleted again, so the link that
    /// never arrived does not start the resend cooldown and the person can ask again right away.
    /// It never throws for a delivery failure: the public answer must not change, or it would
    /// reveal that the account exists.
    /// </returns>
    public async Task<bool> IssueAndSendAsync(User user, CancellationToken cancellationToken = default)
    {
        await _userTokenRepository.RemoveByUserAndTypeAsync(user.Id, TokenType, cancellationToken);

        var (token, rawToken) = UserToken.Create(user.Id, TokenType, TokenValidity);
        await _userTokenRepository.AddAsync(token, cancellationToken);
        await _unitOfWork.CommitAsync(cancellationToken);

        if (await SendAsync(user, rawToken, cancellationToken))
        {
            return true;
        }

        _userTokenRepository.Remove(token);
        await _unitOfWork.CommitAsync(cancellationToken);

        return false;
    }

    /// <summary>True when the last confirmation link of this user was issued less than the cooldown ago.</summary>
    public async Task<bool> WasSentRecentlyAsync(User user, CancellationToken cancellationToken = default)
    {
        var latestExpiration = await _userTokenRepository.GetLatestExpirationAsync(user.Id, TokenType, cancellationToken);

        // Tokens do not store when they were created: that is their expiration minus the validity.
        return latestExpiration is { } expiresAt
            && expiresAt - TokenValidity > DateTime.UtcNow - ResendCooldown;
    }

    private async Task<bool> SendAsync(User user, string rawToken, CancellationToken cancellationToken)
    {
        var confirmLink = _frontendUrlService.BuildEmailConfirmationUrl(rawToken);
        var emailBody = $"<p>Por favor, confirme seu e-mail clicando no link: <a href='{confirmLink}'>Confirmar E-mail</a></p>";

        try
        {
            await _emailService.SendEmailAsync(user.Email, "Confirmação de E-mail", emailBody, cancellationToken);
            return true;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return false;
        }
    }
}
