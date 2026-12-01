using PlanejadorCompras.Application.Features.Authentication.Contracts;
using PlanejadorCompras.Application.Services.Interfaces;
using PlanejadorCompras.Domain.Entities;
using PlanejadorCompras.Domain.Repositories.User;

namespace PlanejadorCompras.Application.UseCases.Auth;

public sealed class RegisterUseCase
{
    private readonly IUserRepository _userRepository;
    private readonly IPasswordHasher _passwordHasher;
    private readonly EmailConfirmationSender _confirmationSender;

    public RegisterUseCase(
        IUserRepository userRepository,
        IPasswordHasher passwordHasher,
        EmailConfirmationSender confirmationSender)
    {
        _userRepository = userRepository;
        _passwordHasher = passwordHasher;
        _confirmationSender = confirmationSender;
    }

    /// <returns>
    /// False when the account was created but the confirmation e-mail could not be sent. The public
    /// answer stays the same either way; the person can ask for the link again.
    /// </returns>
    public async Task<bool> ExecuteAsync(RegisterRequestDto request, CancellationToken cancellationToken = default)
    {
        var existingUser = await _userRepository.GetByEmailAsync(request.Email, cancellationToken);

        if (existingUser is not null)
        {
            // Keep the public response indistinguishable to prevent account enumeration.
            return true;
        }

        var passwordHash = _passwordHasher.HashPassword(request.Password);
        var user = User.CreateManualUser(request.Email, passwordHash);

        await _userRepository.AddAsync(user, cancellationToken);

        // Saves the user and the confirmation token together, then sends the link.
        return await _confirmationSender.IssueAndSendAsync(user, cancellationToken);
    }
}
