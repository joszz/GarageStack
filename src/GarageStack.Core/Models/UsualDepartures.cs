namespace GarageStack.Core.Models;

/// <summary>
/// When the car usually leaves a place, per weekday, as a time on the clock in the place's time
/// zone. A weekday without a time has no routine to go by (<see cref="Helpers.DeparturePattern"/>).
/// </summary>
public sealed record UsualDepartures(IReadOnlyDictionary<DayOfWeek, TimeOnly> Times)
{
    public static readonly UsualDepartures None = new(new Dictionary<DayOfWeek, TimeOnly>());

    /// <summary>The usual time on <paramref name="day"/>, or null when that day has none.</summary>
    public TimeOnly? On(DayOfWeek day) => Times.TryGetValue(day, out var time) ? time : null;
}

/// <summary>The car's next usual departure from <paramref name="Place"/>, the saved place it is parked at.</summary>
public sealed record NextDeparture(CommutePlace Place, DateTime DepartureUtc);
