using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using ReFrog.Contracts.Api;
using ReFrog.Contracts.Info;
using ReFrog.Server.Features.Info;
using ReFrog.Server.Features.Info.Persistence;
using ReFrog.Server.Tests.Support;

namespace ReFrog.Server.Tests.Info;

// UC-INF-view-locations against SQL Server (docs/design/INF.md test rows "UC-INF-view-locations main", "2a (no
// locations)", "Location detail lookup", "Location detail 404", and "Unauthenticated access"), plus the shared
// 500 of architecture §8.2.1. Every name, address, coordinate, and link is sample data, not a real site.
[TestClass]
public sealed class LocationEndpointTests
{
    private const string ListRoute = "/api/v1/info/locations";
    private static readonly DateTimeOffset Now = new(2027, 3, 1, 15, 0, 0, TimeSpan.Zero);

    [TestMethod]
    public async Task AnonymousCallerGetsTheActiveEventsListedLocationsWithHoursAndMapLinks()
    {
        await using var host = await SqlTestHost.CreateAsync(Now);
        var active = Event(ReFrogEventStatus.Active, 2027);
        var past = Event(ReFrogEventStatus.Closed, 2026);
        var siteB = Location(active, "Sample Site B", DonationLocationStatus.Full);
        var siteA = Location(active, "Sample Site A", DonationLocationStatus.Open, "SATURDAY", "MONDAY");
        siteA.Latitude = 32.7096;
        siteA.Longitude = -97.3628;
        siteA.InfographicUrl = "https://example.org/sample-site-a.png";
        await SeedAsync(host, [past, active],
            siteB, siteA, Location(active, "Sample Closed Site", DonationLocationStatus.Closed),
            Location(past, "Sample Past Site", DonationLocationStatus.Open));
        using var client = host.CreateClient();

        using var response = await client.GetAsync(new Uri(ListRoute, UriKind.Relative));

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<ApiResponse<LocationsResponse>>();
        Assert.IsNull(body?.Error);
        var locations = body!.Data!.Locations;
        Assert.AreEqual("Sample Site A, Sample Site B", string.Join(", ", locations.Select(x => x.Name)),
            "only the active event's OPEN and FULL sites, by name");
        var listedA = locations[0];
        Assert.AreEqual(siteA.Id, listedA.LocationId);
        Assert.AreEqual("Sample address for Sample Site A", listedA.Address);
        Assert.AreEqual("Monday 14:00-18:00, Saturday 14:00-18:00", Describe(listedA.OperatingSchedule),
            "hours per weekday, in weekday order");
        Assert.AreEqual("https://maps.google.com/?q=32.7096,-97.3628", listedA.MapUrl);
        Assert.AreEqual("https://example.org/sample-site-a.png", listedA.InfographicUrl);
        Assert.IsNull(locations[1].MapUrl);
    }

    [TestMethod]
    public async Task ScheduleDaysAreSentByName()
    {
        await using var host = await SqlTestHost.CreateAsync(Now);
        var active = Event(ReFrogEventStatus.Active, 2027);
        await SeedAsync(host, [active], Location(active, "Sample Site A", DonationLocationStatus.Open));
        using var client = host.CreateClient();

        var json = await client.GetStringAsync(new Uri(ListRoute, UriKind.Relative));

        StringAssert.Contains(json, "\"dayOfWeek\":\"Monday\"");
        StringAssert.Contains(json, "\"openTime\":\"14:00:00\"");
    }

    [TestMethod]
    public async Task NoActiveEventReturnsAnEmptyList()
    {
        await using var host = await SqlTestHost.CreateAsync(Now);
        var planned = Event(ReFrogEventStatus.Planned, 2027);
        await SeedAsync(host, [planned], Location(planned, "Sample Planned Site", DonationLocationStatus.Open));
        using var client = host.CreateClient();

        using var response = await client.GetAsync(new Uri(ListRoute, UriKind.Relative));

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode, "2a is not an error");
        var body = await response.Content.ReadFromJsonAsync<ApiResponse<LocationsResponse>>();
        Assert.IsNull(body?.Error);
        Assert.IsEmpty(body!.Data!.Locations, "a planned event's sites are not public while OI-28 is open");
    }

    [TestMethod]
    public async Task DetailReturnsTheLocationsPodNotesAndInfographic()
    {
        await using var host = await SqlTestHost.CreateAsync(Now);
        var active = Event(ReFrogEventStatus.Active, 2027);
        var site = Location(active, "Sample Site A", DonationLocationStatus.Open);
        site.PodNotes = "Sample pod notes";
        site.InfographicUrl = "https://example.org/sample-site-a.png";
        site.MapPinUrl = "https://maps.example.org/pins/sample-site-a";
        await SeedAsync(host, [active], site);
        using var client = host.CreateClient();

        using var response = await client.GetAsync(new Uri($"{ListRoute}/{site.Id}", UriKind.Relative));

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        var detail = (await response.Content.ReadFromJsonAsync<ApiResponse<LocationDetail>>())!.Data!;
        Assert.AreEqual(site.Id, detail.LocationId);
        Assert.AreEqual("Sample Site A", detail.Name);
        Assert.AreEqual("Sample pod notes", detail.PodNotes);
        Assert.AreEqual("https://example.org/sample-site-a.png", detail.InfographicUrl);
        Assert.AreEqual("https://maps.example.org/pins/sample-site-a", detail.MapUrl, "no coordinates, so the https pin");
        Assert.AreEqual("Monday 14:00-18:00", Describe(detail.OperatingSchedule));
    }

    [TestMethod]
    public async Task DetailOfAnUnknownClosedOrPastLocationIsTheStandardNotFound()
    {
        await using var host = await SqlTestHost.CreateAsync(Now);
        var active = Event(ReFrogEventStatus.Active, 2027);
        var past = Event(ReFrogEventStatus.Closed, 2026);
        var closed = Location(active, "Sample Closed Site", DonationLocationStatus.Closed);
        var pastSite = Location(past, "Sample Past Site", DonationLocationStatus.Open);
        await SeedAsync(host, [past, active], closed, pastSite);
        using var client = host.CreateClient();

        foreach (var id in new[] { Guid.NewGuid(), closed.Id, pastSite.Id })
        {
            using var response = await client.GetAsync(new Uri($"{ListRoute}/{id}", UriKind.Relative));

            Assert.AreEqual(HttpStatusCode.NotFound, response.StatusCode);
            var body = await response.Content.ReadFromJsonAsync<ApiResponse<LocationDetail>>();
            Assert.IsNull(body?.Data);
            Assert.AreEqual("NOT_FOUND", body?.Error?.Code);
            Assert.AreEqual(ApiErrorCategory.Validation, body?.Error?.Category);
        }
    }

    [TestMethod]
    public async Task DetailWithAnIdThatIsNotAGuidIsTheStandardNotFound()
    {
        // No database needed: the route constraint refuses it before any store call.
        await using var factory = WithStore<EmptyStore>();
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost/") });

        using var response = await client.GetAsync(new Uri($"{ListRoute}/not-a-location", UriKind.Relative));

        Assert.AreEqual(HttpStatusCode.NotFound, response.StatusCode);
        Assert.AreEqual("NOT_FOUND", (await response.Content.ReadFromJsonAsync<ApiResponse<LocationDetail>>())?.Error?.Code);
    }

    [TestMethod]
    public async Task StoreFailureReturnsTheSharedUnexpectedError()
    {
        await using var factory = WithStore<FailingStore>();
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost/") });

        foreach (var route in new[] { ListRoute, $"{ListRoute}/{Guid.NewGuid()}" })
        {
            using var response = await client.GetAsync(new Uri(route, UriKind.Relative));

            Assert.AreEqual(HttpStatusCode.InternalServerError, response.StatusCode, route);
            var body = await response.Content.ReadFromJsonAsync<ApiResponse<object>>();
            Assert.AreEqual(ApiErrorCategory.Unexpected, body?.Error?.Category, route);
            Assert.AreEqual("UNEXPECTED_ERROR", body?.Error?.Code, route);
        }
    }

    [TestMethod]
    public async Task LocationsStayPublicWhenSignInIsRequiredByDefault()
    {
        // If the app ever requires sign-in by default, both location endpoints must still answer anonymous callers
        // (architecture §8.1; INF.md "Unauthenticated access"). No database needed.
        await using var factory = WithStore<EmptyStore>(services => services.AddAuthorizationBuilder().SetFallbackPolicy(
            new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build()));
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost/"),
            AllowAutoRedirect = false,
        });

        using var protectedRoute = await client.GetAsync(new Uri("/api/v1/not-a-route", UriKind.Relative));
        using var list = await client.GetAsync(new Uri(ListRoute, UriKind.Relative));
        using var detail = await client.GetAsync(new Uri($"{ListRoute}/{EmptyStore.KnownId}", UriKind.Relative));

        // Control: the default policy is in force, so a route without AllowAnonymous is refused.
        Assert.AreNotEqual(HttpStatusCode.NotFound, protectedRoute.StatusCode);
        Assert.AreNotEqual(HttpStatusCode.OK, protectedRoute.StatusCode);
        Assert.AreEqual(HttpStatusCode.OK, list.StatusCode);
        Assert.AreEqual(HttpStatusCode.OK, detail.StatusCode);
    }

    private static WebApplicationFactory<Program> WithStore<TStore>(Action<IServiceCollection>? more = null)
        where TStore : class, IEventInfoStore =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(host => host.ConfigureServices(services =>
        {
            services.RemoveAll<IEventInfoStore>();
            services.AddScoped<IEventInfoStore, TStore>();
            more?.Invoke(services);
        }));

    private static Task SeedAsync(SqlTestHost host, ReFrogEvent[] events, params DonationLocation[] locations) =>
        host.WithAsync<InfoDbContext>(db =>
        {
            db.Events.AddRange(events);
            db.Locations.AddRange(locations);
            return db.SaveChangesAsync();
        });

    private static string Describe(IEnumerable<LocationOpeningHours> hours) =>
        string.Join(", ", hours.Select(h => $"{h.DayOfWeek} {h.OpenTime:HH:mm}-{h.CloseTime:HH:mm}"));

    private static ReFrogEvent Event(string status, int year) => new()
    {
        Id = Guid.NewGuid(),
        EventYear = year,
        StartDate = new DateOnly(year, 5, 3),
        EndDate = new DateOnly(year, 5, 8),
        DailyOperatingHoursDescription = $"Sample hours {year}",
        CampusOverview = $"Sample overview {year}",
        Status = status,
    };

    private static DonationLocation Location(ReFrogEvent owner, string name, string status, params string[] days)
    {
        var location = new DonationLocation
        {
            Id = Guid.NewGuid(),
            EventId = owner.Id,
            Name = name,
            Address = $"Sample address for {name}",
            Status = status,
        };
        foreach (var day in days.Length == 0 ? ["MONDAY"] : days)
        {
            location.Schedules.Add(new LocationSchedule
            {
                Id = Guid.NewGuid(),
                DayOfWeek = day,
                OpenTime = new TimeOnly(14, 0),
                CloseTime = new TimeOnly(18, 0),
            });
        }

        return location;
    }

    private sealed class EmptyStore : IEventInfoStore
    {
        public static readonly Guid KnownId = new("de400000-0000-0000-0000-0000000000aa");

        public Task<EventInfo?> FindActiveEventAsync(CancellationToken cancellationToken) => Task.FromResult<EventInfo?>(null);

        public Task<IReadOnlyList<LocationInfo>> ListActiveEventLocationsAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<LocationInfo>>([]);

        public Task<LocationInfo?> FindActiveEventLocationAsync(Guid locationId, CancellationToken cancellationToken) =>
            Task.FromResult<LocationInfo?>(locationId == KnownId
                ? new LocationInfo(KnownId, "Sample Site", "Sample address", DonationLocationStatus.Open, null, null,
                    null, null, null, [])
                : null);
    }

    private sealed class FailingStore : IEventInfoStore
    {
        public Task<EventInfo?> FindActiveEventAsync(CancellationToken cancellationToken) =>
            throw new InvalidOperationException("Simulated store failure.");

        public Task<IReadOnlyList<LocationInfo>> ListActiveEventLocationsAsync(CancellationToken cancellationToken) =>
            throw new InvalidOperationException("Simulated store failure.");

        public Task<LocationInfo?> FindActiveEventLocationAsync(Guid locationId, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("Simulated store failure.");
    }
}
