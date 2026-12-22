using GarageStack.Core.Models;

namespace GarageStack.Core.Interfaces;

/// <summary>When the car drove away from a place: what its usual departures are learned from.</summary>
public interface IDepartureSource
{
    /// <summary>
    /// The start (UTC) of every trip that left from within <paramref name="place"/> between
    /// <paramref name="fromUtc"/> and <paramref name="toUtc"/>, hidden trips left out.
    /// </summary>
    Task<IReadOnlyList<DateTime>> DeparturesAsync(
        CommutePlace place, DateTime fromUtc, DateTime toUtc, CancellationToken ct = default);
}
