using PayLink.PaymentProcessing.Domain;

namespace PayLink.Tests.PaymentProcessing;

/// <summary>
/// Decision #1: the fraud day runs 00:00-23:59 Cairo time. Between 00:00 and 02:00/03:00 Cairo the
/// UTC-day window was still counting yesterday's payments against today's limit.
/// </summary>
public class BusinessDayTests
{
    private const string Cairo = "Africa/Cairo";

    [Fact]
    public void StartOfDayUtc_AfterCairoMidnight_ReturnsPreviousUtcEvening()
    {
        // 22:30 UTC on 18 Dec is 00:30 on 19 Dec in Cairo (UTC+2), so the business day began at
        // 22:00 UTC on 18 Dec.
        var start = BusinessDay.StartOfDayUtc(new DateTime(2026, 12, 18, 22, 30, 0, DateTimeKind.Utc), Cairo);

        Assert.Equal(new DateTime(2026, 12, 18, 22, 0, 0, DateTimeKind.Utc), start);
    }

    [Fact]
    public void StartOfDayUtc_BeforeCairoMidnight_ReturnsPreviousUtcEvening()
    {
        // 21:30 UTC on 18 Dec is 23:30 on 18 Dec in Cairo.
        var start = BusinessDay.StartOfDayUtc(new DateTime(2026, 12, 18, 21, 30, 0, DateTimeKind.Utc), Cairo);

        Assert.Equal(new DateTime(2026, 12, 17, 22, 0, 0, DateTimeKind.Utc), start);
    }

    [Fact]
    public void StartOfDayUtc_DuringCairoSummerTime_UsesTheDstOffset()
    {
        // July: Cairo is UTC+3. 21:30 UTC on 15 Jul is 00:30 on 16 Jul locally.
        var start = BusinessDay.StartOfDayUtc(new DateTime(2026, 7, 15, 21, 30, 0, DateTimeKind.Utc), Cairo);

        Assert.Equal(new DateTime(2026, 7, 15, 21, 0, 0, DateTimeKind.Utc), start);
    }

    [Fact]
    public void StartOfDayUtc_OnSpringForwardDay_DoesNotThrowWhenLocalMidnightIsSkipped()
    {
        // Egypt moves to summer time at 00:00 on the last Friday of April, so local midnight on
        // 24 Apr 2026 does not exist. The boundary must still resolve (the day starts when the
        // clock jumps), not throw inside the payment path.
        var start = BusinessDay.StartOfDayUtc(new DateTime(2026, 4, 24, 10, 0, 0, DateTimeKind.Utc), Cairo);

        Assert.Equal(new DateTime(2026, 4, 23, 22, 0, 0, DateTimeKind.Utc), start);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("Not/AZone")]
    public void StartOfDayUtc_UnknownTimeZone_FallsBackToUtcDay(string timeZoneId)
    {
        var start = BusinessDay.StartOfDayUtc(new DateTime(2026, 12, 18, 22, 30, 0, DateTimeKind.Utc), timeZoneId);

        Assert.Equal(new DateTime(2026, 12, 18, 0, 0, 0, DateTimeKind.Utc), start);
    }
}
