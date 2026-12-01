using System.Net;
using System.Net.Http.Json;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using ReFrog.Client.Features.Info;
using ReFrog.Contracts.Api;
using ReFrog.Contracts.Info;

namespace ReFrog.Client.Tests.Info;

// UC-INF-view-locations, rendered LocationsPage: steps 2-3 (cards with hours, map link, site map), extension 2a1,
// extension 3a's map button, and the unavailable-and-retry rule of architecture §8.2.1. Sites are sample data.
[TestClass]
public sealed class LocationsPageTests
{
    private const string FinalizingMessage = "Location assignments for the current event are being finalized.";
    private const string SampleMap = "https://maps.google.com/?q=32.7096,-97.3628";
    private const string SampleSiteMap = "https://example.org/sample-site-a.png";

    private static readonly LocationSummary SiteA = new(new Guid("de400000-0000-0000-0000-0000000000a1"),
        "Sample Site A", "Sample address A",
        [
            new LocationOpeningHours(DayOfWeek.Monday, new TimeOnly(14, 0), new TimeOnly(18, 0)),
            new LocationOpeningHours(DayOfWeek.Saturday, new TimeOnly(14, 0), new TimeOnly(18, 0)),
        ],
        SampleMap, SampleSiteMap);

    private static readonly LocationSummary SiteB = new(new Guid("de400000-0000-0000-0000-0000000000b2"),
        "Sample Site B", "Sample address B",
        [new LocationOpeningHours(DayOfWeek.Monday, new TimeOnly(14, 0), new TimeOnly(18, 0))], null, null);

    [TestMethod]
    public void EachListedLocationShowsItsNameAddressHoursAndActions()
    {
        var server = new ScriptedServer().Reply(HttpStatusCode.OK, ApiResponse.Success(new LocationsResponse([SiteA, SiteB])));
        using var context = new BunitContext();
        var cut = Render(context, server);

        cut.WaitForAssertion(() => Assert.HasCount(2, cut.FindAll("li.location-card")));
        var cards = cut.FindAll("li.location-card");
        Assert.AreEqual("Sample Site A", cards[0].QuerySelector("h2")!.TextContent.Trim());
        Assert.AreEqual("Sample Site B", cards[1].QuerySelector("h2")!.TextContent.Trim());
        StringAssert.Contains(cards[0].TextContent, "Sample address A");

        var rows = cards[0].QuerySelectorAll("tbody tr");
        Assert.HasCount(2, rows);
        Assert.AreEqual("Monday", rows[0].QuerySelector("th")!.TextContent.Trim());
        Assert.AreEqual("2:00 p.m. to 6:00 p.m.", rows[0].QuerySelector("td")!.TextContent.Trim());
        Assert.AreEqual("Saturday", rows[1].QuerySelector("th")!.TextContent.Trim());

        var details = cards[0].QuerySelector("a.details-link")!;
        Assert.AreEqual($"locations/{SiteA.LocationId}", details.GetAttribute("href"));
        Assert.IsEmpty(cut.FindAll("[role=alert]"));
        Assert.IsEmpty(cut.FindAll("[role=status]"));
        Assert.DoesNotContain(FinalizingMessage, cut.Markup);
    }

    [TestMethod]
    public void TheMapButtonOpensTheLocationsMapLinkInANewTab()
    {
        var server = new ScriptedServer().Reply(HttpStatusCode.OK, ApiResponse.Success(new LocationsResponse([SiteA, SiteB])));
        using var context = new BunitContext();
        var cut = Render(context, server);

        cut.WaitForAssertion(() => Assert.HasCount(2, cut.FindAll("li.location-card")));
        var cards = cut.FindAll("li.location-card");
        var map = cards[0].QuerySelector("a.map-link")!;
        Assert.AreEqual(SampleMap, map.GetAttribute("href"));
        Assert.AreEqual("_blank", map.GetAttribute("target"));
        StringAssert.Contains(map.GetAttribute("rel"), "noopener");
        StringAssert.Contains(map.TextContent, "Open in Maps");
        Assert.IsNull(cards[1].QuerySelector("a.map-link"), "no map link from the server means no map button");
    }

    [TestMethod]
    public void ASiteMapIsOfferedOnlyWhereOneExistsAndStartsCollapsed()
    {
        var server = new ScriptedServer().Reply(HttpStatusCode.OK, ApiResponse.Success(new LocationsResponse([SiteA, SiteB])));
        using var context = new BunitContext();
        var cut = Render(context, server);

        cut.WaitForAssertion(() => Assert.HasCount(2, cut.FindAll("li.location-card")));
        var cards = cut.FindAll("li.location-card");
        var siteMap = cards[0].QuerySelector("details.site-map")!;
        Assert.IsFalse(siteMap.HasAttribute("open"), "the site map expands on request (step 3)");
        Assert.AreEqual("Site map", siteMap.QuerySelector("summary")!.TextContent.Trim());
        var image = siteMap.QuerySelector("img")!;
        Assert.AreEqual(SampleSiteMap, image.GetAttribute("src"));
        Assert.IsFalse(string.IsNullOrWhiteSpace(image.GetAttribute("alt")));
        Assert.IsNull(cards[1].QuerySelector("details"));
        Assert.IsNull(cards[1].QuerySelector("img"));
    }

    [TestMethod]
    public void NoListedLocationsSaysAssignmentsAreBeingFinalized()
    {
        var server = new ScriptedServer().Reply(HttpStatusCode.OK, ApiResponse.Success(new LocationsResponse([])));
        using var context = new BunitContext();
        var cut = Render(context, server);

        cut.WaitForAssertion(() => StringAssert.Contains(cut.Markup, FinalizingMessage));
        Assert.IsEmpty(cut.FindAll("li.location-card"));
        Assert.IsEmpty(cut.FindAll("[role=alert]"), "2a is an answer, not a failure");
        Assert.IsEmpty(cut.FindAll("button"));
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AFailedLoadShowsAnAlertAndTryAgainRecovers(bool serverError)
    {
        var server = new ScriptedServer();
        if (serverError)
        {
            server.Reply(HttpStatusCode.InternalServerError, ApiResponse.Failure<LocationsResponse>(
                new ApiError(ApiErrorCategory.Unexpected, "UNEXPECTED_ERROR", "Sample server message.")));
        }
        else
        {
            server.Drop();
        }

        server.Reply(HttpStatusCode.OK, ApiResponse.Success(new LocationsResponse([SiteB])));
        using var context = new BunitContext();
        var cut = Render(context, server);

        cut.WaitForAssertion(() => StringAssert.Contains(cut.Find("[role=alert]").TextContent, "could not be loaded"));
        Assert.IsEmpty(cut.FindAll("li.location-card"));
        Assert.DoesNotContain(FinalizingMessage, cut.Markup, "a failure is not reported as finalizing");

        cut.Find("button").Click();

        cut.WaitForAssertion(() => Assert.HasCount(1, cut.FindAll("li.location-card")));
        Assert.IsEmpty(cut.FindAll("[role=alert]"));
        Assert.AreEqual(2, server.Requests);
    }

    [TestMethod]
    public void LoadingIsShownUntilTheReplyArrives()
    {
        var server = new ScriptedServer();
        var reply = server.Hold();
        using var context = new BunitContext();
        var cut = Render(context, server);

        Assert.HasCount(1, cut.FindAll("[role=status]"));
        Assert.DoesNotContain(FinalizingMessage, cut.Markup, "loading is not reported as finalizing");

        reply.SetResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = JsonContent.Create(ApiResponse.Success(new LocationsResponse([SiteA]))),
        });

        cut.WaitForAssertion(() => Assert.HasCount(1, cut.FindAll("li.location-card")));
        Assert.IsEmpty(cut.FindAll("[role=status]"));
    }

    private static IRenderedComponent<LocationsPage> Render(BunitContext context, ScriptedServer server)
    {
        context.Services.AddSingleton(server.Client());
        return context.Render<LocationsPage>();
    }

    private sealed class ScriptedServer : HttpMessageHandler
    {
        private readonly Queue<Func<Task<HttpResponseMessage>>> replies = new();

        public int Requests { get; private set; }

        public HttpClient Client() => new(this) { BaseAddress = new Uri("https://localhost/") };

        public ScriptedServer Reply<T>(HttpStatusCode status, ApiResponse<T> body)
        {
            replies.Enqueue(() => Task.FromResult(new HttpResponseMessage(status) { Content = JsonContent.Create(body) }));
            return this;
        }

        public void Drop() =>
            replies.Enqueue(() => Task.FromException<HttpResponseMessage>(new HttpRequestException("Connection dropped.")));

        public TaskCompletionSource<HttpResponseMessage> Hold()
        {
            var pending = new TaskCompletionSource<HttpResponseMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
            replies.Enqueue(() => pending.Task);
            return pending;
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Assert.AreEqual("GET /api/v1/info/locations", $"{request.Method} {request.RequestUri!.AbsolutePath}");
            Requests++;
            Assert.IsNotEmpty(replies, "unscripted request");
            return replies.Dequeue()();
        }
    }
}
