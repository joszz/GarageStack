using GarageStack.Core.Helpers;
using GarageStack.Core.Interfaces;
using GarageStack.Core.Models;
using GarageStack.Data;
using GarageStack.Data.Repositories;
using GarageStack.Worker.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace GarageStack.Tests;

/// <summary>The driver's own reminders: when they are due (<see cref="ReminderRules"/>), ticking them off, and the Worker's notifications.</summary>
public sealed class ReminderTests : IDisposable
{
    private static readonly DateOnly Today = new(2026, 12, 24);

    // Nine in the morning in the Netherlands.
    private readonly FixedTimeProvider _clock = new(new DateTimeOffset(2026, 12, 24, 8, 0, 0, TimeSpan.Zero))
    {
        Zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Amsterdam"),
    };

    private readonly FakePushSender _push = new();
    private readonly ServiceProvider _services;
    private readonly AppDbContext _db;
    private readonly ReminderRepository _repo;

    public ReminderTests()
    {
        var name = Guid.NewGuid().ToString();
        _services = new ServiceCollection()
            .AddDbContext<AppDbContext>(o => o.UseInMemoryDatabase(name))
            .AddScoped<IReminderRepository, ReminderRepository>()
            .AddScoped<INotificationRepository, NotificationRepository>()
            .AddScoped<IVehicleRepository, VehicleRepository>()
            .BuildServiceProvider();
        _db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(name).Options);
        _db.Vehicles.AddRange(
            new Vehicle { Id = 1, Vin = "FAKEVN00000000001" },
            new Vehicle { Id = 2, Vin = "FAKEVN00000000002" });
        _db.SaveChanges();
        _repo = new ReminderRepository(_db);
    }

    public void Dispose()
    {
        _db.Dispose();
        _services.Dispose();
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private Task<Reminder> AddAsync(DateOnly dueOn, int? repeatMonths = null, string? notes = null) =>
        _repo.AddAsync(new Reminder { VehicleId = 1, Name = "Insurance", Notes = notes, DueOn = dueOn, RepeatMonths = repeatMonths }, Ct);

    private ReminderService Service() => new(
        NullLogger<ReminderService>.Instance, _services.GetRequiredService<IServiceScopeFactory>(),
        _push, WorkerLocalizer.Notifications(), _clock);

    [Theory]
    [InlineData(8, ReminderStage.None)]
    [InlineData(7, ReminderStage.Ahead)]
    [InlineData(1, ReminderStage.Ahead)]
    [InlineData(0, ReminderStage.Due)]
    [InlineData(-30, ReminderStage.Due)]
    public void TheStage_FollowsTheDaysLeft(int daysLeft, ReminderStage stage) =>
        Assert.Equal(stage, ReminderRules.StageOf(Today.AddDays(daysLeft), Today));

    [Theory]
    [InlineData("2026-12-20", 12, "2027-12-20")]
    // Done a week early: still a year after the day it was for.
    [InlineData("2026-12-31", 12, "2027-12-31")]
    // Forgotten for years: the first day still to come.
    [InlineData("2023-03-01", 12, "2027-03-01")]
    [InlineData("2026-12-24", 1, "2027-01-24")]
    [InlineData("2026-08-31", 6, "2027-02-28")]
    public void TheNextDay_KeepsToItsOwnRhythm(string dueOn, int months, string next) =>
        Assert.Equal(DateOnly.Parse(next, System.Globalization.CultureInfo.InvariantCulture),
            ReminderRules.Next(DateOnly.Parse(dueOn, System.Globalization.CultureInfo.InvariantCulture), months, Today));

    [Fact]
    public async Task Done_MovesARepeatingReminderOn_AndDeletesAnyOther()
    {
        var yearly = await AddAsync(Today, repeatMonths: 12);
        var once = await AddAsync(Today);

        var moved = await _repo.CompleteAsync(1, yearly.Id, Today, Ct);
        var gone = await _repo.CompleteAsync(1, once.Id, Today, Ct);

        Assert.Equal(Today.AddYears(1), moved!.Next!.DueOn);
        Assert.Null(gone!.Next);
        Assert.Equal([yearly.Id], (await _repo.ListAsync(1, Ct)).Select(r => r.Id));
    }

    [Fact]
    public async Task AnotherCarsReminder_IsNotFound()
    {
        var reminder = await AddAsync(Today);

        Assert.Null(await _repo.UpdateAsync(2, reminder.Id, r => r.Name = "Mine", Ct));
        Assert.Null(await _repo.CompleteAsync(2, reminder.Id, Today, Ct));
        Assert.False(await _repo.DeleteAsync(2, reminder.Id, Ct));
        Assert.True(await _repo.DeleteAsync(1, reminder.Id, Ct));
    }

    [Fact]
    public async Task AWeekAhead_AndOnTheDay_EachNotifiesOnce()
    {
        var reminder = await AddAsync(Today.AddDays(7), notes: "Compare prices");
        await AddAsync(Today.AddDays(8));
        var service = Service();

        await service.CheckAsync(Ct);
        await service.CheckAsync(Ct);

        var ahead = Assert.Single(_push.Sent);
        Assert.Equal($"reminder-ahead-{reminder.Id}-20261231", ahead.Category);
        Assert.Equal("Insurance", ahead.Title);
        Assert.Equal("On 31 December 2026, in 7 days.\nCompare prices", ahead.Body);

        _push.Sent.Clear();
        _clock.Advance(TimeSpan.FromDays(7));
        await service.CheckAsync(Ct);
        await service.CheckAsync(Ct);

        Assert.Equal($"reminder-due-{reminder.Id}-20261231", _push.Sent[0].Category);
        Assert.StartsWith("Today, 31 December 2026.", _push.Sent[0].Body);
        Assert.Single(_push.Sent, s => s.Category!.StartsWith("reminder-due-", StringComparison.Ordinal));
    }

    [Fact]
    public async Task OneNotDone_ComesBackEveryWeek_AlsoAfterARestart()
    {
        await AddAsync(Today);
        await Service().CheckAsync(Ct);
        var sent = Assert.Single(_push.Sent);
        // What the real sender keeps in the bell.
        _db.AppNotifications.Add(new AppNotification { VehicleId = 1, Category = sent.Category, CreatedAt = _clock.GetUtcNow().UtcDateTime });
        await _db.SaveChangesAsync(Ct);

        _clock.Advance(TimeSpan.FromDays(3));
        await Service().CheckAsync(Ct);
        Assert.Single(_push.Sent);

        _clock.Advance(TimeSpan.FromDays(5));
        await Service().CheckAsync(Ct);
        Assert.Equal(2, _push.Sent.Count);
        Assert.Equal("This was for 24 December 2026 and is not done yet.", _push.Sent[1].Body);
    }

    [Fact]
    public async Task AtNight_NothingGoesOut()
    {
        await AddAsync(Today.AddDays(1));
        // Half past one on the day itself, in the Netherlands.
        _clock.Advance(TimeSpan.FromHours(16.5));

        await Service().CheckAsync(Ct);
        Assert.Empty(_push.Sent);

        _clock.Advance(TimeSpan.FromHours(7));
        await Service().CheckAsync(Ct);
        Assert.Single(_push.Sent);
    }

    [Fact]
    public void ItsNotifications_AreSwitchedOffAsOneType()
    {
        Assert.Equal(NotificationCategories.Reminder, NotificationCategories.GroupOf(NotificationCategories.ReminderAhead(3, Today)));
        Assert.Equal(NotificationCategories.Reminder, NotificationCategories.GroupOf(NotificationCategories.ReminderDue(3, Today)));
        Assert.Contains(NotificationCategories.Reminder, NotificationCategories.Groups);
    }
}
