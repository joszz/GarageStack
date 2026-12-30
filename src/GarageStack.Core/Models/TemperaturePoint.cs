namespace GarageStack.Core.Models;

/// <summary>
/// The temperatures over one stretch of a <see cref="Helpers.TemperatureCurve"/>, in degrees Celsius:
/// the mean of what the car reported in the half hour from <c>At</c>, inside and outside. Null when it
/// reported none, as while it sleeps, and outside also when it only sent a 0 it had not measured.
/// </summary>
public sealed record TemperaturePoint(DateTime At, double? InteriorTemperature, double? ExteriorTemperature);

/// <summary>One reading a <see cref="Helpers.TemperatureCurve"/> is made of, as the car sent it.</summary>
public sealed record TemperatureReading(
    DateTime RecordedAt, double? InteriorTemperature, double? ExteriorTemperature, bool? EngineRunning);
