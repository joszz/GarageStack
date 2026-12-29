namespace GarageStack.Core.Helpers;

/// <summary>
/// Whether the sun is up at a place and time, from the date and the position alone: no time zone,
/// no lookup. Good to a couple of minutes, which is all telling a night drive from a day one takes.
/// </summary>
public static class Daylight
{
    // The sun's upper edge on the horizon, bent up by the air: the moment a calendar calls sunset.
    private const double SunsetElevationDegrees = -0.833;

    public static bool IsDark(double latitude, double longitude, DateTime utc)
    {
        const double Radians = Math.PI / 180;
        // Days since noon on 1 January 2000, as the almanac formulas count them.
        var days = (utc - new DateTime(2000, 1, 1, 12, 0, 0, DateTimeKind.Utc)).TotalDays;
        var meanLongitude = 280.460 + 0.9856474 * days;
        var anomaly = (357.528 + 0.9856003 * days) * Radians;
        var ecliptic = (meanLongitude + 1.915 * Math.Sin(anomaly) + 0.020 * Math.Sin(2 * anomaly)) * Radians;
        var tilt = 23.439 * Radians;

        var declination = Math.Asin(Math.Sin(tilt) * Math.Sin(ecliptic));
        var rightAscension = Math.Atan2(Math.Cos(tilt) * Math.Sin(ecliptic), Math.Cos(ecliptic));
        var siderealDegrees = 280.46061837 + 360.98564736629 * days + longitude;
        var hourAngle = siderealDegrees * Radians - rightAscension;

        var elevation = Math.Asin(
            Math.Sin(latitude * Radians) * Math.Sin(declination)
            + Math.Cos(latitude * Radians) * Math.Cos(declination) * Math.Cos(hourAngle));
        return elevation / Radians < SunsetElevationDegrees;
    }
}
