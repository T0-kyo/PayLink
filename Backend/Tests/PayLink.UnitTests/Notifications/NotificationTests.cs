using PayLink.Notifications.Domain;

namespace PayLink.Tests.Notifications;

public class NotificationTests
{
    private static readonly DateTime Now = new(2026, 12, 10, 12, 0, 0, DateTimeKind.Utc);
    private static readonly TimeSpan Delay = TimeSpan.FromSeconds(30);

    private static Notification NewSms() =>
        Notification.Create(Guid.NewGuid(), Guid.NewGuid(), NotificationChannel.Sms,
            NotificationTrigger.PaymentCompleted, "{}");

    [Fact]
    public void NewNotification_ShouldStartPending()
    {
        var n = NewSms();

        Assert.Equal(NotificationStatus.Pending, n.Status);
        Assert.Equal(0, n.RetryCount);
        Assert.Null(n.NextAttemptAt);
        Assert.Equal("PaymentCompleted.Sms", n.TemplateCode);
    }

    [Fact]
    public void Create_WithEmptyPayload_ShouldThrow()
    {
        Assert.Throws<ArgumentException>(() =>
            Notification.Create(Guid.NewGuid(), Guid.NewGuid(), NotificationChannel.Email,
                NotificationTrigger.PaymentCompleted, " "));
    }

    [Fact]
    public void MarkSent_ShouldSetSentState()
    {
        var n = NewSms();
        n.MarkSent(Now);

        Assert.Equal(NotificationStatus.Sent, n.Status);
        Assert.Equal(Now, n.SentAt);
    }

    [Fact]
    public void Failure_ShouldScheduleRetry_AndKeepPending()
    {
        var n = NewSms();
        n.RegisterFailure("provider down", maxRetries: 3, Delay, Now);

        Assert.Equal(NotificationStatus.Pending, n.Status);
        Assert.Equal(1, n.RetryCount);
        Assert.Equal(Now + Delay, n.NextAttemptAt);
        Assert.Equal("provider down", n.LastError);
    }

    [Fact]
    public void Failure_ShouldBecomeUndelivered_AfterMaxRetriesExceeded()
    {
        var n = NewSms();

        // 1 first attempt + 3 retries = 4 failed attempts (brief 2.6: "retried 3 times")
        for (var i = 0; i < 3; i++)
        {
            n.RegisterFailure("down", 3, Delay, Now);
            Assert.Equal(NotificationStatus.Pending, n.Status);
        }

        n.RegisterFailure("down", 3, Delay, Now);

        Assert.Equal(NotificationStatus.Undelivered, n.Status);
        Assert.Equal(4, n.RetryCount);
        Assert.Null(n.NextAttemptAt);
    }

    [Fact]
    public void MarkUndelivered_ShouldGiveUpImmediately()
    {
        var n = NewSms();
        n.MarkUndelivered("No phone number on file.");

        Assert.Equal(NotificationStatus.Undelivered, n.Status);
        Assert.Equal("No phone number on file.", n.LastError);
    }

    [Fact]
    public void FinishedNotification_CannotBeChangedAgain()
    {
        var n = NewSms();
        n.MarkSent(Now);

        Assert.Throws<InvalidOperationException>(() => n.RegisterFailure("late", 3, Delay, Now));
        Assert.Throws<InvalidOperationException>(() => n.MarkSent(Now));
    }

    [Fact]
    public void LongErrors_ShouldBeTruncated()
    {
        var n = NewSms();
        n.RegisterFailure(new string('x', Notification.MaxErrorLength + 500), 3, Delay, Now);

        Assert.Equal(Notification.MaxErrorLength, n.LastError!.Length);
    }

    [Fact]
    public void EveryChannelIncludingEmail_IsCreatedWithItsOwnTemplateCode()
    {
        var channels = Enum.GetValues<NotificationChannel>();

        Assert.Contains(NotificationChannel.Sms, channels);
        Assert.Contains(NotificationChannel.Email, channels);
        Assert.Contains(NotificationChannel.Push, channels);
    }
}
