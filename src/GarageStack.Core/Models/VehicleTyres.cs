namespace GarageStack.Core.Models;

/// <summary>The kind of tyres on a car: what the tyre season reminder goes by.</summary>
public enum TyreSet
{
    Summer,
    Winter,
    // Fitted the year round, so no season asks for a swap.
    AllSeason,
}

/// <summary>
/// The tyres on one car, as the user told GarageStack: in its settings, or with the reminder's
/// <see cref="NotificationActions.TyresFitted"/> button. With a maintenance item named, a swap
/// told through the button is logged under it at the car's odometer.
/// </summary>
public class VehicleTyres
{
    public int VehicleId { get; set; }
    public Vehicle Vehicle { get; set; } = null!;

    /// <summary>What is on the car now; null when nobody said.</summary>
    public TyreSet? Fitted { get; set; }

    /// <summary>When the button said the set was fitted, for the settings to show.</summary>
    public DateTime? FittedAt { get; set; }

    /// <summary>The car's maintenance item a swap is logged under, such as "Tyre change"; null logs nothing.</summary>
    public int? LogItemId { get; set; }
    public MaintenanceItem? LogItem { get; set; }

    /// <summary>What the API and the export call <paramref name="set"/>: summer, winter, all-season, or null when unknown.</summary>
    public static string? NameOf(TyreSet? set) => set switch
    {
        TyreSet.Summer => "summer",
        TyreSet.Winter => "winter",
        TyreSet.AllSeason => "all-season",
        _ => null,
    };
}
