namespace ReFrog.Server.Features.Info;

/// <summary>The published facts of one event, as INF reads them.</summary>
public sealed record EventInfo(
    int EventYear,
    DateOnly StartDate,
    DateOnly EndDate,
    string DailyOperatingHoursDescription,
    string CampusOverview,
    string? OverallInfographicUrl);

/// <summary>A location's public facts, as INF reads them; <c>Hours</c> are ordered by weekday, then opening time.</summary>
public sealed record LocationInfo(
    Guid Id,
    string Name,
    string Address,
    string Status,
    double? Latitude,
    double? Longitude,
    string? MapPinUrl,
    string? InfographicUrl,
    string? PodNotes,
    IReadOnlyList<OperatingHours> Hours);

/// <summary>INF's read access to event data (architecture §8.2.8: business code depends on the store interface).</summary>
public interface IEventInfoStore
{
    /// <summary>The event whose status is ACTIVE, or null when there is none.</summary>
    Task<EventInfo?> FindActiveEventAsync(CancellationToken cancellationToken);

    /// <summary>Every location of the ACTIVE event, whatever its status, ordered by name; empty when there is none.</summary>
    Task<IReadOnlyList<LocationInfo>> ListActiveEventLocationsAsync(CancellationToken cancellationToken);

    /// <summary>The location with this id when it belongs to the ACTIVE event, whatever its status; otherwise null.</summary>
    Task<LocationInfo?> FindActiveEventLocationAsync(Guid locationId, CancellationToken cancellationToken);
}
