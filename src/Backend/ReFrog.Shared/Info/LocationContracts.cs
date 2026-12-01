using System.Text.Json.Serialization;

namespace ReFrog.Contracts.Info;

/// <summary>
/// One weekday's opening period at a location, in America/Chicago local time (<c>BR-event-schedule</c>,
/// architecture §8.2.2). The day is sent by name, for example <c>"Monday"</c>.
/// </summary>
public sealed record LocationOpeningHours(
    [property: JsonConverter(typeof(JsonStringEnumConverter<DayOfWeek>))] DayOfWeek DayOfWeek,
    TimeOnly OpenTime,
    TimeOnly CloseTime);

/// <summary>
/// One donation location in <c>GET /api/v1/info/locations</c> (UC-INF-view-locations steps 2–3). <c>MapUrl</c> is
/// null when the site has neither coordinates nor an https map pin (extension 3a).
/// </summary>
public sealed record LocationSummary(
    Guid LocationId,
    string Name,
    string Address,
    IReadOnlyList<LocationOpeningHours> OperatingSchedule,
    string? MapUrl,
    string? InfographicUrl);

/// <summary>
/// Response of <c>GET /api/v1/info/locations</c>: the active event's listed locations, ordered by name. An empty list
/// is extension 2a (assignments are being finalized), not an error.
/// </summary>
public sealed record LocationsResponse(IReadOnlyList<LocationSummary> Locations);

/// <summary>Response of <c>GET /api/v1/info/locations/{locationId}</c> (UC-INF-view-locations step 4).</summary>
public sealed record LocationDetail(
    Guid LocationId,
    string Name,
    string Address,
    IReadOnlyList<LocationOpeningHours> OperatingSchedule,
    string? MapUrl,
    string? InfographicUrl,
    string? PodNotes);
