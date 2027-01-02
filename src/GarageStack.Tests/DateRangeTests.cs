using GarageStack.Api.Endpoints;

namespace GarageStack.Tests;

public class DateRangeTests
{
    private static readonly TimeSpan Week = TimeSpan.FromDays(7);
    private static readonly TimeSpan Year = TimeSpan.FromDays(366);

    [Fact]
    public void AMissingStart_IsTheDefaultSpanBeforeTheEnd()
    {
        var to = new DateTimeOffset(2026, 10, 16, 12, 0, 0, TimeSpan.Zero);

        Assert.Null(DateRange.TryResolve(null, to, Week, Year, DateTime.UtcNow, out var start, out var end));

        Assert.Equal(to.UtcDateTime, end);
        Assert.Equal(to.UtcDateTime - Week, start);
    }

    [Fact]
    public void ARangeLongerThanAllowed_IsCutFromTheStart()
    {
        var from = new DateTimeOffset(2020, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var to = new DateTimeOffset(2026, 10, 16, 0, 0, 0, TimeSpan.Zero);

        Assert.Null(DateRange.TryResolve(from, to, Week, Year, DateTime.UtcNow, out var start, out var end));

        Assert.Equal(to.UtcDateTime, end);
        Assert.Equal(to.UtcDateTime - Year, start);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void AStartThatIsNotBeforeTheEnd_IsRefused(int hoursAfterEnd)
    {
        var to = new DateTimeOffset(2026, 10, 16, 0, 0, 0, TimeSpan.Zero);

        Assert.NotNull(DateRange.TryResolve(to.AddHours(-hoursAfterEnd), to, Week, Year, DateTime.UtcNow, out _, out _));
    }

    // The calendar's ends threw where a period was counted back from them, or a step added to them.
    [Theory]
    [InlineData(null, "0001-01-01")]
    [InlineData("0001-01-01", null)]
    [InlineData(null, "9999-12-31")]
    public void ABoundAtTheEndsOfTheCalendar_IsRefused(string? from, string? to)
    {
        static DateTimeOffset? At(string? day) => day is null ? null : new(DateTime.SpecifyKind(DateTime.Parse(day), DateTimeKind.Utc));

        Assert.NotNull(DateRange.TryResolve(At(from), At(to), Week, Year, DateTime.UtcNow, out _, out _));
    }

    [Fact]
    public void ADayAtTheStartOfTheCalendar_IsRefused()
    {
        Assert.Equal("range.outsideCalendar", DateRange.TryResolveDays(null, DateOnly.MinValue, Today, 30, 92, out _, out _)?.Code);
        Assert.Equal("range.outsideCalendar", DateRange.TryResolveDays(DateOnly.MinValue, null, Today, 30, 92, out _, out _)?.Code);
    }

    private static readonly DateOnly Today = new(2026, 12, 10);

    [Fact]
    public void Days_DefaultToTheLastDaysUpToToday()
    {
        Assert.Null(DateRange.TryResolveDays(null, null, Today, 30, 92, out var first, out var last));

        Assert.Equal(Today, last);
        Assert.Equal(Today.AddDays(-29), first);
    }

    [Fact]
    public void Days_NeverGoPastToday_AndAreCutToTheirLastDays()
    {
        Assert.Null(DateRange.TryResolveDays(new DateOnly(2020, 1, 1), Today.AddDays(5), Today, 30, 92, out var first, out var last));

        Assert.Equal(Today, last);
        Assert.Equal(Today.AddDays(-91), first);
    }

    [Fact]
    public void Days_WhoseFirstIsAfterTheLast_AreRefused()
    {
        Assert.Equal("range.inverted",
            DateRange.TryResolveDays(Today, Today.AddDays(-1), Today, 30, 92, out _, out _)?.Code);
    }

    [Fact]
    public void AZone_IsFoundByItsIanaName_ElseTheFallback()
    {
        Assert.True(DateRange.TryFindZone("Europe/Amsterdam", TimeZoneInfo.Utc, out var amsterdam));
        Assert.True(DateRange.TryFindZone(" ", TimeZoneInfo.Utc, out var fallback));

        Assert.Equal("Europe/Amsterdam", amsterdam.Id);
        Assert.Same(TimeZoneInfo.Utc, fallback);
        Assert.False(DateRange.TryFindZone("Mars/Olympus", TimeZoneInfo.Utc, out _));
    }
}
