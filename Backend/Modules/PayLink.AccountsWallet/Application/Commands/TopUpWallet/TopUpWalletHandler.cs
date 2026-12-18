using System.Text.Json;
using MediatR;
using Microsoft.Extensions.Options;
using PayLink.AccountsWallet.Application.DTOs;
using PayLink.AccountsWallet.Application.Ports;
using PayLink.AccountsWallet.Application.Services;
using PayLink.AccountsWallet.Application.Settings;
using PayLink.AccountsWallet.Domain.Entities;
using PayLink.AccountsWallet.Domain.Enums;
using PayLink.AccountsWallet.Domain.Exceptions;
using PayLink.Contracts.Audit;
using PayLink.Contracts.Data;
using PayLink.Contracts.Outbox;
using PayLink.Contracts.Wallet;
using PayLink.Shared.Exceptions;
using PayLink.Shared.ValueObjects;

namespace PayLink.AccountsWallet.Application.Commands.TopUpWallet;

/// <summary>
/// AUTHORIZATION: a card top-up may only be made by the wallet's OWNER; an agent-cash top-up only by an
/// authenticated AGENT (id taken from the token). Then: create the TopUp, charge, and ON COMPLETION ONLY append
/// the Credit ledger entry. A declined card is a normal outcome (TopUp = Failed, saved, returned).
/// The integration event goes to the OUTBOX in the same transaction.
/// </summary>
internal sealed class TopUpWalletHandler(
    IWalletRepository wallets,
    IAccountRepository accounts,
    ITopUpRepository topUps,
    ICardPaymentGateway cardGateway,
    AccessGuard guard,
    IOutboxWriter outbox,
    IApplicationDbContext db,
    IOptions<AccountsWalletSettings> options,
    TimeProvider clock,
    IAuditLogger? audit = null) : IRequestHandler<TopUpWalletCommand, TopUpResultDto>
{
    public async Task<TopUpResultDto> Handle(TopUpWalletCommand request, CancellationToken ct)
    {
        // 1) Authorization first – fail fast (401/403) before touching the database.
        Guid? agentId = request.Method == TopUpMethod.AgentCash
            ? guard.EnsureAgent()
            : null;

        if (request.Method == TopUpMethod.Card)
            guard.EnsureOwnsWallet(request.WalletId);

        // 2) Validation
        var settings = options.Value;
        if (request.Amount < settings.MinTopUpAmount || request.Amount > settings.MaxTopUpAmount)
            throw new DomainException(FormattableString.Invariant(
                $"Top-up amount must be between {settings.MinTopUpAmount:0.00} and {settings.MaxTopUpAmount:0.00}."));

        var wallet = await wallets.GetByIdWithEntriesAsync(request.WalletId, ct)
                     ?? throw new WalletNotFoundException(request.WalletId);

        var owner = await accounts.GetByIdAsync(wallet.AccountId, ct)
                    ?? throw new NotFoundException($"Account {wallet.AccountId} was not found.");
        owner.EnsureNotBlocked();

        if (agentId is { } id)
            await EnsureAgentIsActiveAsync(id, ct);

        // 3) Business flow
        var amount = new Money(request.Amount);
        var now = clock.GetUtcNow().UtcDateTime;

        var topUp = TopUp.Create(wallet.Id, amount, request.Method, agentId, now);
        topUps.Add(topUp);

        var charge = await ChargeAsync(request, topUp, amount, ct);

        var actorAccountId = agentId ?? owner.Id;
        var actorKind = agentId is not null ? AuditActorKinds.Agent : AuditActorKinds.Customer;

        if (charge.Succeeded)
        {
            topUp.Complete(now);
            wallet.Credit(amount, topUp.LedgerReference, now);
            audit?.Record(new AuditRecord(
                AuditActions.WalletToppedUp,
                AuditEntityTypes.TopUp,
                topUp.Id,
                $"Wallet top-up via {request.Method}.",
                actorAccountId,
                actorKind,
                JsonSerializer.Serialize(new { walletId = wallet.Id, amount = amount.Amount, method = request.Method.ToString() })));
            outbox.Enqueue(new WalletToppedUpEvent(topUp.Id, wallet.Id, owner.Id, owner.Phone, amount, now));
        }
        else
        {
            var reason = charge.FailureReason ?? "Top-up was declined.";
            topUp.Fail(reason, now);
            audit?.Record(new AuditRecord(
                AuditActions.WalletTopUpFailed,
                AuditEntityTypes.TopUp,
                topUp.Id,
                reason,
                actorAccountId,
                actorKind,
                JsonSerializer.Serialize(new { walletId = wallet.Id, amount = amount.Amount, method = request.Method.ToString() })));
            outbox.Enqueue(new TopUpFailedEvent(topUp.Id, wallet.Id, owner.Id, owner.Phone, amount, reason, now));
        }

        await db.SaveChangesAsync(ct); // single save point: TopUp + ledger entry + outbox message
        return new TopUpResultDto(topUp.Id, topUp.Status, topUp.FailureReason);
    }

    private async Task EnsureAgentIsActiveAsync(Guid agentId, CancellationToken ct)
    {
        // The token proves who the caller WAS at login; re-check the current state (blocked / role changed).
        var agent = await accounts.GetByIdAsync(agentId, ct)
                    ?? throw new NotFoundException($"Agent {agentId} was not found.");

        if (agent.Type != AccountType.Agent)
            throw new ForbiddenException("Only an agent account can take a cash top-up.");

        agent.EnsureNotBlocked();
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
