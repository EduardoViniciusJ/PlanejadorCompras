using PlanejadorCompras.Application.Features.Authentication.Contracts;
using PlanejadorCompras.Domain.Repositories.User;

namespace PlanejadorCompras.Application.UseCases.Auth;

/// <summary>
/// Sends a new confirmation link to an account that registered with e-mail and password but never
/// confirmed it (the first e-mail got lost, expired or failed to send). The caller always answers
/// the same way, so the route does not reveal whether an address has an account.
/// </summary>
public sealed class ResendEmailConfirmationUseCase
{
    private readonly IUserRepository _userRepository;
    private readonly EmailConfirmationSender _confirmationSender;

    public ResendEmailConfirmationUseCase(
        IUserRepository userRepository,
        EmailConfirmationSender confirmationSender)
    {
        _userRepository = userRepository;
        _confirmationSender = confirmationSender;
    }

    /// <returns>
    /// False only when an e-mail was due but the provider failed. Every other case (no account,
    /// already confirmed, link sent a moment ago) returns true without sending anything.
    /// </returns>
    public async Task<bool> ExecuteAsync(
        ResendEmailConfirmationRequestDto request,
        CancellationToken cancellationToken = default)
    {
        var user = await _userRepository.GetByEmailAsync(request.Email, cancellationToken);

        if (user is null || user.IsEmailConfirmed || user.PasswordHash is null)
        {
            return true;
        }

        if (await _confirmationSender.WasSentRecentlyAsync(user, cancellationToken))
        {
            return true;
        }

        return await _confirmationSender.IssueAndSendAsync(user, cancellationToken);
    }
}
