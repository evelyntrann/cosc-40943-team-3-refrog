using System.Globalization;

namespace ReFrog.Server.Features.Info;

/// <summary>
/// The link a location's map button opens (UC-INF-view-locations extension 3a; INF.md key decision "External map
/// application deep links"). Coordinates give the universal link the use case names; without them, an organizer's
/// stored https map pin is used; with neither there is no link and the page shows no map button (owner decision,
/// issue #163).
/// </summary>
public static class MapLinkBuilder
{
    public static string? Build(double? latitude, double? longitude, string? mapPinUrl)
    {
        if (latitude is { } lat && longitude is { } lng && IsCoordinate(lat, 90) && IsCoordinate(lng, 180))
        {
            // Invariant culture: a decimal comma would break the query.
            return string.Create(CultureInfo.InvariantCulture, $"https://maps.google.com/?q={lat},{lng}");
        }

        return Uri.TryCreate(mapPinUrl, UriKind.Absolute, out var pin) && pin.Scheme == Uri.UriSchemeHttps
            ? pin.AbsoluteUri
            : null;
    }

    private static bool IsCoordinate(double value, double limit) => double.IsFinite(value) && Math.Abs(value) <= limit;
}
