namespace GarageStack.Api.Endpoints;

/// <summary>
/// For times read from the database. PostgreSQL hands them back as UTC, the in-memory demo database
/// without a kind; either way they are UTC and must serialize with their Z.
/// </summary>
internal static class UtcTimeExtensions
{
    public static DateTime AsUtc(this DateTime value) => DateTime.SpecifyKind(value, DateTimeKind.Utc);

    public static DateTime? AsUtc(this DateTime? value) => value is { } v ? v.AsUtc() : null;
}
