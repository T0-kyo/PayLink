using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using PayLink.Contracts.Accounts;
using PayLink.Contracts.Data;
using PayLink.Contracts.Payments;
using PayLink.Notifications.Application;
using PayLink.Notifications.Application.Handlers;
using PayLink.Notifications.Application.Ports;
using PayLink.Notifications.Application.Templates;
using PayLink.Notifications.Domain;
using PayLink.Notifications.Infrastructure.Persistence.Configurations;

namespace PayLink.Tests.Notifications;

public class NotificationPipelineTests
{
    // ---------- Handler: event -> Pending rows ----------

    [Fact]
    public async Task CompletedEvent_ShouldCreateOnePendingRowPerChannel()
    {
        await using var db = NewDb();
        var evt = CompletedEvent();

        await new PaymentEventsNotificationHandler(db).Handle(evt, default);

        var rows = await db.Set<Notification>().ToListAsync();
        Assert.Equal(3, rows.Count);
        Assert.All(rows, r =>
        {
            Assert.Equal(NotificationStatus.Pending, r.Status);
            Assert.Equal(evt.PaymentId, r.PaymentId);
            Assert.Equal(NotificationTrigger.PaymentCompleted, r.Trigger);
        });
        Assert.Contains(rows, r => r.Channel == NotificationChannel.Sms);
        Assert.Contains(rows, r => r.Channel == NotificationChannel.Email);
        Assert.Contains(rows, r => r.Channel == NotificationChannel.Push);
    }

    [Fact]
    public async Task SameEventDeliveredTwice_ShouldNotCreateDuplicates()
    {
        await using var db = NewDb();
        var handler = new PaymentEventsNotificationHandler(db);
        var evt = CompletedEvent();

        await handler.Handle(evt, default);
        await handler.Handle(evt, default); // Outbox is at-least-once

        Assert.Equal(3, await db.Set<Notification>().CountAsync());
    }

    [Fact]
    public async Task FailedAndUnknownEvents_ShouldCreateTheirOwnNotifications()
    {
        await using var db = NewDb();
        var handler = new PaymentEventsNotificationHandler(db);
        var paymentId = Guid.NewGuid();
        var accountId = Guid.NewGuid();

        await handler.Handle(new PaymentUnknownEvent(paymentId, accountId, "ELECTRO", 100m, DateTimeOffset.UtcNow), default);
        await handler.Handle(new PaymentFailedEvent(paymentId, accountId, "ELECTRO", 100m, "Declined", DateTimeOffset.UtcNow), default);

        var triggers = await db.Set<Notification>().Select(n => n.Trigger).Distinct().ToListAsync();
        Assert.Contains(NotificationTrigger.PaymentUnknown, triggers);
        Assert.Contains(NotificationTrigger.PaymentFailed, triggers);
        Assert.Equal(6, await db.Set<Notification>().CountAsync());
    }

    // ---------- Processor: hard case 5 (SMS provider down) ----------

    [Fact]
    public async Task HardCase5_SmsDown_EmailAndPushStillSent_SmsEndsUndelivered()
    {
        await using var db = NewDb();
        var sms = new ToggleSmsSender { ShouldFail = true };
        var email = new RecordingEmailSender();
        var push = new RecordingPushSender();
        var clock = new TestClock();
        var processor = NewProcessor(db, sms, email, push, clock);

        await new PaymentEventsNotificationHandler(db).Handle(CompletedEvent(), default);

        // 1 first attempt + 3 retries; advance past the retry delay between passes.
        for (var pass = 0; pass < 4; pass++)
        {
            await processor.ProcessDueAsync();
            clock.Advance(TimeSpan.FromSeconds(31));
        }

        var smsRow = await db.Set<Notification>().SingleAsync(n => n.Channel == NotificationChannel.Sms);
        var emailRow = await db.Set<Notification>().SingleAsync(n => n.Channel == NotificationChannel.Email);
        var pushRow = await db.Set<Notification>().SingleAsync(n => n.Channel == NotificationChannel.Push);

        Assert.Equal(NotificationStatus.Undelivered, smsRow.Status);
        Assert.Equal(4, smsRow.RetryCount);
        Assert.Equal(4, sms.Calls);

        Assert.Equal(NotificationStatus.Sent, emailRow.Status);
        Assert.Equal(1, email.Calls); // sent once, never repeated
        Assert.Equal(NotificationStatus.Sent, pushRow.Status);
        Assert.Equal(1, push.Calls);
    }

    [Fact]
    public async Task HardCase3_FailedPaymentSms_CarriesTheBillerReason()
    {
        await using var db = NewDb();
        var sms = new ToggleSmsSender();
        var processor = NewProcessor(db, sms, new RecordingEmailSender(), new RecordingPushSender(), new TestClock());

        var accountId = Guid.NewGuid();
        await new PaymentEventsNotificationHandler(db).Handle(
            new PaymentFailedEvent(Guid.NewGuid(), accountId, "AQUA", 200m, "Meter not found", DateTimeOffset.UtcNow),
            default);

        await processor.ProcessDueAsync();

        Assert.Contains(sms.Messages, m => m.Contains("Meter not found", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task SmsRecoversBeforeRetryLimit_ShouldBeSent()
    {
        await using var db = NewDb();
        var sms = new ToggleSmsSender { ShouldFail = true };
        var clock = new TestClock();
        var processor = NewProcessor(db, sms, new RecordingEmailSender(), new RecordingPushSender(), clock);

        await new PaymentEventsNotificationHandler(db).Handle(CompletedEvent(), default);

        await processor.ProcessDueAsync();          // fails (attempt 1)
        clock.Advance(TimeSpan.FromSeconds(31));
        sms.ShouldFail = false;                      // provider comes back
        await processor.ProcessDueAsync();          // succeeds

        var smsRow = await db.Set<Notification>().SingleAsync(n => n.Channel == NotificationChannel.Sms);
        Assert.Equal(NotificationStatus.Sent, smsRow.Status);
        Assert.Equal(1, smsRow.RetryCount);
    }

    [Fact]
    public async Task FailedNotification_ShouldNotBeRetriedBeforeDelayPasses()
    {
        await using var db = NewDb();
        var sms = new ToggleSmsSender { ShouldFail = true };
        var processor = NewProcessor(db, sms, new RecordingEmailSender(), new RecordingPushSender(), new TestClock());

        await new PaymentEventsNotificationHandler(db).Handle(CompletedEvent(), default);

        await processor.ProcessDueAsync();
        var secondPass = await processor.ProcessDueAsync(); // same instant -> SMS not due yet

        Assert.Equal(0, secondPass);
        Assert.Equal(1, sms.Calls);
    }

    [Fact]
    public async Task MissingPhoneNumber_ShouldMarkSmsUndelivered_WithoutRetrying()
    {
        await using var db = NewDb();
        var sms = new ToggleSmsSender();
        var processor = NewProcessor(db, sms, new RecordingEmailSender(), new RecordingPushSender(), new TestClock(),
            contact: new AccountContact(PhoneNumber: null, DeviceToken: "device-1", EmailAddress: "sara@example.test"));

        await new PaymentEventsNotificationHandler(db).Handle(CompletedEvent(), default);
        await processor.ProcessDueAsync();

        var smsRow = await db.Set<Notification>().SingleAsync(n => n.Channel == NotificationChannel.Sms);
        Assert.Equal(NotificationStatus.Undelivered, smsRow.Status);
        Assert.Equal(0, sms.Calls);
    }

    [Fact]
    public async Task MissingEmailAddress_ShouldMarkEmailUndelivered_WithoutRetrying()
    {
        await using var db = NewDb();
        var email = new RecordingEmailSender();
        var processor = NewProcessor(db, new ToggleSmsSender(), email, new RecordingPushSender(), new TestClock(),
            contact: new AccountContact(PhoneNumber: "+201000000000", DeviceToken: "device-1", EmailAddress: null));

        await new PaymentEventsNotificationHandler(db).Handle(CompletedEvent(), default);
        await processor.ProcessDueAsync();

        var emailRow = await db.Set<Notification>().SingleAsync(n => n.Channel == NotificationChannel.Email);
        Assert.Equal(NotificationStatus.Undelivered, emailRow.Status);
        Assert.Equal(0, email.Calls);
    }

    // ---------- helpers ----------

    private static PaymentCompletedEvent CompletedEvent() =>
        new(Guid.NewGuid(), Guid.NewGuid(), "ELECTRO", 350m, 2.5m, DateTimeOffset.UtcNow);

    private static TestDbContext NewDb() =>
        new(new DbContextOptionsBuilder<TestDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);

    private static NotificationDeliveryProcessor NewProcessor(
        IApplicationDbContext db,
        ISmsSender sms,
        IEmailSender email,
        IPushSender push,
        TimeProvider clock,
        AccountContact? contact = null) =>
        new(db, sms, email, push,
            new FixedContactService(contact ?? new AccountContact("+201000000000", "device-1", "sara@example.test")),
            Options.Create(new NotificationSettings
            {
                BatchSize = 20,
                MaxRetries = 3,
                RetryDelaySeconds = 30,
                SendTimeoutSeconds = 5
            }),
            Options.Create(new NotificationTemplates()),
            clock,
            NullLogger<NotificationDeliveryProcessor>.Instance);

    private sealed class TestDbContext(DbContextOptions<TestDbContext> options)
        : DbContext(options), IApplicationDbContext
    {
        protected override void OnModelCreating(ModelBuilder modelBuilder) =>
            modelBuilder.ApplyConfiguration(new NotificationConfiguration());
    }

    private sealed class TestClock : TimeProvider
    {
        private DateTimeOffset _now = new(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => _now;
        public void Advance(TimeSpan by) => _now += by;
    }

    private sealed class ToggleSmsSender : ISmsSender
    {
        public bool ShouldFail { get; set; }
        public int Calls { get; private set; }
        public List<string> Messages { get; } = [];

        public Task SendAsync(string phoneNumber, string message, CancellationToken ct = default)
        {
            Calls++;
            Messages.Add(message);

            return ShouldFail
                ? throw new InvalidOperationException("SMS provider unavailable (test).")
                : Task.CompletedTask;
        }
    }

    private sealed class RecordingEmailSender : IEmailSender
    {
        public int Calls { get; private set; }

        public Task SendAsync(string emailAddress, string subject, string body, CancellationToken ct = default)
        {
            Calls++;
            return Task.CompletedTask;
        }
    }

    private sealed class RecordingPushSender : IPushSender
    {
        public int Calls { get; private set; }

        public Task SendAsync(string deviceToken, string title, string body, CancellationToken ct = default)
        {
            Calls++;
            return Task.CompletedTask;
        }
    }

    private sealed class FixedContactService(AccountContact? contact) : IAccountContactService
    {
        public Task<AccountContact?> GetContactAsync(Guid accountId, CancellationToken ct = default) =>
            Task.FromResult(contact);
    }
}
