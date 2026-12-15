using System.Text.RegularExpressions;
using MediatR;
using Microsoft.Extensions.Options;
using PayLink.AccountsWallet.Application.Ports;
using PayLink.AccountsWallet.Application.Settings;
using PayLink.AccountsWallet.Domain.Entities;
using PayLink.Contracts.Data;
using PayLink.Shared.Exceptions;

namespace PayLink.AccountsWallet.Application.Commands.RegisterAccount;

internal sealed class RegisterAccountHandler(
    IAccountRepository accounts,
    IWalletRepository wallets,
    IApplicationDbContext db,
    IOptions<AccountsWalletSettings> options,
    TimeProvider clock) : IRequestHandler<RegisterAccountCommand, Guid>
{
    public async Task<Guid> Handle(RegisterAccountCommand request, CancellationToken ct)
    {
        var settings = options.Value;
        var phone = (request.Phone ?? string.Empty).Trim();

        if (!Regex.IsMatch(phone, settings.PhoneNumberPattern))
            throw new DomainException("Phone number format is invalid.");

        if (await accounts.ExistsByPhoneAsync(phone, ct))
            throw new ConflictException("An account with this phone number already exists.");

        var now = clock.GetUtcNow().UtcDateTime;
        var account = Account.Register(phone, request.Name, request.Type, now);
        var wallet = Wallet.Create(account.Id, settings.Currency, now);

        accounts.Add(account);
        wallets.Add(wallet);

        await db.SaveChangesAsync(ct);
        return account.Id;
    }
}
