using PayLink.AccountsWallet.Application.Commands.BlockAccount;
using PayLink.AccountsWallet.Application.Commands.RegisterAccount;
using PayLink.AccountsWallet.Application.Commands.TopUpWallet;
using PayLink.AccountsWallet.Application.Commands.UnblockAccount;
using PayLink.AccountsWallet.Application.Commands.UpgradeVerification;
using PayLink.AccountsWallet.Application.Queries.GetAccount;
using PayLink.AccountsWallet.Application.Queries.GetTransactionHistory;
using PayLink.AccountsWallet.Application.Queries.GetWalletBalance;
using PayLink.AccountsWallet.Application.Services;
using PayLink.AccountsWallet.Domain.Enums;
using PayLink.Contracts.Security;

namespace PayLink.AccountsWallet.Application.Authorization;

internal sealed class RegisterAccountAuthorizer(AccessGuard guard) : IRequestAuthorizer<RegisterAccountCommand>
{
    public Task AuthorizeAsync(RegisterAccountCommand request, ICurrentUser currentUser, CancellationToken ct)
    {
        if (request.Type != AccountType.Customer)
            guard.EnsureAdmin();

        return Task.CompletedTask;
    }
}

internal sealed class BlockAccountAuthorizer(AccessGuard guard) : IRequestAuthorizer<BlockAccountCommand>
{
    public Task AuthorizeAsync(BlockAccountCommand request, ICurrentUser currentUser, CancellationToken ct)
    {
        guard.EnsureStaff();
        return Task.CompletedTask;
    }
}

internal sealed class UnblockAccountAuthorizer(AccessGuard guard) : IRequestAuthorizer<UnblockAccountCommand>
{
    public Task AuthorizeAsync(UnblockAccountCommand request, ICurrentUser currentUser, CancellationToken ct)
    {
        guard.EnsureStaff();
        return Task.CompletedTask;
    }
}

internal sealed class UpgradeVerificationAuthorizer(AccessGuard guard) : IRequestAuthorizer<UpgradeVerificationCommand>
{
    public Task AuthorizeAsync(UpgradeVerificationCommand request, ICurrentUser currentUser, CancellationToken ct)
    {
        guard.EnsureStaff();
        return Task.CompletedTask;
    }
}

internal sealed class GetAccountAuthorizer(AccessGuard guard) : IRequestAuthorizer<GetAccountQuery>
{
    public Task AuthorizeAsync(GetAccountQuery request, ICurrentUser currentUser, CancellationToken ct)
    {
        guard.EnsureCanReadAccount(request.AccountId);
        return Task.CompletedTask;
    }
}

internal sealed class GetWalletBalanceAuthorizer(AccessGuard guard) : IRequestAuthorizer<GetWalletBalanceQuery>
{
    public Task AuthorizeAsync(GetWalletBalanceQuery request, ICurrentUser currentUser, CancellationToken ct)
    {
        guard.EnsureCanReadWallet(request.WalletId);
        return Task.CompletedTask;
    }
}

internal sealed class GetTransactionHistoryAuthorizer(AccessGuard guard) : IRequestAuthorizer<GetTransactionHistoryQuery>
{
    public Task AuthorizeAsync(GetTransactionHistoryQuery request, ICurrentUser currentUser, CancellationToken ct)
    {
        guard.EnsureCanReadWallet(request.WalletId);
        return Task.CompletedTask;
    }
}

internal sealed class TopUpWalletAuthorizer(AccessGuard guard) : IRequestAuthorizer<TopUpWalletCommand>
{
    public Task AuthorizeAsync(TopUpWalletCommand request, ICurrentUser currentUser, CancellationToken ct)
    {
        if (request.Method == TopUpMethod.AgentCash)
            guard.EnsureAgent();
        else
            guard.EnsureOwnsWallet(request.WalletId);

        return Task.CompletedTask;
    }
}
