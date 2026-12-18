namespace PayLink.PaymentProcessing.Domain;

/// <summary>
/// Decision #1: the fraud day runs 00:00-23:59 Cairo local time, not UTC. Daily limits are counted
/// from the local business-day boundary converted back to UTC.
/// </summary>
public static class BusinessDay
{
    public static DateTime StartOfDayUtc(DateTime utcNow, string timeZoneId)
    {
        var zone = ResolveTimeZone(timeZoneId);
        var localNow = TimeZoneInfo.ConvertTimeFromUtc(
            DateTime.SpecifyKind(utcNow, DateTimeKind.Utc),
            zone);

        var localMidnight = DateTime.SpecifyKind(localNow.Date, DateTimeKind.Unspecified);

        // Egypt's spring-forward skips 00:00, which makes local midnight invalid on that one day a
        // year. Fall back to the offset in force before the skipped hour instead of throwing.
        if (zone.IsInvalidTime(localMidnight))
            return DateTime.SpecifyKind(localMidnight - zone.GetUtcOffset(localMidnight), DateTimeKind.Utc);

        return TimeZoneInfo.ConvertTimeToUtc(localMidnight, zone);
    }

    private static TimeZoneInfo ResolveTimeZone(string timeZoneId)
    {
        if (string.IsNullOrWhiteSpace(timeZoneId))
            return TimeZoneInfo.Utc;

        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById(timeZoneId);
        }
        catch (TimeZoneNotFoundException)
        {
            return TimeZoneInfo.Utc;
        }
        catch (InvalidTimeZoneException)
        {
            return TimeZoneInfo.Utc;
        }
    }
}
