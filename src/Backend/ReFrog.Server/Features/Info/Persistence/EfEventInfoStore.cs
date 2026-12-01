using Microsoft.EntityFrameworkCore;

namespace ReFrog.Server.Features.Info.Persistence;

public sealed class EfEventInfoStore(InfoDbContext db) : IEventInfoStore
{
    public Task<EventInfo?> FindActiveEventAsync(CancellationToken cancellationToken) =>
        db.Events.AsNoTracking()
            .Where(x => x.Status == ReFrogEventStatus.Active)
            .Select(x => new EventInfo(x.EventYear, x.StartDate, x.EndDate, x.DailyOperatingHoursDescription,
                x.CampusOverview, x.OverallInfographicUrl))
            .SingleOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<LocationInfo>> ListActiveEventLocationsAsync(CancellationToken cancellationToken)
    {
        var locations = await ActiveEventLocations()
            .OrderBy(x => x.Name)
            .ToListAsync(cancellationToken);
        return locations.Select(ToInfo).ToList();
    }

    public async Task<LocationInfo?> FindActiveEventLocationAsync(Guid locationId, CancellationToken cancellationToken)
    {
        var location = await ActiveEventLocations()
            .SingleOrDefaultAsync(x => x.Id == locationId, cancellationToken);
        return location is null ? null : ToInfo(location);
    }

    private IQueryable<DonationLocation> ActiveEventLocations() =>
        db.Locations.AsNoTracking()
            .Include(x => x.Schedules)
            .Where(x => db.Events.Any(e => e.Id == x.EventId && e.Status == ReFrogEventStatus.Active));

    private static LocationInfo ToInfo(DonationLocation stored) => new(
        stored.Id,
        stored.Name,
        stored.Address,
        stored.Status,
        stored.Latitude,
        stored.Longitude,
        stored.MapPinUrl,
        stored.InfographicUrl,
        stored.PodNotes,
        stored.Schedules
            .Select(s => new OperatingHours(EfEventConfigStore.ParseDay(s.DayOfWeek), s.OpenTime, s.CloseTime))
            .OrderBy(h => h.Day).ThenBy(h => h.Opens)
            .ToList());
}
