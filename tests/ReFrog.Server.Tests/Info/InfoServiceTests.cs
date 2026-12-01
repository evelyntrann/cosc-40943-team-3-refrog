using ReFrog.Contracts.Info;
using ReFrog.Server.Features.Info;
using ReFrog.Server.Features.Info.Persistence;

namespace ReFrog.Server.Tests.Info;

// UC-INF-view-event-info (docs/design/INF.md test rows "main" and "2a") and UC-INF-view-locations (rows "main",
// "2a (no locations)" and the step-4 detail rules). Location values are sample data, not real sites.
[TestClass]
public sealed class InfoServiceTests
{
    [TestMethod]
    public async Task NoActiveEventReturnsOffSeasonWithoutEventFields()
    {
        var service = new InfoService(new FixedStore(null));

        var info = await service.GetEventInfoAsync(CancellationToken.None);

        Assert.AreEqual(EventInfoStatus.OffSeason, info.Status);
        Assert.IsNull(info.EventYear);
        Assert.IsNull(info.ScheduleWindow);
        Assert.IsNull(info.CampusOverview);
        Assert.IsNull(info.OverallInfographicUrl);
    }

    [TestMethod]
    public async Task ActiveEventReturnsItsDatesHoursAndOverview()
    {
        var stored = new EventInfo(2027, new DateOnly(2027, 5, 3), new DateOnly(2027, 5, 8),
            "Sample hours text", "Sample overview text", null);
        var service = new InfoService(new FixedStore(stored));

        var info = await service.GetEventInfoAsync(CancellationToken.None);

        Assert.AreEqual(EventInfoStatus.Active, info.Status);
        Assert.AreEqual(2027, info.EventYear);
        Assert.AreEqual(new EventScheduleWindow(stored.StartDate, stored.EndDate, "Sample hours text"), info.ScheduleWindow);
        Assert.AreEqual("Sample overview text", info.CampusOverview);
        Assert.IsNull(info.OverallInfographicUrl);
    }

    [TestMethod]
    public async Task NoActiveEventLocationsReturnsAnEmptyList()
    {
        var service = new InfoService(new FixedStore(null));

        var response = await service.GetLocationsAsync(CancellationToken.None);

        Assert.IsEmpty(response.Locations, "2a is an empty list, not an error");
    }

    [TestMethod]
    public async Task OnlyClosedLocationsReturnAnEmptyList()
    {
        var service = new InfoService(new FixedStore(null, [Location("Sample Closed Site", DonationLocationStatus.Closed)]));

        var response = await service.GetLocationsAsync(CancellationToken.None);

        Assert.IsEmpty(response.Locations);
    }

    [TestMethod]
    public async Task OpenAndFullLocationsAreListedInStoreOrderAndClosedOnesAreNot()
    {
        var service = new InfoService(new FixedStore(null,
        [
            Location("Sample Site A", DonationLocationStatus.Open),
            Location("Sample Site B", DonationLocationStatus.Closed),
            Location("Sample Site C", DonationLocationStatus.Full),
        ]));

        var response = await service.GetLocationsAsync(CancellationToken.None);

        Assert.AreEqual("Sample Site A, Sample Site C", string.Join(", ", response.Locations.Select(x => x.Name)));
    }

    [TestMethod]
    public async Task ListedLocationCarriesItsAddressHoursInfographicAndMapLink()
    {
        var stored = Location("Sample Site A", DonationLocationStatus.Open) with
        {
            Latitude = 32.7096,
            Longitude = -97.3628,
            InfographicUrl = "https://example.org/sample-site-a.png",
        };
        var service = new InfoService(new FixedStore(null, [stored]));

        var listed = (await service.GetLocationsAsync(CancellationToken.None)).Locations.Single();

        Assert.AreEqual(stored.Id, listed.LocationId);
        Assert.AreEqual("Sample address A", listed.Address);
        CollectionAssert.AreEqual(new[]
        {
            new LocationOpeningHours(DayOfWeek.Monday, new TimeOnly(14, 0), new TimeOnly(18, 0)),
            new LocationOpeningHours(DayOfWeek.Tuesday, new TimeOnly(14, 0), new TimeOnly(18, 0)),
        }, listed.OperatingSchedule.ToArray());
        Assert.AreEqual("https://maps.google.com/?q=32.7096,-97.3628", listed.MapUrl);
        Assert.AreEqual("https://example.org/sample-site-a.png", listed.InfographicUrl);
    }

    [TestMethod]
    public async Task DetailOfAListedLocationIncludesItsPodNotes()
    {
        var stored = Location("Sample Site A", DonationLocationStatus.Full) with { PodNotes = "Sample pod notes" };
        var service = new InfoService(new FixedStore(null, [stored]));

        var detail = await service.GetLocationAsync(stored.Id, CancellationToken.None);

        Assert.AreEqual("Sample Site A", detail?.Name);
        Assert.AreEqual("Sample pod notes", detail?.PodNotes);
        Assert.HasCount(2, detail!.OperatingSchedule);
        Assert.IsNull(detail.MapUrl, "no coordinates and no map pin means no map link");
    }

    [TestMethod]
    public async Task DetailOfAClosedOrUnknownLocationIsNotFound()
    {
        var closed = Location("Sample Closed Site", DonationLocationStatus.Closed);
        var service = new InfoService(new FixedStore(null, [closed]));

        Assert.IsNull(await service.GetLocationAsync(closed.Id, CancellationToken.None));
        Assert.IsNull(await service.GetLocationAsync(Guid.NewGuid(), CancellationToken.None));
    }

    private static LocationInfo Location(string name, string status) => new(
        Guid.NewGuid(),
        name,
        $"Sample address {name[^1]}",
        status,
        null,
        null,
        null,
        null,
        null,
        [
            new OperatingHours(DayOfWeek.Monday, new TimeOnly(14, 0), new TimeOnly(18, 0)),
            new OperatingHours(DayOfWeek.Tuesday, new TimeOnly(14, 0), new TimeOnly(18, 0)),
        ]);

    private sealed class FixedStore(EventInfo? active, IReadOnlyList<LocationInfo>? locations = null) : IEventInfoStore
    {
        private readonly IReadOnlyList<LocationInfo> locations = locations ?? [];

        public Task<EventInfo?> FindActiveEventAsync(CancellationToken cancellationToken) => Task.FromResult(active);

        public Task<IReadOnlyList<LocationInfo>> ListActiveEventLocationsAsync(CancellationToken cancellationToken) =>
            Task.FromResult(locations);

        public Task<LocationInfo?> FindActiveEventLocationAsync(Guid locationId, CancellationToken cancellationToken) =>
            Task.FromResult(locations.SingleOrDefault(x => x.Id == locationId));
    }
}
