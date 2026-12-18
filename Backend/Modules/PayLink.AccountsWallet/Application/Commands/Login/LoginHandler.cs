using MediatR;
using PayLink.AccountsWallet.Application.DTOs;
using PayLink.AccountsWallet.Application.Ports;
using PayLink.Contracts.Security;
using PayLink.Shared.Exceptions;

namespace PayLink.AccountsWallet.Application.Commands.Login;

/// <summary>
/// AUTHENTICATION. Verifies phone + password and asks the Host's <see cref="ITokenIssuer"/> for a signed JWT
/// carrying sub / role / wallet_id. Read-only: nothing is saved.
/// </summary>
internal sealed class LoginHandler(
    IAccountRepository accounts,
    IWalletRepository wallets,
    IPasswordHasher passwordHasher,
    ITokenIssuer tokenIssuer) : IRequestHandler<LoginCommand, LoginResultDto>
{
    private const string InvalidCredentials = "Invalid phone number or password.";

    public async Task<LoginResultDto> Handle(LoginCommand request, CancellationToken ct)
    {
        var phone = (request.Phone ?? string.Empty).Trim();
        var password = request.Password ?? string.Empty;

        var account = await accounts.GetByPhoneAsync(phone, ct);

        if (account is null)
        {
            // Burn the same CPU as a real verification so response time does not reveal which phones exist.
            passwordHasher.Hash(password);
            throw new UnauthorizedException(InvalidCredentials);
        }

        if (!passwordHasher.Verify(password, account.PasswordHash))
            throw new UnauthorizedException(InvalidCredentials);

        // Only reported AFTER the credentials were proven, so it cannot be used to probe accounts.
        if (account.IsBlocked)
            throw new ForbiddenException("This account is blocked. Please contact support.");

        var walletId = await wallets.GetWalletIdByAccountIdAsync(account.Id, ct)
                       ?? throw new NotFoundException($"Wallet for account {account.Id} was not found.");

        var token = tokenIssuer.Issue(account.Id, account.Type.ToString(), walletId);
        return new LoginResultDto(token.Value, "Bearer", token.ExpiresAtUtc);
    }
}
