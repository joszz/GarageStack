using GarageStack.Core.Models;

namespace GarageStack.Core.Helpers;

/// <summary>
/// Who drove a trip, from the phones that travelled in it: the rule both trip repositories label
/// trips by, so a demo trip is labelled as a real one.
/// </summary>
public static class TripDrivers
{
    /// <summary>The drivers one of whose phones travelled in the trip, by id.</summary>
    public static IReadOnlyList<int> OnBoard(IEnumerable<string> phones, IReadOnlyList<VehicleDriver> drivers)
    {
        var set = phones.ToHashSet(StringComparer.Ordinal);
        return [.. drivers.Where(d => d.TrackerIds.Any(set.Contains)).Select(d => d.Id).Order()];
    }

    /// <summary>The driver when exactly one was on board; with none or several, nobody.</summary>
    public static int? Automatic(IReadOnlyList<int> onBoard) => onBoard.Count == 1 ? onBoard[0] : null;

    /// <summary>
    /// The trip's label after the phones it found (<paramref name="phones"/>) or the drivers changed.
    /// A driver someone chose stays while they exist; one who was removed hands back to the phones.
    /// </summary>
    public static TripDriverLabel Relabel(TripDriverLabel current, IReadOnlyList<string> phones, IReadOnlyList<VehicleDriver> drivers)
    {
        var onBoard = OnBoard(phones, drivers);
        var manual = current.IsManual && current.DriverId is { } id && drivers.Any(d => d.Id == id);
        return new(manual ? current.DriverId : Automatic(onBoard), manual, onBoard, phones);
    }

    /// <inheritdoc cref="Relabel(TripDriverLabel, IReadOnlyList{string}, IReadOnlyList{VehicleDriver})"/>
    public static TripDriverLabel Relabel(TripDriverLabel current, IReadOnlyList<VehicleDriver> drivers) =>
        Relabel(current, current.Phones, drivers);

    /// <summary>Whether two labels say the same: the same driver, chosen or not, and the same drivers on board.</summary>
    public static bool Same(TripDriverLabel a, TripDriverLabel b) =>
        a.DriverId == b.DriverId && a.IsManual == b.IsManual && a.OnBoard.SequenceEqual(b.OnBoard);

    /// <summary>Someone chose who drove; null hands the choice back to the phones.</summary>
    public static TripDriverLabel Choose(TripDriverLabel current, int? driverId) =>
        driverId is null
            ? current with { DriverId = Automatic(current.OnBoard), IsManual = false }
            : current with { DriverId = driverId, IsManual = true };

    /// <summary>
    /// Two trips joined into one: the phones and drivers of both, and the driver someone chose for
    /// the first, else for the second, else whoever the phones of both say.
    /// </summary>
    public static TripDriverLabel Join(TripDriverLabel first, TripDriverLabel second)
    {
        IReadOnlyList<int> onBoard = [.. first.OnBoard.Union(second.OnBoard).Order()];
        IReadOnlyList<string> phones = [.. first.Phones.Union(second.Phones, StringComparer.Ordinal)];
        return first.IsManual ? new(first.DriverId, true, onBoard, phones)
            : second.IsManual ? new(second.DriverId, true, onBoard, phones)
            : new(Automatic(onBoard), false, onBoard, phones);
    }
}
