namespace DinaryPOS.Desktop.Features.Reports;

internal static class ReportDateRangeHelper
{
    public static (DateTimeOffset? FromUtc, DateTimeOffset? ToUtc) Resolve(
        DateTimeOffset localNow,
        string preset,
        DateTime? customFromDate,
        DateTime? customToDate)
    {
        var todayStartLocal = new DateTimeOffset(localNow.Year, localNow.Month, localNow.Day, 0, 0, 0, localNow.Offset);

        return preset switch
        {
            "today" => (todayStartLocal.ToUniversalTime(), null),
            "week" => (todayStartLocal.AddDays(-6).ToUniversalTime(), null),
            "month" => (new DateTimeOffset(localNow.Year, localNow.Month, 1, 0, 0, 0, localNow.Offset).ToUniversalTime(), null),
            "year" => (new DateTimeOffset(localNow.Year, 1, 1, 0, 0, 0, localNow.Offset).ToUniversalTime(), null),
            "custom" => ResolveCustom(customFromDate, customToDate, localNow.Offset),
            _ => (null, null),
        };
    }

    private static (DateTimeOffset? FromUtc, DateTimeOffset? ToUtc) ResolveCustom(
        DateTime? fromDate,
        DateTime? toDate,
        TimeSpan localOffset)
    {
        DateTimeOffset? fromUtc = fromDate.HasValue
            ? new DateTimeOffset(fromDate.Value.Year, fromDate.Value.Month, fromDate.Value.Day, 0, 0, 0, localOffset).ToUniversalTime()
            : null;

        DateTimeOffset? toUtc = toDate.HasValue
            ? new DateTimeOffset(toDate.Value.Year, toDate.Value.Month, toDate.Value.Day, 0, 0, 0, localOffset).AddDays(1).AddTicks(-1).ToUniversalTime()
            : null;

        return (fromUtc, toUtc);
    }
}
