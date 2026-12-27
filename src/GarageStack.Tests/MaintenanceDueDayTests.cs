using GarageStack.Api.Endpoints;
using GarageStack.Core.Models;
using GarageStack.Data;
using GarageStack.Data.Repositories;
using Microsoft.EntityFrameworkCore;

namespace GarageStack.Tests;

/// <summary>
/// A maintenance item is due on a day of the driver's calendar: the one on the server's clock (TZ),
/// which has moved on, or not yet, while it is another day in UTC.
/// </summary>
public class MaintenanceDueDayTests
{
    private static readonly MaintenanceItem Item = new()
    {
        Id = 1,
        VehicleId = 1,
        Name = "Service",
        IntervalMonths = 12,
        LastServiceDate = new DateTime(2025, 12, 25, 0, 0, 0, DateTimeKind.Utc),
    };

    [Theory]
    // Half past midnight on the 25th in Amsterdam: due today.
    [InlineData("Europe/Amsterdam", 24, 23, 0, "overdue")]
    // Nine in the evening of the 24th in Sao Paulo: due tomorrow.
    [InlineData("America/Sao_Paulo", 25, 0, 1, "dueSoon")]
    public async Task DaysRemaining_CountFromTheServersDay(string zone, int dayUtc, int hourUtc, int daysRemaining, string status)
    {
        await using var db = new AppDbContext(
            new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var clock = new FixedTimeProvider(new DateTimeOffset(2026, 12, dayUtc, hourUtc, 30, 0, TimeSpan.Zero))
        {
            Zone = TimeZoneInfo.FindSystemTimeZoneById(zone),
        };

        var use = await CarUse.ReadAsync(new TelemetryRepository(db, time: clock), 1, clock, TestContext.Current.CancellationToken);
        var dto = MaintenanceEndpoints.ToDto(Item, use);

        Assert.Equal((daysRemaining, status), (dto.DaysRemaining, dto.DueStatus));
    }
}
