using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PayLink.Contracts.Billers;
using PayLink.Contracts.Security;
using PayLink.Notifications.Domain;
using PayLink.PaymentProcessing.Domain;
using PayLink.Reconciliation.Domain;

namespace PayLink.IntegrationTests;

/// <summary>
/// Hard cases #1-#7 plus FR-20 and FR-24 driven through the real HTTP pipeline: routing, JWT auth,
/// IdempotencyBehavior, handlers, wallet ledger, outbox workers, and database.
///
/// Database note: runs on the EF Core in-memory provider so CI does not require Docker/Postgres.
/// Postgres-specific behavior (unique index SQL, optimistic concurrency SQL, migrations) is covered
/// by unit tests and the Compose smoke job in CI.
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

        Assert.Equal(firstResult.GetProperty("id").GetGuid(), secondResult.GetProperty("id").GetGuid());
        Assert.Equal("Completed", secondResult.GetProperty("status").GetString());
        Assert.Equal(1, factory.Biller.PayCalls);

        await using var db = factory.CreateDbContext();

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
        Assert.NotNull(payment.NextRetryAt);

        var wallet = await db.Wallets.Include(w => w.Entries).SingleAsync(w => w.Id == session.WalletId);
        Assert.True(wallet.Held.Amount > 0m);
        Assert.Equal(2000m - wallet.Held.Amount, wallet.Available.Amount);

        var notifications = await WaitForAsync(
            () => db.Notifications
                .Where(n => n.PaymentId == paymentId && n.Trigger == NotificationTrigger.PaymentUnknown)
                .ToListAsync(),
            found => found.Count > 0,
            TimeSpan.FromSeconds(15));

        Assert.NotEmpty(notifications);
        Assert.Contains(notifications, n => n.Channel == NotificationChannel.Sms);
    }

    [Fact]
    public async Task HardCase3_BillerRefusal_ReleasesHoldRefundsPaymentAndQueuesSmsWithReason()
    {
        await using var factory = new PayLinkApiFactory();
        factory.Biller.Outcome = BillerPaymentOutcome.Failed;
        factory.Biller.FailureReason = "Amount exceeds bill";

        using var client = factory.CreateClient();

        var session = await RegisterLoginAndFundAsync(client, 2000m);

        var response = await PostPaymentAsync(
            client,
            "it-refusal-1",
            new { billerCode = "AQUA", customerReference = "METER-3003", amount = 150m });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var result = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Refunded", result.GetProperty("status").GetString());
        Assert.Equal("Amount exceeds bill", result.GetProperty("failureReason").GetString());

        var paymentId = result.GetProperty("id").GetGuid();

        await using var db = factory.CreateDbContext();

        var wallet = await db.Wallets.Include(w => w.Entries).SingleAsync(w => w.Id == session.WalletId);
        Assert.Equal(2000m, wallet.Available.Amount);
        Assert.Equal(0m, wallet.Held.Amount);

        var notifications = await WaitForAsync(
            () => db.Notifications
                .Where(n => n.PaymentId == paymentId && n.Trigger == NotificationTrigger.PaymentFailed)
                .ToListAsync(),
            found => found.Count > 0,
            TimeSpan.FromSeconds(15));

        Assert.Contains(notifications, n => n.Channel == NotificationChannel.Sms && n.Payload.Contains("Amount exceeds bill"));
    }

    [Fact]
    public async Task HardCase4_TwoPaymentsExceedingBalance_OnlyFirstSucceedsAndBalanceNeverNegative()
    {
        await using var factory = new PayLinkApiFactory();
        using var client = factory.CreateClient();

        // Covers one 350.00 + 2.50 = 352.50 payment, not two.
        var session = await RegisterLoginAndFundAsync(client, 400m);

        var first = await PostPaymentAsync(
            client,
            "it-bal-1",
            new { billerCode = "ELECTRO", customerReference = "METER-4004", amount = 350m });
        var second = await PostPaymentAsync(
            client,
            "it-bal-2",
            new { billerCode = "ELECTRO", customerReference = "METER-4004", amount = 350m });

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);

        var firstJson = await first.Content.ReadFromJsonAsync<JsonElement>();
        var secondJson = await second.Content.ReadFromJsonAsync<JsonElement>();

        Assert.Equal("Completed", firstJson.GetProperty("status").GetString());
        Assert.Equal("Rejected", secondJson.GetProperty("status").GetString());

        await using var db = factory.CreateDbContext();
        var wallet = await db.Wallets.Include(w => w.Entries).SingleAsync(w => w.Id == session.WalletId);
        Assert.True(wallet.Available.Amount >= 0m);
        Assert.Equal(400m - 352.50m, wallet.Available.Amount);
        Assert.Equal(0m, wallet.Held.Amount);
    }

    [Fact]
    public async Task HardCase5_SmsProviderDown_PaymentStillCompletesAndSmsIsMarkedUndelivered()
    {
        var overrides = new Dictionary<string, string?>
        {
            ["FakeNotificationProviders:SmsShouldFail"] = "true",
            ["Notifications:RetryDelaySeconds"] = "0",
            ["Notifications:MaxRetries"] = "3"
        };

        await using var factory = new PayLinkApiFactory(overrides);
        using var client = factory.CreateClient();

        await RegisterLoginAndFundAsync(client, 2000m);

        var response = await PostPaymentAsync(
            client,
            "it-sms-down-1",
            new { billerCode = "ELECTRO", customerReference = "METER-5005", amount = 350m });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var result = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Completed", result.GetProperty("status").GetString());

        var paymentId = result.GetProperty("id").GetGuid();

        await using var db = factory.CreateDbContext();

        var smsRows = await WaitForAsync(
            () => db.Notifications
                .AsNoTracking()
                .Where(n => n.PaymentId == paymentId
                         && n.Channel == NotificationChannel.Sms
                         && n.Status == NotificationStatus.Undelivered)
                .ToListAsync(),
            found => found.Count > 0,
            TimeSpan.FromSeconds(15));

        Assert.Single(smsRows);
        Assert.Equal(4, smsRows[0].RetryCount);

        var payment = await db.Payments.AsNoTracking().SingleAsync(p => p.Id == paymentId);
        Assert.Equal(PaymentStatus.Completed, payment.Status);
    }

    [Fact]
    public async Task HardCase6_DuplicateBillerCallback_CompletesPaymentOnce()
    {
        await using var factory = new PayLinkApiFactory();
        factory.Biller.Outcome = BillerPaymentOutcome.Unknown;

        using var client = factory.CreateClient();

        var session = await RegisterLoginAndFundAsync(client, 2000m);

        var payResponse = await PostPaymentAsync(
            client,
            "it-callback-pay-1",
            new { billerCode = "TOPUP", customerReference = "01012345678", amount = 100m });

        Assert.Equal(HttpStatusCode.OK, payResponse.StatusCode);
        var payResult = await payResponse.Content.ReadFromJsonAsync<JsonElement>();
        var paymentId = payResult.GetProperty("id").GetGuid();
        Assert.Equal("Unknown", payResult.GetProperty("status").GetString());

        var callbackPayload = new
        {
            eventId = $"evt-topup-{paymentId:N}",
            paymentReference = paymentId.ToString(),
            externalReference = "TOPUP-EXT-1",
            status = "success"
        };

        var cb1 = await client.PostAsJsonAsync("/api/billers/callback", callbackPayload);
        var cb2 = await client.PostAsJsonAsync("/api/billers/callback", callbackPayload);

        Assert.Equal(HttpStatusCode.OK, cb1.StatusCode);
        Assert.Equal(HttpStatusCode.OK, cb2.StatusCode);

        await using var db = factory.CreateDbContext();
        var payment = await db.Payments.SingleAsync(p => p.Id == paymentId);
        Assert.Equal(PaymentStatus.Completed, payment.Status);

        var wallet = await db.Wallets.Include(w => w.Entries).SingleAsync(w => w.Id == session.WalletId);
        var expectedTotal = 100m + payment.Fee.Amount;
        Assert.Equal(2000m - expectedTotal, wallet.Available.Amount);
        Assert.Equal(0m, wallet.Held.Amount);
    }

    [Fact]
    public async Task HardCase7_SettlementFileMismatch_FlagsDiscrepancyWithoutMutatingPayment()
    {
        await using var factory = new PayLinkApiFactory();
        factory.Biller.Outcome = BillerPaymentOutcome.Failed;
        factory.Biller.FailureReason = "Simulated refusal";

        using var client = factory.CreateClient();
        await RegisterLoginAndFundAsync(client, 2000m);

        var payResponse = await PostPaymentAsync(
            client,
            "it-recon-1",
            new { billerCode = "ELECTRO", customerReference = "METER-7007", amount = 350m });

        Assert.Equal(HttpStatusCode.OK, payResponse.StatusCode);
        var payResult = await payResponse.Content.ReadFromJsonAsync<JsonElement>();
        var paymentId = payResult.GetProperty("id").GetGuid();
        Assert.Equal("Refunded", payResult.GetProperty("status").GetString());

        // Settlement file claims the refunded payment was actually Paid.
        factory.Settlement.CsvContent = $"Reference,MeterNumber,Amount,Status\n{paymentId},METER-7007,350.00,Paid\n";

        var supportToken = IssueToken(factory, PayLinkRoles.Support);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", supportToken);

        var today = DateOnly.FromDateTime(DateTime.UtcNow).ToString("yyyy-MM-dd");
        var run = await client.PostAsync($"/api/reconciliation/run?billerCode=ELECTRO&date={today}&force=true", null);
        Assert.Equal(HttpStatusCode.OK, run.StatusCode);

        var discrepancies = await client.GetFromJsonAsync<JsonElement>(
            $"/api/reconciliation/discrepancies?billerCode=ELECTRO&date={today}");

        Assert.True(discrepancies.GetArrayLength() > 0);
        Assert.Contains(
            discrepancies.EnumerateArray(),
            item => item.GetProperty("paymentId").GetGuid() == paymentId
                 && item.GetProperty("kind").GetString() == ReconciliationItemKind.StatusMismatch.ToString());

        // Payment itself must remain untouched for support review.
        await using var db = factory.CreateDbContext();
        var payment = await db.Payments.AsNoTracking().SingleAsync(p => p.Id == paymentId);
        Assert.Equal(PaymentStatus.Refunded, payment.Status);
    }

    [Fact]
    public async Task Fr20AndFr24_StaffLookupAndAdminRuntimeLimits_WorkEndToEnd()
    {
        await using var factory = new PayLinkApiFactory();
        using var client = factory.CreateClient();

        await RegisterLoginAndFundAsync(client, 2000m);

        var payResponse = await PostPaymentAsync(
            client,
            "it-fr20-1",
            new { billerCode = "ELECTRO", customerReference = "METER-8008", amount = 350m });

        Assert.Equal(HttpStatusCode.OK, payResponse.StatusCode);
        var paymentId = (await payResponse.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

        // FR-20: Support looks up payment by ID
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", IssueToken(factory, PayLinkRoles.Support));
        var lookup = await client.GetFromJsonAsync<JsonElement>($"/api/payments/{paymentId}");
        Assert.Equal(paymentId, lookup.GetProperty("id").GetGuid());
        Assert.Equal("Completed", lookup.GetProperty("status").GetString());
        Assert.Equal($"/api/audit?entityType=Payment&entityId={paymentId}", lookup.GetProperty("auditHistoryUrl").GetString());

        // FR-24: Admin updates fraud limits at runtime without redeploying
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", IssueToken(factory, PayLinkRoles.Admin));
        var update = await client.PutAsJsonAsync(
            "/api/admin/limits",
            new { maxPaymentsPerMinute = 10, basicDailyLimit = 7500m, verifiedDailyLimit = 40000m });
        Assert.Equal(HttpStatusCode.OK, update.StatusCode);

        var current = await client.GetFromJsonAsync<JsonElement>("/api/admin/limits");
        Assert.Equal(10, current.GetProperty("maxPaymentsPerMinute").GetInt32());
        Assert.Equal(7500m, current.GetProperty("basicDailyLimit").GetDecimal());
        Assert.Equal(40000m, current.GetProperty("verifiedDailyLimit").GetDecimal());
    }

    // ---------- helpers ----------

    private static string IssueToken(PayLinkApiFactory factory, string role)
    {
        using var scope = factory.Services.CreateScope();
        var issuer = scope.ServiceProvider.GetRequiredService<ITokenIssuer>();
        return issuer.Issue(Guid.NewGuid(), role, Guid.NewGuid()).Value;
    }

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
