using System.Net;
using System.Net.Http.Json;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using ReFrog.Client.Features.Info;
using ReFrog.Contracts.Api;
using ReFrog.Contracts.Info;

namespace ReFrog.Client.Tests.Info;

// The home page's donation-location summary (SRS UI-public-info; UC-INF-view-locations steps 2-3, extension 2a1,
// 3a's map link, and the unavailable-and-retry rule of architecture §8.2.1). Sites are sample data.
[TestClass]
public sealed class LocationsOverviewTests
{
    private const string FinalizingMessage = "Location assignments for the current event are being finalized.";
    private const string SampleMap = "https://www.google.com/maps/search/?api=1&query=Sample+Site+A";

    private static readonly LocationSummary SiteA = new(new Guid("de400000-0000-0000-0000-0000000000a1"),
        "Sample Site A", "Sample address A",
        [.. new[] { DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday }
            .Select(day => new LocationOpeningHours(day, new TimeOnly(14, 0), new TimeOnly(18, 0)))],
        SampleMap, null);

    private static readonly LocationSummary SiteB = new(new Guid("de400000-0000-0000-0000-0000000000b2"),
        "Sample Site B", "Sample address B",
        [
            new LocationOpeningHours(DayOfWeek.Monday, new TimeOnly(14, 0), new TimeOnly(18, 0)),
            new LocationOpeningHours(DayOfWeek.Tuesday, new TimeOnly(14, 0), new TimeOnly(18, 0)),
        ],
        null, null);

    [TestMethod]
    public void EachSiteIsARowWithItsAddressOpenDaysAndHours()
    {
        var server = new ScriptedServer().Reply(HttpStatusCode.OK, ApiResponse.Success(new LocationsResponse([SiteA, SiteB])));
        using var context = new BunitContext();
        var cut = Render(context, server);

        cut.WaitForAssertion(() => Assert.HasCount(2, cut.FindAll("tbody tr")));
        var rows = cut.FindAll("tbody tr");
        var name = rows[0].QuerySelector("a.location-name")!;
        Assert.AreEqual("Sample Site A", name.TextContent.Trim());
        Assert.AreEqual($"locations/{SiteA.LocationId}", name.GetAttribute("href"), "each row leads to its detail page");
        Assert.AreEqual("Sample address A", rows[0].QuerySelector(".location-address")!.TextContent.Trim());
        var cells = rows[0].QuerySelectorAll("td");
        Assert.AreEqual("Monday–Wednesday", cells[0].TextContent.Trim());
        Assert.AreEqual("2:00 p.m. to 6:00 p.m.", cells[1].TextContent.Trim());
        Assert.AreEqual("Monday and Tuesday", rows[1].QuerySelectorAll("td")[0].TextContent.Trim());
        Assert.AreEqual("locations", cut.Find("a.all-link").GetAttribute("href"));
        Assert.IsEmpty(cut.FindAll("[role=alert]"));
        Assert.IsEmpty(cut.FindAll("[role=status]"));
        Assert.DoesNotContain(FinalizingMessage, cut.Markup);
    }

    [TestMethod]
    public void OnlySitesWithAMapLinkOfferOpenInMaps()
    {
        var server = new ScriptedServer().Reply(HttpStatusCode.OK, ApiResponse.Success(new LocationsResponse([SiteA, SiteB])));
        using var context = new BunitContext();
        var cut = Render(context, server);

        cut.WaitForAssertion(() => Assert.HasCount(2, cut.FindAll("tbody tr")));
        var rows = cut.FindAll("tbody tr");
        var map = rows[0].QuerySelector("a.location-map")!;
        Assert.AreEqual(SampleMap, map.GetAttribute("href"));
        Assert.AreEqual("_blank", map.GetAttribute("target"));
        StringAssert.Contains(map.GetAttribute("rel"), "noopener");
        Assert.IsNull(rows[1].QuerySelector("a.location-map"));
    }

    [TestMethod]
    public void NoListedSitesSaysAssignmentsAreBeingFinalized()
    {
        var server = new ScriptedServer().Reply(HttpStatusCode.OK, ApiResponse.Success(new LocationsResponse([])));
        using var context = new BunitContext();
        var cut = Render(context, server);

        cut.WaitForAssertion(() => StringAssert.Contains(cut.Markup, FinalizingMessage));
        Assert.IsEmpty(cut.FindAll("table"));
        Assert.IsEmpty(cut.FindAll("[role=alert]"));
        Assert.IsEmpty(cut.FindAll("button"));
    }

    [TestMethod]
    public void AFailedLoadShowsAnAlertAndTryAgainRecovers()
    {
        var server = new ScriptedServer();
        server.Reply(HttpStatusCode.InternalServerError, ApiResponse.Failure<LocationsResponse>(
            new ApiError(ApiErrorCategory.Unexpected, "UNEXPECTED_ERROR", "Sample server message.")));
        server.Reply(HttpStatusCode.OK, ApiResponse.Success(new LocationsResponse([SiteB])));
        using var context = new BunitContext();
        var cut = Render(context, server);

        cut.WaitForAssertion(() => StringAssert.Contains(cut.Find("[role=alert]").TextContent, "could not be loaded"));
        Assert.IsEmpty(cut.FindAll("table"));
        Assert.DoesNotContain(FinalizingMessage, cut.Markup, "a failure is not reported as finalizing");

        cut.Find("button").Click();

        cut.WaitForAssertion(() => Assert.HasCount(1, cut.FindAll("tbody tr")));
        Assert.IsEmpty(cut.FindAll("[role=alert]"));
        Assert.AreEqual(2, server.Requests);
    }

    private static IRenderedComponent<LocationsOverview> Render(BunitContext context, ScriptedServer server)
    {
        context.Services.AddSingleton(server.Client());
        return context.Render<LocationsOverview>();
    }

    private sealed class ScriptedServer : HttpMessageHandler
    {
        private readonly Queue<HttpResponseMessage> replies = new();

        public int Requests { get; private set; }

        public HttpClient Client() => new(this) { BaseAddress = new Uri("https://localhost/") };

        public ScriptedServer Reply<T>(HttpStatusCode status, ApiResponse<T> body)
        {
            replies.Enqueue(new HttpResponseMessage(status) { Content = JsonContent.Create(body) });
            return this;
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Assert.AreEqual("GET /api/v1/info/locations", $"{request.Method} {request.RequestUri!.AbsolutePath}");
            Requests++;
            Assert.IsNotEmpty(replies, "unscripted request");
            return Task.FromResult(replies.Dequeue());
        }
    }
}
