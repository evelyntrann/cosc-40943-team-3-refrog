using System.Net;
using System.Net.Http.Json;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using ReFrog.Client.Features.Info;
using ReFrog.Contracts.Api;
using ReFrog.Contracts.Info;

namespace ReFrog.Client.Tests.Info;

// UC-INF-view-locations step 4, rendered LocationDetailPage (docs/design/INF.md rows "Location detail lookup" and
// "Location detail 404"), extension 3a's map button, and the unavailable-and-retry rule of architecture §8.2.1.
[TestClass]
public sealed class LocationDetailPageTests
{
    private static readonly Guid SiteId = new("de400000-0000-0000-0000-0000000000a1");
    private const string SampleMap = "https://maps.google.com/?q=32.7096,-97.3628";
    private const string SampleSiteMap = "https://example.org/sample-site-a.png";

    private static readonly LocationDetail Site = new(SiteId, "Sample Site A", "Sample address A",
        [new LocationOpeningHours(DayOfWeek.Monday, new TimeOnly(14, 0), new TimeOnly(18, 0))],
        SampleMap, SampleSiteMap, "Sample pod notes");

    [TestMethod]
    public void ShowsTheLocationsAddressHoursMapPodNotesAndSiteMap()
    {
        var server = new ScriptedServer().Reply(HttpStatusCode.OK, ApiResponse.Success(Site));
        using var context = new BunitContext();
        var cut = Render(context, server);

        cut.WaitForAssertion(() => Assert.AreEqual("Sample Site A", cut.Find("h1").TextContent.Trim()));
        StringAssert.Contains(cut.Find(".address").TextContent, "Sample address A");
        Assert.AreEqual("2:00 p.m. to 6:00 p.m.", cut.Find("tbody td").TextContent.Trim());
        var map = cut.Find("a.map-link");
        Assert.AreEqual(SampleMap, map.GetAttribute("href"));
        Assert.AreEqual("_blank", map.GetAttribute("target"));
        Assert.AreEqual("Sample pod notes", cut.Find(".pod-notes").TextContent.Trim());
        var image = cut.Find("img.site-map");
        Assert.AreEqual(SampleSiteMap, image.GetAttribute("src"));
        Assert.IsFalse(string.IsNullOrWhiteSpace(image.GetAttribute("alt")));
        Assert.AreEqual("locations", cut.Find(".back a").GetAttribute("href"));
        Assert.IsEmpty(cut.FindAll("[role=alert]"));
    }

    [TestMethod]
    public void WithoutNotesMapOrSiteMapThoseSectionsAreLeftOut()
    {
        var plain = Site with { MapUrl = null, InfographicUrl = null, PodNotes = null };
        var server = new ScriptedServer().Reply(HttpStatusCode.OK, ApiResponse.Success(plain));
        using var context = new BunitContext();
        var cut = Render(context, server);

        cut.WaitForAssertion(() => Assert.AreEqual("Sample Site A", cut.Find("h1").TextContent.Trim()));
        Assert.IsEmpty(cut.FindAll("a.map-link"));
        Assert.IsEmpty(cut.FindAll(".pod-notes"));
        Assert.IsEmpty(cut.FindAll("img"));
        Assert.DoesNotContain("Pod notes", cut.Markup);
    }

    [TestMethod]
    public void AnUnlistedLocationSaysNotFoundWithoutOfferingARetry()
    {
        var server = new ScriptedServer().Reply(HttpStatusCode.NotFound, ApiResponse.Failure<LocationDetail>(
            new ApiError(ApiErrorCategory.Validation, "NOT_FOUND", "The requested location was not found.")));
        using var context = new BunitContext();
        var cut = Render(context, server);

        cut.WaitForAssertion(() => Assert.AreEqual("Location not found", cut.Find("h1").TextContent.Trim()));
        StringAssert.Contains(cut.Markup, "not listed for the current event");
        Assert.IsEmpty(cut.FindAll("button"));
        Assert.IsEmpty(cut.FindAll("[role=alert]"));
        Assert.AreEqual("locations", cut.Find(".back a").GetAttribute("href"));
    }

    [TestMethod]
    public void AFailedLoadShowsAnAlertAndTryAgainRecovers()
    {
        var server = new ScriptedServer();
        server.Drop();
        server.Reply(HttpStatusCode.OK, ApiResponse.Success(Site));
        using var context = new BunitContext();
        var cut = Render(context, server);

        cut.WaitForAssertion(() => StringAssert.Contains(cut.Find("[role=alert]").TextContent, "could not be loaded"));
        Assert.IsEmpty(cut.FindAll(".pod-notes"));

        cut.Find("button").Click();

        cut.WaitForAssertion(() => Assert.AreEqual("Sample Site A", cut.Find("h1").TextContent.Trim()));
        Assert.IsEmpty(cut.FindAll("[role=alert]"));
        Assert.AreEqual(2, server.Requests);
    }

    private static IRenderedComponent<LocationDetailPage> Render(BunitContext context, ScriptedServer server)
    {
        context.Services.AddSingleton(server.Client());
        return context.Render<LocationDetailPage>(parameters => parameters.Add(x => x.LocationId, SiteId));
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

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Assert.AreEqual($"GET /api/v1/info/locations/{SiteId}", $"{request.Method} {request.RequestUri!.AbsolutePath}");
            Requests++;
            Assert.IsNotEmpty(replies, "unscripted request");
            return replies.Dequeue()();
        }
    }
}
