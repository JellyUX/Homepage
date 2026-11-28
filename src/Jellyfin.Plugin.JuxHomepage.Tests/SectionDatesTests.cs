using Jellyfin.Plugin.JuxHomepage.Widgets;
using Xunit;

namespace Jellyfin.Plugin.JuxHomepage.Tests;

// D-08: the dates of a section, a day of one year or of every year.
public sealed class SectionDatesTests
{
    [Theory]
    [InlineData(null, null, "2026-11-28", true)]
    [InlineData("2026-05-12", "2026-05-24", "2026-05-11", false)]
    [InlineData("2026-05-12", "2026-05-24", "2026-05-12", true)]
    [InlineData("2026-05-12", "2026-05-24", "2026-05-24", true)]
    [InlineData("2026-05-12", "2026-05-24", "2026-05-25", false)]
    [InlineData("2026-05-12", "2026-05-24", "2027-05-13", false)]
    [InlineData("2026-05-12", null, "2026-05-11", false)]
    [InlineData("2026-05-12", null, "2031-01-01", true)]
    [InlineData(null, "2026-05-24", "2020-01-01", true)]
    [InlineData(null, "2026-05-24", "2026-05-25", false)]
    [InlineData("2026-05-24", "2026-05-12", "2026-05-20", false)]
    public void IsOpen_AWindowOfOneYear_IncludesBothItsDays_AndMayHaveASingleBound(string? start, string? end, string today, bool open)
    {
        Assert.Equal(open, SectionDates.IsOpen(Row(start, end), DateOnly.Parse(today, System.Globalization.CultureInfo.InvariantCulture), windowRequired: false));
    }

    [Theory]
    [InlineData("10-01", "10-31", "2026-09-30", false)]
    [InlineData("10-01", "10-31", "2026-10-01", true)]
    [InlineData("10-01", "10-31", "2031-10-31", true)]
    [InlineData("10-01", "10-31", "2026-11-01", false)]
    [InlineData("12-26", "01-06", "2026-12-25", false)]
    [InlineData("12-26", "01-06", "2026-12-26", true)]
    [InlineData("12-26", "01-06", "2027-01-03", true)]
    [InlineData("12-26", "01-06", "2027-01-07", false)]
    [InlineData("02-01", "02-29", "2027-02-28", true)]
    [InlineData("02-29", "02-29", "2028-02-29", true)]
    [InlineData("02-29", "02-29", "2027-02-28", false)]
    public void IsOpen_AWindowOfEveryYear_ComesBackEachYear_AndMayRunAcrossTheNewYear(string start, string end, string today, bool open)
    {
        Assert.Equal(open, SectionDates.IsOpen(Row(start, end), DateOnly.Parse(today, System.Globalization.CultureInfo.InvariantCulture), windowRequired: false));
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("", " ")]
    [InlineData("not a date", "13-40")]
    public void IsOpen_ARowWithoutAnyRealDate_IsAlwaysShown_UnlessItsWidgetRequiresDates(string? start, string? end)
    {
        var today = new DateOnly(2026, 11, 28);

        Assert.True(SectionDates.IsOpen(Row(start, end), today, windowRequired: false));
        Assert.False(SectionDates.IsOpen(Row(start, end), today, windowRequired: true));
    }

    [Theory]
    [InlineData("10-01", null)]
    [InlineData(null, "10-31")]
    [InlineData("10-01", "2026-10-31")]
    public void IsOpen_AWindowOfEveryYearWithoutBothItsDays_NeverOpens(string? start, string? end)
    {
        Assert.False(SectionDates.IsOpen(Row(start, end), new DateOnly(2026, 10, 15), windowRequired: false));
    }

    [Theory]
    [InlineData("02-29", true, true)]
    [InlineData("10-31", true, true)]
    [InlineData("2028-02-29", true, false)]
    [InlineData("2027-02-29", false, false)]
    [InlineData("02-30", false, false)]
    [InlineData("13-01", false, false)]
    [InlineData("1-5", false, false)]
    [InlineData("2026-5-1", false, false)]
    [InlineData("", false, false)]
    [InlineData(null, false, false)]
    public void TryParse_AcceptsARealDayOfOneYearOrOfEveryYear(string? value, bool parsed, bool yearly)
    {
        Assert.Equal(parsed, SectionDates.TryParse(value, out _, out var isYearly));
        Assert.Equal(yearly, isYearly);
    }

    private static WidgetConfig Row(string? start, string? end) => new() { StartDate = start, EndDate = end };
}
