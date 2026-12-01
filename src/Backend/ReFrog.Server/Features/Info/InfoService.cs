using ReFrog.Contracts.Info;
using ReFrog.Server.Features.Info.Persistence;

namespace ReFrog.Server.Features.Info;

/// <summary>Assembles the public event overview and location listings for UC-INF-view-event-info and UC-INF-view-locations.</summary>
public sealed class InfoService(IEventInfoStore events)
{
    private static readonly EventInfoResponse OffSeason = new(EventInfoStatus.OffSeason, null, null, null, null);

    public async Task<EventInfoResponse> GetEventInfoAsync(CancellationToken cancellationToken)
    {
        var active = await events.FindActiveEventAsync(cancellationToken);
        if (active is null)
        {
            return OffSeason;
        }

        return new EventInfoResponse(
            EventInfoStatus.Active,
            active.EventYear,
            new EventScheduleWindow(active.StartDate, active.EndDate, active.DailyOperatingHoursDescription),
            active.CampusOverview,
            active.OverallInfographicUrl);
    }

    /// <summary>
    /// Steps 2–3: the ACTIVE event's listed locations. No active event, or none listed, is an empty list (2a). Only an
    /// ACTIVE event is public, as for the event overview, while <c>OI-28</c> is open.
    /// </summary>
    public async Task<LocationsResponse> GetLocationsAsync(CancellationToken cancellationToken)
    {
        var locations = await events.ListActiveEventLocationsAsync(cancellationToken);
        return new LocationsResponse(locations.Where(IsListed).Select(ToSummary).ToList());
    }

    /// <summary>Step 4: one listed location of the ACTIVE event, or null when there is none with that id.</summary>
    public async Task<LocationDetail?> GetLocationAsync(Guid locationId, CancellationToken cancellationToken)
    {
        var location = await events.FindActiveEventLocationAsync(locationId, cancellationToken);
        return location is not null && IsListed(location)
            ? new LocationDetail(location.Id, location.Name, location.Address, Schedule(location), MapUrl(location),
                location.InfographicUrl, location.PodNotes)
            : null;
    }

    // A CLOSED location is not active, so it is not listed; OPEN and FULL are listed alike until OI-32 says what
    // FULL means to the public (owner decision, issue #163).
    private static bool IsListed(LocationInfo location) => location.Status != DonationLocationStatus.Closed;

    private static LocationSummary ToSummary(LocationInfo location) => new(
        location.Id, location.Name, location.Address, Schedule(location), MapUrl(location), location.InfographicUrl);

    private static List<LocationOpeningHours> Schedule(LocationInfo location) =>
        location.Hours.Select(h => new LocationOpeningHours(h.Day, h.Opens, h.Closes)).ToList();

    private static string? MapUrl(LocationInfo location) =>
        MapLinkBuilder.Build(location.Latitude, location.Longitude, location.MapPinUrl);
}
