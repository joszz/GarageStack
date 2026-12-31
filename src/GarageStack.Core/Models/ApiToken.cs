namespace GarageStack.Core.Models;

/// <summary>
/// An API token: a script, a dashboard or a watch reads GarageStack's data with it, as the account
/// that made it, without signing in, and sends commands when it was made for that
/// (<see cref="ApiTokenScope.Commands"/>). Only its hash is kept; the token itself is shown once.
/// </summary>
public class ApiToken
{
    public int Id { get; set; }

    /// <summary>The account the token reads as (a SHA-256 hash, see the API's SessionPrincipal).</summary>
    public string AccountKey { get; set; } = string.Empty;

    /// <summary>What the person who made it called it, to know which one to revoke.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>SHA-256 of the token, in hex: what a presented token is looked up by.</summary>
    public string TokenHash { get; set; } = string.Empty;

    /// <summary>The token's first characters, so a list can tell tokens apart without showing them.</summary>
    public string Prefix { get; set; } = string.Empty;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    /// <summary>When it was last used, to the minute: a token nobody uses any more can go.</summary>
    public DateTime? LastUsedAt { get; set; }

    /// <summary>
    /// When it stops working, or null for one that works until it is revoked. A token that sends
    /// commands always has one.
    /// </summary>
    public DateTime? ExpiresAt { get; set; }

    /// <summary>What the token opens. Every token made before scopes existed reads.</summary>
    public ApiTokenScope Scope { get; set; } = ApiTokenScope.Read;
}

/// <summary>What a token opens.</summary>
public enum ApiTokenScope
{
    /// <summary>Reads the API with "Authorization: Bearer", as the account that made it.</summary>
    Read = 0,

    /// <summary>
    /// Opens the calendar feed and nothing else. Calendar apps cannot send a header, so this token
    /// travels in the feed's address, which they keep and sync to their own servers: a leaked
    /// address must not read the rest of the car's data.
    /// </summary>
    Calendar = 1,

    /// <summary>
    /// Reads as <see cref="Read"/> does, and sends commands to the car, but none that opens it
    /// (<see cref="Helpers.VehicleCommands.OpensCar"/>).
    /// </summary>
    Commands = 2,
}

public static class ApiTokenLimits
{
    public const int NameMaxLength = 100;

    /// <summary>Enough for every script and gadget a person has; a bound so an account cannot add rows without end.</summary>
    public const int MaxPerAccount = 20;

    /// <summary>The longest a token may be made for, and so the longest one that sends commands lives.</summary>
    public const int MaxLifetimeDays = 365;

    /// <summary>"gs_" and six characters of the token.</summary>
    public const int PrefixLength = 9;

    /// <summary>A SHA-256 hash in hex.</summary>
    public const int HashLength = 64;
}
