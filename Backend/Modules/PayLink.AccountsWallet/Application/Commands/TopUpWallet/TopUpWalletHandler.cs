using MediatR;
using Microsoft.Extensions.Options;
using PayLink.AccountsWallet.Application.DTOs;
using PayLink.AccountsWallet.Application.Ports;
using PayLink.AccountsWallet.Application.Settings;
using PayLink.AccountsWallet.Domain.Entities;
using PayLink.AccountsWallet.Domain.Enums;
using PayLink.AccountsWallet.Domain.Exceptions;
using PayLink.Contracts.Data;
using PayLink.Shared.Exceptions;
using PayLink.Shared.ValueObjects;

namespace PayLink.AccountsWallet.Application.Commands.TopUpWallet;

/// <summary>
/// Creates the TopUp, charges the card (or accepts agent cash) and, ON COMPLETION ONLY,
/// appends the Credit ledger entry. A declined card is a normal outcome (TopUp = Failed, saved,
/// returned) – not an exception – so the audit trail of the attempt is kept.
/// </summary>
internal sealed class TopUpWalletHandler(
    IWalletRepository wallets,
    IAccountRepository accounts,
    ITopUpRepository topUps,
    ICardPaymentGateway cardGateway,
    IApplicationDbContext db,
    IOptions<AccountsWalletSettings> options,
    TimeProvider clock) : IRequestHandler<TopUpWalletCommand, TopUpResultDto>
{
    public async Task<TopUpResultDto> Handle(TopUpWalletCommand request, CancellationToken ct)
    {
        var settings = options.Value;

        if (request.Amount < settings.MinTopUpAmount || request.Amount > settings.MaxTopUpAmount)
            throw new DomainException(FormattableString.Invariant(
                $"Top-up amount must be between {settings.MinTopUpAmount:0.00} and {settings.MaxTopUpAmount:0.00}."));

        var wallet = await wallets.GetByIdWithEntriesAsync(request.WalletId, ct)
                     ?? throw new WalletNotFoundException(request.WalletId);

        var owner = await accounts.GetByIdAsync(wallet.AccountId, ct)
                    ?? throw new NotFoundException($"Account {wallet.AccountId} was not found.");
        owner.EnsureNotBlocked();

        var amount = new Money(request.Amount);
        var now = clock.GetUtcNow().UtcDateTime;

        var agentId = await ResolveAgentAsync(request, ct);
        var topUp = TopUp.Create(wallet.Id, amount, request.Method, agentId, now);
        topUps.Add(topUp);

        var charge = await ChargeAsync(request, topUp, amount, ct);

        if (charge.Succeeded)
        {
            topUp.Complete(now);
            wallet.Credit(amount, topUp.LedgerReference, now);
        }
        else
        {
            topUp.Fail(charge.FailureReason ?? "Top-up was declined.", now);
        }

        await db.SaveChangesAsync(ct); // single save point for TopUp + ledger entry
        return new TopUpResultDto(topUp.Id, topUp.Status, topUp.FailureReason);
    }

    private async Task<Guid?> ResolveAgentAsync(TopUpWalletCommand request, CancellationToken ct)
    {
        if (request.Method != TopUpMethod.AgentCash)
            return null;

        if (request.AgentId is null)
            throw new DomainException("AgentId is required for an agent cash top-up.");

        var agent = await accounts.GetByIdAsync(request.AgentId.Value, ct)
                    ?? throw new NotFoundException($"Agent {request.AgentId} was not found.");

        if (agent.Type != AccountType.Agent)
            throw new DomainException("Only an agent account can take a cash top-up.");

        agent.EnsureNotBlocked();
        return agent.Id;
    }

    private async Task<CardChargeResult> ChargeAsync(
        TopUpWalletCommand request, TopUp topUp, Money amount, CancellationToken ct)
    {
        if (request.Method == TopUpMethod.AgentCash)
            return new CardChargeResult(true, null); // cash was physically received by the agent

        if (string.IsNullOrWhiteSpace(request.CardToken))
            throw new DomainException("CardToken is required for a card top-up.");

        return await cardGateway.ChargeAsync(request.CardToken, amount, topUp.LedgerReference, ct);
    }
}
