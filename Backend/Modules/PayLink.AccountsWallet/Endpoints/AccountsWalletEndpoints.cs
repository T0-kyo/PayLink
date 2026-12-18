using System.Text.Json.Serialization;
using MediatR;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using PayLink.AccountsWallet.Application.Commands.BlockAccount;
using PayLink.AccountsWallet.Application.Commands.Login;
using PayLink.AccountsWallet.Application.Commands.RegisterAccount;
using PayLink.AccountsWallet.Application.Commands.TopUpWallet;
using PayLink.AccountsWallet.Application.Commands.UnblockAccount;
using PayLink.AccountsWallet.Application.Commands.UpgradeVerification;
using PayLink.AccountsWallet.Application.Queries.GetAccount;
using PayLink.AccountsWallet.Application.Queries.GetTransactionHistory;
using PayLink.AccountsWallet.Application.Queries.GetWalletBalance;
using PayLink.AccountsWallet.Domain.Enums;
using PayLink.Contracts.Security;
using PayLink.Shared.Exceptions;

namespace PayLink.AccountsWallet.Endpoints;

/// <summary>
/// Thin routes only: map HTTP → Command/Query → <c>ISender.Send</c>. No business logic, no try/catch.
/// AUTHENTICATION is the Host's JWT middleware; AUTHORIZATION is declared per route with
/// <c>RequireAuthorization(policy)</c> (role) and finished inside the handlers (ownership, via AccessGuard).
/// </summary>
public static class AccountsWalletEndpoints
{
    private const string IdempotencyHeader = "Idempotency-Key";

    public static IEndpointRouteBuilder MapAccountsWalletEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/accounts-wallet").WithTags("Accounts & Wallet");

        // ---- Authentication (public) ----
        group.MapPost("/auth/login", async (LoginRequest body, ISender sender, CancellationToken ct) =>
                Results.Ok(await sender.Send(new LoginCommand(body.Phone, body.Password), ct)))
            .AllowAnonymous()
            .WithSummary("Authenticate with phone + password and receive a Bearer access token.");

        // ---- Accounts ----
        group.MapPost("/accounts", async (RegisterAccountRequest body, ISender sender, CancellationToken ct) =>
            {
                // Public sign-up can ONLY create a customer – the type is never taken from the caller.
                var id = await sender.Send(
                    new RegisterAccountCommand(body.Phone, body.Name, body.Password, AccountType.Customer), ct);
                return Results.Created($"/api/accounts-wallet/accounts/{id}", new { id });
            })
            .AllowAnonymous()
            .WithSummary("FR-1: self-register a customer (Basic verification, wallet created).");

        group.MapPost("/accounts/privileged", async (RegisterPrivilegedAccountRequest body, ISender sender, CancellationToken ct) =>
            {
                var id = await sender.Send(
                    new RegisterAccountCommand(body.Phone, body.Name, body.Password, body.Type), ct);
                return Results.Created($"/api/accounts-wallet/accounts/{id}", new { id });
            })
            .RequireAuthorization(PayLinkPolicies.AdminOnly)
            .WithSummary("Admin: create an Agent, Support or Admin account.");

        group.MapGet("/accounts/{accountId:guid}", async (Guid accountId, ISender sender, CancellationToken ct) =>
                Results.Ok(await sender.Send(new GetAccountQuery(accountId), ct)))
            .RequireAuthorization(PayLinkPolicies.Authenticated)
            .WithSummary("Get an account (own account, or any account for Support/Admin).");

        group.MapPost("/accounts/{accountId:guid}/verify", async (Guid accountId, ISender sender, CancellationToken ct) =>
            {
                await sender.Send(new UpgradeVerificationCommand(accountId), ct);
                return Results.NoContent();
            })
            .RequireAuthorization(PayLinkPolicies.Staff)
            .WithSummary("FR-2: Support/Admin upgrades an account to Verified (raises limits).");

        group.MapPost("/accounts/{accountId:guid}/block", async (Guid accountId, BlockAccountRequest body, ISender sender, CancellationToken ct) =>
            {
                await sender.Send(new BlockAccountCommand(accountId, body.Reason), ct);
                return Results.NoContent();
            })
            .RequireAuthorization(PayLinkPolicies.Staff)
            .WithSummary("FR-21: Support/Admin blocks an account.");

        group.MapPost("/accounts/{accountId:guid}/unblock", async (Guid accountId, ISender sender, CancellationToken ct) =>
            {
                await sender.Send(new UnblockAccountCommand(accountId), ct);
                return Results.NoContent();
            })
            .RequireAuthorization(PayLinkPolicies.Staff)
            .WithSummary("FR-21: Support/Admin unblocks an account.");

        // ---- Wallets ----
        group.MapGet("/wallets/{walletId:guid}/balance", async (Guid walletId, ISender sender, CancellationToken ct) =>
                Results.Ok(await sender.Send(new GetWalletBalanceQuery(walletId), ct)))
            .RequireAuthorization(PayLinkPolicies.Authenticated)
            .WithSummary("FR-3: available and held balance (owner or staff).");

        group.MapGet("/wallets/{walletId:guid}/transactions",
                async (Guid walletId, int? page, int? pageSize, ISender sender, CancellationToken ct) =>
                    Results.Ok(await sender.Send(new GetTransactionHistoryQuery(walletId, page, pageSize), ct)))
            .RequireAuthorization(PayLinkPolicies.Authenticated)
            .WithSummary("FR-3: ledger history, newest first (owner or staff).");

        group.MapPost("/wallets/{walletId:guid}/top-ups",
                async (Guid walletId, TopUpRequest body,
                    [FromHeader(Name = IdempotencyHeader)] string? idempotencyKey,
                    ISender sender, CancellationToken ct) =>
                {
                    if (string.IsNullOrWhiteSpace(idempotencyKey))
                        throw new DomainException($"The '{IdempotencyHeader}' header is required.");
                    if (idempotencyKey.Length > 60)
                        throw new DomainException($"The '{IdempotencyHeader}' header must be at most 60 characters.");

                    var result = await sender.Send(
                        new TopUpWalletCommand(walletId, body.Amount, body.Method, body.CardToken, idempotencyKey), ct);

                    return Results.Ok(result);
                })
            .RequireAuthorization(PayLinkPolicies.Authenticated)
            .WithSummary("FR-4: card top-up by the wallet owner, or agent-cash top-up by an agent. Idempotent via the Idempotency-Key header.");

        return app;
    }

    public sealed record LoginRequest(string Phone, string Password);

    public sealed record RegisterAccountRequest(string Phone, string Name, string Password);

    public sealed record RegisterPrivilegedAccountRequest(
        string Phone,
        string Name,
        string Password,
        [property: JsonConverter(typeof(JsonStringEnumConverter))] AccountType Type);

    public sealed record BlockAccountRequest(string Reason);

    public sealed record TopUpRequest(
        decimal Amount,
        [property: JsonConverter(typeof(JsonStringEnumConverter))] TopUpMethod Method,
        string? CardToken);
}
