namespace GarageStack.Core.Models;

/// <summary>
/// A link that shows one drive of a car live to anyone who has it, such as someone waiting for the
/// driver to arrive. It shows nothing before the drive starts and ends with it: once the car parks
/// again after the link was made (<see cref="Helpers.LiveTrip"/>), or at
/// <see cref="ExpiresAt"/>, or when someone stops it. Only the token's hash is kept.
/// </summary>
public class LiveTripLink
{
    /// <summary>The longest a link can stay open, in hours, whether or not the drive ends.</summary>
    public const int MaxHours = 12;

    /// <summary>How long a link is kept once it expired, so its page can still say the drive ended.</summary>
    public static readonly TimeSpan KeptFor = TimeSpan.FromDays(1);

    /// <summary>How many open links a car can have at once.</summary>
    public const int MaxOpenPerVehicle = 5;

    public int Id { get; set; }
    public int VehicleId { get; set; }
    public Vehicle Vehicle { get; set; } = null!;

    /// <summary>The SHA-256 of the token, in lower-case hex: the token itself is never stored.</summary>
    public string TokenHash { get; set; } = string.Empty;

    public DateTime CreatedAt { get; set; }

    /// <summary>When the link stops showing anything, even if the drive has not ended.</summary>
    public DateTime ExpiresAt { get; set; }

    /// <summary>When someone stopped it by hand; null while nobody did.</summary>
    public DateTime? StoppedAt { get; set; }
}
