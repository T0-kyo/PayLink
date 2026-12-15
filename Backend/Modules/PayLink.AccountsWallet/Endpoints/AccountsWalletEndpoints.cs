using System.Text.Json.Serialization;
using MediatR;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using PayLink.AccountsWallet.Application.Commands.BlockAccount;
using PayLink.AccountsWallet.Application.Commands.RegisterAccount;
using PayLink.AccountsWallet.Application.Commands.TopUpWallet;
using PayLink.AccountsWallet.Application.Commands.UnblockAccount;
using PayLink.AccountsWallet.Application.Commands.UpgradeVerification;
using PayLink.AccountsWallet.Application.Queries.GetAccount;
using PayLink.AccountsWallet.Application.Queries.GetTransactionHistory;
using PayLink.AccountsWallet.Application.Queries.GetWalletBalance;
using PayLink.AccountsWallet.Domain.Enums;
using PayLink.Shared.Exceptions;

namespace PayLink.AccountsWallet.Endpoints;

/// <summary>Thin routes only: map HTTP → Command/Query → <c>ISender.Send</c>. No business logic, no try/catch.</summary>
public static class AccountsWalletEndpoints
{
    private const string IdempotencyHeader = "Idempotency-Key";

    public static IEndpointRouteBuilder MapAccountsWalletEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/accounts-wallet").WithTags("Accounts & Wallet");

        // ---- Accounts ----
        group.MapPost("/accounts", async (RegisterAccountRequest body, ISender sender, CancellationToken ct) =>
            {
                var id = await sender.Send(new RegisterAccountCommand(body.Phone, body.Name, body.Type), ct);
                return Results.Created($"/api/accounts-wallet/accounts/{id}", new { id });
            })
            .WithSummary("FR-1: register a customer or agent (Basic verification, wallet created).");

        group.MapGet("/accounts/{accountId:guid}", async (Guid accountId, ISender sender, CancellationToken ct) =>
                Results.Ok(await sender.Send(new GetAccountQuery(accountId), ct)))
            .WithSummary("Get an account and the id of its wallet.");

        group.MapPost("/accounts/{accountId:guid}/verify", async (Guid accountId, ISender sender, CancellationToken ct) =>
            {
                await sender.Send(new UpgradeVerificationCommand(accountId), ct);
                return Results.NoContent();
            })
            .WithSummary("FR-2: upgrade an account to Verified (raises limits).");

        group.MapPost("/accounts/{accountId:guid}/block", async (Guid accountId, BlockAccountRequest body, ISender sender, CancellationToken ct) =>
            {
                await sender.Send(new BlockAccountCommand(accountId, body.Reason), ct);
                return Results.NoContent();
            })
            .WithSummary("FR-21: support blocks an account.");

        group.MapPost("/accounts/{accountId:guid}/unblock", async (Guid accountId, ISender sender, CancellationToken ct) =>
            {
                await sender.Send(new UnblockAccountCommand(accountId), ct);
                return Results.NoContent();
            })
            .WithSummary("FR-21: support unblocks an account.");

        // ---- Wallets ----
        group.MapGet("/wallets/{walletId:guid}/balance", async (Guid walletId, ISender sender, CancellationToken ct) =>
                Results.Ok(await sender.Send(new GetWalletBalanceQuery(walletId), ct)))
            .WithSummary("FR-3: available and held balance (computed from the ledger).");

        group.MapGet("/wallets/{walletId:guid}/transactions",
                async (Guid walletId, int? page, int? pageSize, ISender sender, CancellationToken ct) =>
                    Results.Ok(await sender.Send(new GetTransactionHistoryQuery(walletId, page, pageSize), ct)))
            .WithSummary("FR-3: ledger history, newest first.");

        group.MapPost("/wallets/{walletId:guid}/top-ups",
                async (Guid walletId, TopUpRequest body,
                    [FromHeader(Name = IdempotencyHeader)] string? idempotencyKey,
                    ISender sender, CancellationToken ct) =>
                {
                    if (string.IsNullOrWhiteSpace(idempotencyKey))
                        throw new DomainException($"The '{IdempotencyHeader}' header is required.");

                    var result = await sender.Send(
                        new TopUpWalletCommand(walletId, body.Amount, body.Method, body.CardToken, body.AgentId, idempotencyKey),
                        ct);

                    return Results.Ok(result);
                })
            .WithSummary("FR-4: top up by simulated card or agent cash. Idempotent via the Idempotency-Key header.");

        return app;
    }

    public sealed record RegisterAccountRequest(
        string Phone,
        string Name,
        [property: JsonConverter(typeof(JsonStringEnumConverter))] AccountType Type);

    public sealed record BlockAccountRequest(string Reason);

    public sealed record TopUpRequest(
        decimal Amount,
        [property: JsonConverter(typeof(JsonStringEnumConverter))] TopUpMethod Method,
        string? CardToken,
        Guid? AgentId);
}
