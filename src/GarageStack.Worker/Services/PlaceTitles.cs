using GarageStack.Core.Models;
using Microsoft.Extensions.Localization;

namespace GarageStack.Worker.Services;

/// <summary>How a notification about a saved place names it in its title.</summary>
internal static class PlaceTitles
{
    /// <summary>
    /// A place the user named is told by its name (<paramref name="namedKey"/>, with the name for
    /// {0}); otherwise by its kind, in the language's own words.
    /// </summary>
    public static string For(
        CommutePlace place, IStringLocalizer<NotificationStrings> strings, string homeKey, string workKey, string namedKey) =>
        place.Label is { } label
            ? strings[namedKey, label]
            : strings[place.Kind == CommutePlaceKind.Home ? homeKey : workKey];
}
