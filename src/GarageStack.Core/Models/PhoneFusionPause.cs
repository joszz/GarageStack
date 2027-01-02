namespace GarageStack.Core.Models;

/// <summary>
/// Phone GPS standing still because Dawarich does not work, as the Worker says in its heartbeat:
/// trips wait, unchanged, until it does. <paramref name="Reason"/> is a
/// <see cref="Interfaces.DawarichException.Reason"/>, which the app has a text for.
/// </summary>
public sealed record PhoneFusionPause(string Reason, DateTime Since);
