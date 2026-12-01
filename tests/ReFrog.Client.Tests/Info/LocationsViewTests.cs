using System.Net;
using System.Net.Http.Json;
using System.Text;
using ReFrog.Client.Features.Info;
using ReFrog.Contracts.Api;
using ReFrog.Contracts.Info;

namespace ReFrog.Client.Tests.Info;

// UC-INF-view-locations client state behind LocationsPage and LocationDetailPage (docs/design/INF.md rows "main",
// "2a (no locations)", "Location detail lookup", "Location detail 404"), the unavailable-and-retry path of
// architecture §8.2.1, and the 12-hour display of §8.2.2. Locations are sample data.
[TestClass]
public sealed class LocationsViewTests
{
    private static readonly Guid SiteId = new("de400000-0000-0000-0000-0000000000a1");

    private static readonly LocationSummary Site = new(SiteId, "Sample Site A", "Sample address A",
        [new LocationOpeningHours(DayOfWeek.Monday, new TimeOnly(14, 0), new TimeOnly(18, 0))], null, null);

    [TestMethod]
    [DataRow(14, 0, 18, 0, "2:00 p.m. to 6:00 p.m.")]
    [DataRow(9, 30, 12, 0, "9:30 a.m. to 12:00 p.m.")]
    public void HoursShowOnATwelveHourClock(int openHour, int openMinute, int closeHour, int closeMinute, string expected)
    {
        var hours = new LocationOpeningHours(DayOfWeek.Monday, new TimeOnly(openHour, openMinute), new TimeOnly(closeHour, closeMinute));

        Assert.AreEqual(expected, LocationsView.FormatHours(hours));
    }

    [TestMethod]
    [DataRow("", "", DisplayName = "no hours published")]
    [DataRow("Monday", "Monday")]
    [DataRow("Monday and Tuesday", "Monday,Tuesday")]
    [DataRow("Monday and Wednesday", "Wednesday,Monday")]
    [DataRow("Monday–Saturday", "Monday,Tuesday,Wednesday,Thursday,Friday,Saturday")]
    [DataRow("Monday, Wednesday, Friday", "Friday,Monday,Wednesday")]
    public void OpenDaysReadAsOnePhrase(string expected, string days)
    {
        var schedule = days.Split(',', StringSplitOptions.RemoveEmptyEntries)
            .Select(day => new LocationOpeningHours(Enum.Parse<DayOfWeek>(day), new TimeOnly(14, 0), new TimeOnly(18, 0)))
            .ToList();

        Assert.AreEqual(expected, LocationsView.DescribeDays(schedule));
    }

    [TestMethod]
    public void SharedHoursAreShownOnceAndDifferentHoursSaySo()
    {
        var same = new List<LocationOpeningHours>
        {
            new(DayOfWeek.Monday, new TimeOnly(14, 0), new TimeOnly(18, 0)),
            new(DayOfWeek.Tuesday, new TimeOnly(14, 0), new TimeOnly(18, 0)),
        };
        var different = new List<LocationOpeningHours>(same) { new(DayOfWeek.Saturday, new TimeOnly(10, 0), new TimeOnly(14, 0)) };

        Assert.AreEqual("2:00 p.m. to 6:00 p.m.", LocationsView.DescribeHours(same));
        Assert.AreEqual("Hours vary by day", LocationsView.DescribeHours(different));
        Assert.AreEqual(string.Empty, LocationsView.DescribeHours([]));
    }

    [TestMethod]
    public async Task ListedLocationsAreKeptInTheServersOrder()
    {
        var second = Site with { LocationId = Guid.NewGuid(), Name = "Sample Site B" };
        var server = new ScriptedServer("/api/v1/info/locations");
        server.Reply(HttpStatusCode.OK, ApiResponse.Success(new LocationsResponse([Site, second])));
        var view = new LocationsView(server.Client());

        await view.LoadAsync();

        Assert.IsFalse(view.Loading);
        Assert.IsFalse(view.Unavailable);
        Assert.IsFalse(view.IsEmpty);
        Assert.AreEqual("Sample Site A, Sample Site B", string.Join(", ", view.Locations!.Select(x => x.Name)));
    }

    [TestMethod]
    public async Task AnEmptyListIsTheFinalizingStateNotAFailure()
    {
        var server = new ScriptedServer("/api/v1/info/locations");
        server.Reply(HttpStatusCode.OK, ApiResponse.Success(new LocationsResponse([])));
        var view = new LocationsView(server.Client());

        await view.LoadAsync();

        Assert.IsTrue(view.IsEmpty);
        Assert.IsFalse(view.Unavailable);
        Assert.IsFalse(view.Loading);
    }

    [TestMethod]
    public async Task ServerErrorIsUnavailableAndRetryRecovers()
    {
        var server = new ScriptedServer("/api/v1/info/locations");
        server.Reply(HttpStatusCode.InternalServerError, ApiResponse.Failure<LocationsResponse>(
            new ApiError(ApiErrorCategory.Unexpected, "UNEXPECTED_ERROR", "The request could not be completed.")));
        server.Reply(HttpStatusCode.OK, ApiResponse.Success(new LocationsResponse([Site])));
        var view = new LocationsView(server.Client());

        await view.LoadAsync();
        Assert.IsTrue(view.Unavailable);
        Assert.AreEqual("UNEXPECTED_ERROR", view.Error?.Code);
        Assert.IsNull(view.Locations);

        await view.LoadAsync();
        Assert.IsFalse(view.Unavailable);
        Assert.HasCount(1, view.Locations!);
    }

    [TestMethod]
    public async Task ANonJsonReplyIsUnavailable()
    {
        var server = new ScriptedServer("/api/v1/info/locations");
        server.ReplyHtml("<html>Sign in to the network</html>");
        var view = new LocationsView(server.Client());

        await view.LoadAsync();

        Assert.IsTrue(view.Unavailable);
        Assert.AreEqual("NETWORK_UNAVAILABLE", view.Error?.Code);
    }

    [TestMethod]
    public async Task DetailAsksForThatLocationAndShowsIt()
    {
        var detail = new LocationDetail(SiteId, "Sample Site A", "Sample address A", Site.OperatingSchedule, null, null,
            "Sample pod notes");
        var server = new ScriptedServer($"/api/v1/info/locations/{SiteId}");
        server.Reply(HttpStatusCode.OK, ApiResponse.Success(detail));
        var view = new LocationDetailView(server.Client());

        await view.LoadAsync(SiteId);

        Assert.AreEqual("Sample pod notes", view.Location?.PodNotes);
        Assert.IsFalse(view.NotFound);
        Assert.IsFalse(view.Unavailable);
    }

    [TestMethod]
    public async Task DetailNotFoundIsAnAnswerNotAFailure()
    {
        var server = new ScriptedServer($"/api/v1/info/locations/{SiteId}");
        server.Reply(HttpStatusCode.NotFound, ApiResponse.Failure<LocationDetail>(
            new ApiError(ApiErrorCategory.Validation, "NOT_FOUND", "The requested location was not found.")));
        var view = new LocationDetailView(server.Client());

        await view.LoadAsync(SiteId);

        Assert.IsTrue(view.NotFound);
        Assert.IsFalse(view.Unavailable, "not found offers no retry");
        Assert.IsFalse(view.Loading);
        Assert.IsNull(view.Location);
    }

    [TestMethod]
    public async Task DetailServerErrorIsUnavailable()
    {
        var server = new ScriptedServer($"/api/v1/info/locations/{SiteId}");
        server.Reply(HttpStatusCode.InternalServerError, ApiResponse.Failure<LocationDetail>(
            new ApiError(ApiErrorCategory.Unexpected, "UNEXPECTED_ERROR", "The request could not be completed.")));
        var view = new LocationDetailView(server.Client());

        await view.LoadAsync(SiteId);

        Assert.IsTrue(view.Unavailable);
        Assert.IsFalse(view.NotFound);
    }

    private sealed class ScriptedServer(string expectedPath) : HttpMessageHandler
    {
        private readonly Queue<HttpResponseMessage> replies = new();

        public HttpClient Client() => new(this) { BaseAddress = new Uri("https://localhost/") };

        public void Reply<T>(HttpStatusCode status, ApiResponse<T> body) =>
            replies.Enqueue(new HttpResponseMessage(status) { Content = JsonContent.Create(body) });

        public void ReplyHtml(string html) =>
            replies.Enqueue(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(html, Encoding.UTF8, "text/html") });

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Assert.AreEqual($"GET {expectedPath}", $"{request.Method} {request.RequestUri!.AbsolutePath}");
            Assert.IsNotEmpty(replies, "unscripted request");
            return Task.FromResult(replies.Dequeue());
        }
    }
}
