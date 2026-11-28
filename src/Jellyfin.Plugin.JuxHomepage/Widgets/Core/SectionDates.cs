using System.Globalization;

namespace Jellyfin.Plugin.JuxHomepage.Widgets;

/// <summary>
/// The dates between which a section shows (<see cref="WidgetConfig.StartDate"/>,
/// <see cref="WidgetConfig.EndDate"/>). A date is a day of one year (<c>yyyy-MM-dd</c>) or a day of every
/// year (<c>MM-dd</c>); both dates of a row are of the same kind. A window of one year may have a single
/// bound; a window of every year needs both, and may run across the new year (12-26 to 01-06). Both days
/// are part of the window, in the local time of the server.
/// </summary>
public static class SectionDates
{
    private const string DayFormat = "yyyy-MM-dd";
    private const string YearlyFormat = "MM-dd";

    /// <summary>Tells whether a row shows on a day.</summary>
    /// <param name="row">The row.</param>
    /// <param name="today">The day, in the local time of the server.</param>
    /// <param name="windowRequired">Whether a row without dates is hidden (a seasonal section) rather than always shown.</param>
    /// <returns>True when the day is in the window of the row.</returns>
    public static bool IsOpen(WidgetConfig row, DateOnly today, bool windowRequired)
    {
        var hasStart = TryParse(row.StartDate, out var start, out var startYearly);
        var hasEnd = TryParse(row.EndDate, out var end, out var endYearly);
        if (!hasStart && !hasEnd)
        {
            return !windowRequired;
        }

        if (startYearly || endYearly)
        {
            if (!startYearly || !endYearly)
            {
                return false;
            }

            var day = (today.Month, today.Day);
            var first = (start.Month, start.Day);
            var last = (end.Month, end.Day);
            return first.CompareTo(last) <= 0
                ? day.CompareTo(first) >= 0 && day.CompareTo(last) <= 0
                : day.CompareTo(first) >= 0 || day.CompareTo(last) <= 0;
        }

        return (!hasStart || today >= start) && (!hasEnd || today <= end);
    }

    /// <summary>
    /// Drops from a row the dates that are not a real day, and both dates when they are not of the same
    /// kind or when a window of every year lacks one of them: a row never keeps a window it could not show.
    /// </summary>
    /// <param name="row">The row to change in place.</param>
    public static void Normalize(WidgetConfig row)
    {
        var hasStart = TryParse(row.StartDate, out var start, out var startYearly);
        var hasEnd = TryParse(row.EndDate, out var end, out var endYearly);
        if ((startYearly || endYearly) && !(startYearly && endYearly))
        {
            hasStart = false;
            hasEnd = false;
        }

        row.StartDate = hasStart ? Format(start, startYearly) : null;
        row.EndDate = hasEnd ? Format(end, endYearly) : null;
    }

    /// <summary>Reads a date of a row.</summary>
    /// <param name="value">The stored text.</param>
    /// <param name="date">The day; of the leap year 2000 for a day of every year, so 02-29 is one.</param>
    /// <param name="yearly">Whether the date is a day of every year.</param>
    /// <returns>False for an empty text or one that is not a real day.</returns>
    internal static bool TryParse(string? value, out DateOnly date, out bool yearly)
    {
        yearly = false;
        date = default;
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        var text = value.Trim();
        if (DateOnly.TryParseExact(text, DayFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out date))
        {
            return true;
        }

        yearly = DateOnly.TryParseExact("2000-" + text, DayFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out date);
        return yearly;
    }

    private static string Format(DateOnly date, bool yearly) =>
        date.ToString(yearly ? YearlyFormat : DayFormat, CultureInfo.InvariantCulture);
}
