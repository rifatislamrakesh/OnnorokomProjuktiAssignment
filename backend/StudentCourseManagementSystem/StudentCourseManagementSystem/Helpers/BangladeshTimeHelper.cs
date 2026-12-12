using System.Globalization;
using System.Text.RegularExpressions;

namespace StudentCourseManagementSystem.Helpers;

public static partial class BangladeshTimeHelper
{
    public static readonly TimeSpan BdOffset = TimeSpan.FromHours(6);

    [GeneratedRegex(@"^\d{4}-\d{2}-\d{2}($|[Tt ]\d{2}:\d{2}(:\d{2}(\.\d{1,7})?)?([Zz]|[+-]\d{2}(:?\d{2})?)?$)")]
    private static partial Regex IsoDateTimePattern();

    [GeneratedRegex(@"([Zz]|[+-]\d{2}(:?\d{2})?)$")]
    private static partial Regex ExplicitOffsetPattern();

    public static DateOnly GetTodayDate()
    {
        var bdNow = DateTimeOffset.UtcNow.ToOffset(BdOffset);
        return DateOnly.FromDateTime(bdNow.DateTime);
    }

    public static string ToBdDateString(DateTimeOffset utcTime)
    {
        var bdTime = utcTime.ToOffset(BdOffset);
        return bdTime.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    }

    public static (DateTimeOffset StartUtc, DateTimeOffset EndUtc) GetUtcRangeForBdDate(DateOnly bdDate)
    {
        var startBd = new DateTimeOffset(bdDate.Year, bdDate.Month, bdDate.Day, 0, 0, 0, BdOffset);
        var endBd = startBd.AddDays(1);
        return (startBd.ToUniversalTime(), endBd.ToUniversalTime());
    }

    public static bool TryParseBdDate(string? rawDate, out DateOnly bdDate)
    {
        if (string.IsNullOrWhiteSpace(rawDate))
        {
            bdDate = GetTodayDate();
            return true;
        }

        return DateOnly.TryParseExact(
            rawDate.Trim(),
            "yyyy-MM-dd",
            CultureInfo.InvariantCulture,
            DateTimeStyles.None,
            out bdDate);
    }

    public static bool TryParseReceivedAt(string? raw, DateTimeOffset nowUtc, out DateTimeOffset receivedAtUtc, out string? error)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            receivedAtUtc = nowUtc;
            error = null;
            return true;
        }

        var text = raw.Trim();
        if (!IsoDateTimePattern().IsMatch(text))
        {
            receivedAtUtc = default;
            error = "Invalid receivedAt timestamp format. Use ISO-8601 format (e.g. 2026-12-12T10:30:00+06:00).";
            return false;
        }

        bool hasExplicitOffset = ExplicitOffsetPattern().IsMatch(text);

        if (hasExplicitOffset)
        {
            if (!DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var parsed))
            {
                receivedAtUtc = default;
                error = "Invalid receivedAt timestamp format. Use ISO-8601 format.";
                return false;
            }
            receivedAtUtc = parsed.ToUniversalTime();
        }
        else
        {
            if (!DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out var localDateTime))
            {
                receivedAtUtc = default;
                error = "Invalid receivedAt timestamp format. Use ISO-8601 format.";
                return false;
            }
            var bdDateTime = new DateTimeOffset(DateTime.SpecifyKind(localDateTime, DateTimeKind.Unspecified), BdOffset);
            receivedAtUtc = bdDateTime.ToUniversalTime();
        }

        if (receivedAtUtc > nowUtc)
        {
            error = "Payment receivedAt cannot be in the future.";
            return false;
        }

        error = null;
        return true;
    }
}
