using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using PayLink.Contracts.Billers;
using PayLink.Notifications.Domain;
using PayLink.PaymentProcessing.Domain;

namespace PayLink.IntegrationTests;

/// <summary>
/// The two hard cases the brief calls out, driven through the real HTTP pipeline: routing, the JWT
/// policy, IdempotencyBehavior, ProcessPaymentHandler, the wallet and the database.
///
/// Database note: these run on the EF Core in-memory provider, because the suite must not need Docker
/// or a Postgres server. That covers the application behaviour end to end, but it does NOT cover
/// Postgres-specific behaviour - the 22P02 enum-name projection, the unique index on
/// (AccountId, IdempotencyKey), the optimistic-concurrency SQL and the migrations. Those are covered by
/// the unit tests (EfPaymentReconciliationReaderStatusTests, PaymentRepositoryConcurrencyTests) and by
/// the compose smoke test in CI.
/// </summary>
public class PaymentFlowIntegrationTests
{
    private const string Password = "CorrectHorse1!";

    [Fact]
    public async Task HardCase1_DuplicateSubmissionWithSameIdempotencyKey_IsOnePaymentAndOneCharge()
    {
        await using var factory = new PayLinkApiFactory();
        using var client = factory.CreateClient();

        var session = await RegisterLoginAndFundAsync(client, 2000m);

        var request = new { billerCode = "ELECTRO", customerReference = "METER-1001", amount = 350m };

        var first = await PostPaymentAsync(client, "it-duplicate-1", request);
        var second = await PostPaymentAsync(client, "it-duplicate-1", request);

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);

        var firstResult = await first.Content.ReadFromJsonAsync<JsonElement>();
        var secondResult = await second.Content.ReadFromJsonAsync<JsonElement>();

        // The replay returns the original result, not a new payment and not a conflict.
        Assert.Equal(firstResult.GetProperty("id").GetGuid(), secondResult.GetProperty("id").GetGuid());
        Assert.Equal("Completed", secondResult.GetProperty("status").GetString());
        Assert.Equal(1, factory.Biller.PayCalls);

        await using var db = factory.CreateDbContext();

        // One payment row, and exactly one charge on the wallet.
        var payments = await db.Payments.Where(p => p.AccountId == session.AccountId).ToListAsync();
        Assert.Single(payments);

        var wallet = await db.Wallets.Include(w => w.Entries).SingleAsync(w => w.Id == session.WalletId);
        var expectedTotal = request.amount + (await ChargedFeeAsync(db, payments[0].Id));
        Assert.Equal(2000m - expectedTotal, wallet.Available.Amount);
        Assert.Equal(0m, wallet.Held.Amount);
    }

    [Fact]
    public async Task HardCase2_BillerTimeout_LeavesPaymentUnknownWithFundsHeldAndNoRefund()
    {
        await using var factory = new PayLinkApiFactory();
        factory.Biller.Outcome = BillerPaymentOutcome.Unknown;

        using var client = factory.CreateClient();

        var session = await RegisterLoginAndFundAsync(client, 2000m);

        var request = new { billerCode = "ELECTRO", customerReference = "METER-2002", amount = 350m };

        var response = await PostPaymentAsync(client, "it-timeout-1", request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var result = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Unknown", result.GetProperty("status").GetString());

        var paymentId = result.GetProperty("id").GetGuid();

        await using var db = factory.CreateDbContext();

        var payment = await db.Payments.SingleAsync(p => p.Id == paymentId);
        Assert.Equal(PaymentStatus.Unknown, payment.Status);
        Assert.NotNull(payment.NextRetryAt); // scheduled for the 1/5/15 minute re-queries

        // The money stays held: not captured, not refunded.
        var wallet = await db.Wallets.Include(w => w.Entries).SingleAsync(w => w.Id == session.WalletId);
        Assert.True(wallet.Held.Amount > 0m);
        Assert.Equal(2000m - wallet.Held.Amount, wallet.Available.Amount);

        // The customer is told the payment is still being processed. The notification is created by the
        // outbox handler, so give the worker a moment to publish the event.
        var notification = await WaitForAsync(
            () => db.Notifications
                .Where(n => n.PaymentId == paymentId && n.Trigger == NotificationTrigger.PaymentUnknown)
                .ToListAsync(),
            found => found.Count > 0,
            TimeSpan.FromSeconds(15));

        Assert.NotEmpty(notification);
        Assert.Contains(notification, n => n.Channel == NotificationChannel.Sms);
    }

    // ---------- helpers ----------

    private static async Task<decimal> ChargedFeeAsync(PayLink.Host.Persistence.PayLinkDbContext db, Guid paymentId)
    {
        var payment = await db.Payments.SingleAsync(p => p.Id == paymentId);
        return payment.Fee.Amount;
    }

    private sealed record Session(Guid AccountId, Guid WalletId);

    private static async Task<Session> RegisterLoginAndFundAsync(HttpClient client, decimal amount)
    {
        var phone = $"+2012{Random.Shared.Next(1000000, 9999999)}";

        var register = await client.PostAsJsonAsync(
            "/api/accounts-wallet/accounts",
            new { phone, name = "Integration Test", password = Password });

        Assert.True(register.StatusCode == HttpStatusCode.Created,
            $"register returned {(int)register.StatusCode}: {await register.Content.ReadAsStringAsync()}");

        var registered = await register.Content.ReadFromJsonAsync<JsonElement>();
        var accountId = registered.GetProperty("id").GetGuid();

        var login = await client.PostAsJsonAsync(
            "/api/accounts-wallet/auth/login",
            new { phone, password = Password });

        Assert.True(login.StatusCode == HttpStatusCode.OK,
            $"login returned {(int)login.StatusCode}: {await login.Content.ReadAsStringAsync()}");

        var token = (await login.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("accessToken").GetString();
        Assert.False(string.IsNullOrWhiteSpace(token));

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var accountResponse = await client.GetAsync($"/api/accounts-wallet/accounts/{accountId}");
        Assert.True(accountResponse.StatusCode == HttpStatusCode.OK,
            $"account read returned {(int)accountResponse.StatusCode}: {await accountResponse.Content.ReadAsStringAsync()}");

        var account = await accountResponse.Content.ReadFromJsonAsync<JsonElement>();
        var walletId = account.GetProperty("walletId").GetGuid();

        using var topUpRequest = new HttpRequestMessage(HttpMethod.Post, $"/api/accounts-wallet/wallets/{walletId}/top-ups")
        {
            Content = JsonContent.Create(new { amount, method = "Card", cardToken = "test-card-token" })
        };
        topUpRequest.Headers.Add("Idempotency-Key", $"it-topup-{Guid.NewGuid():N}");

        var topUp = await client.SendAsync(topUpRequest);

        Assert.True(topUp.StatusCode == HttpStatusCode.OK,
            $"top-up returned {(int)topUp.StatusCode}: {await topUp.Content.ReadAsStringAsync()}");

        return new Session(accountId, walletId);
    }

    private static async Task<HttpResponseMessage> PostPaymentAsync(
        HttpClient client,
        string idempotencyKey,
        object body)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/payments")
        {
            Content = JsonContent.Create(body)
        };

        request.Headers.Add("Idempotency-Key", idempotencyKey);

        return await client.SendAsync(request);
    }

    private static async Task<List<T>> WaitForAsync<T>(
        Func<Task<List<T>>> read,
        Func<List<T>, bool> isReady,
        TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        List<T> last = [];

        while (DateTime.UtcNow < deadline)
        {
            last = await read();

            if (isReady(last))
                return last;

            await Task.Delay(250);
        }

        return last;
    }
}
