using System.Net;
using System.Net.Http.Json;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using ReFrog.Client.Features.Info;
using ReFrog.Contracts.Api;
using ReFrog.Contracts.Info;

namespace ReFrog.Client.Tests.Info;

// UC-INF-view-event-info, rendered EventInfoPanel: the page half of the docs/design/INF.md Tests rows
// "UC-INF-view-event-info main" (step 3), "2a (no active event)" (2a1), and "failure", with the
// unavailable-and-retry rule of architecture §8.2.1. Event values are sample data.
[TestClass]
public sealed class EventInfoPanelTests
{
    private const string SampleHours = "Sample daily hours";
    private const string SampleOverview = "Sample overview of the move-out event.";
    private const string SampleInfographic = "https://example.org/sample-event-infographic.png";

    // INF.md API contract: dates arrive as America/Chicago calendar dates, so they show unshifted.
    private const string StartDate = "May 3, 2027";
    private const string EndDate = "May 8, 2027";

    // Placeholder wording until OI-27 is answered (a release blocker, issue #159). Update with the client's wording.
    private const string Purpose =
        "ReFrog collects items TCU students leave behind at move-out so they can be reused instead of thrown away.";
    private const string PendingDates = "Dates for the next move-out event have not been announced yet.";

    private const string ServerError = "500 UNEXPECTED_ERROR";
    private const string DroppedConnection = "dropped connection";

    [TestMethod]
    public void ActiveEventShowsItsYearDatesDailyHoursAndOverview()
    {
        var server = new ScriptedServer().Reply(HttpStatusCode.OK, ApiResponse.Success(Active(SampleInfographic)));
        using var context = new BunitContext();
        var cut = Render(context, server);

        cut.WaitForAssertion(() => StringAssert.Contains(Shown(cut), SampleOverview));
        var shown = Shown(cut);
        var start = shown.IndexOf(StartDate, StringComparison.Ordinal);
        var end = shown.IndexOf(EndDate, StringComparison.Ordinal);
        Assert.IsTrue(start >= 0 && end > start, "the date range is shown as calendar dates, start then end");
        var outsideTheDates = shown.Replace(StartDate, string.Empty, StringComparison.Ordinal)
            .Replace(EndDate, string.Empty, StringComparison.Ordinal);
        StringAssert.Contains(outsideTheDates, "2027", "the event year is shown, not only inside the dates");
        StringAssert.Contains(shown, SampleHours);

        var infographic = cut.Find("img");
        Assert.AreEqual(SampleInfographic, infographic.GetAttribute("src"));
        Assert.IsFalse(string.IsNullOrWhiteSpace(infographic.GetAttribute("alt")), "the infographic has alt text");

        Assert.IsEmpty(cut.FindAll("[role=alert]"));
        Assert.IsEmpty(cut.FindAll("[role=status]"));
        Assert.DoesNotContain(PendingDates, shown);
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("")]
    [DataRow("   ")]
    public void ActiveEventWithoutAnInfographicShowsNoImage(string? infographicUrl)
    {
        var server = new ScriptedServer().Reply(HttpStatusCode.OK, ApiResponse.Success(Active(infographicUrl)));
        using var context = new BunitContext();
        var cut = Render(context, server);

        cut.WaitForAssertion(() => StringAssert.Contains(Shown(cut), SampleOverview));
        StringAssert.Contains(Shown(cut), StartDate);
        Assert.IsEmpty(cut.FindAll("img"));
    }

    [TestMethod]
    public void OffSeasonShowsThePurposeAndThatDatesArePending()
    {
        var server = new ScriptedServer().Reply(HttpStatusCode.OK,
            ApiResponse.Success(new EventInfoResponse(EventInfoStatus.OffSeason, null, null, null, null)));
        using var context = new BunitContext();
        var cut = Render(context, server);

        cut.WaitForAssertion(() => StringAssert.Contains(Shown(cut), PendingDates));
        var shown = Shown(cut);
        StringAssert.Contains(shown, Purpose);
        Assert.DoesNotContain("Daily hours", shown, "no hours are shown off-season");
        Assert.IsEmpty(cut.FindAll(".event-overview"));
        Assert.IsEmpty(cut.FindAll("img"));
        Assert.IsEmpty(cut.FindAll("[role=alert]"), "off-season is an answer, not a failure");
        Assert.IsEmpty(cut.FindAll("[role=status]"));
        Assert.IsEmpty(cut.FindAll("button"));
    }

    [TestMethod]
    [DataRow(ServerError)]
    [DataRow(DroppedConnection)]
    public void FailedLoadShowsAnAlertAndTryAgainRecovers(string failure)
    {
        var server = new ScriptedServer();
        if (failure == ServerError)
        {
            server.Reply(HttpStatusCode.InternalServerError, ApiResponse.Failure<EventInfoResponse>(
                new ApiError(ApiErrorCategory.Unexpected, "UNEXPECTED_ERROR", "Sample server message.")));
        }
        else
        {
            server.Drop();
        }

        server.Reply(HttpStatusCode.OK, ApiResponse.Success(Active(null)));
        using var context = new BunitContext();
        var cut = Render(context, server);

        cut.WaitForAssertion(() => StringAssert.Contains(cut.Find("[role=alert]").TextContent, "could not be loaded"));
        var shown = Shown(cut);
        Assert.DoesNotContain(SampleOverview, shown);
        Assert.DoesNotContain(StartDate, shown);
        Assert.DoesNotContain("Daily hours", shown);
        Assert.DoesNotContain(PendingDates, shown, "a failed load is not reported as dates pending");
        Assert.IsEmpty(cut.FindAll("img"));
        var tryAgain = cut.Find("button");
        Assert.AreEqual("Try again", tryAgain.TextContent.Trim());

        tryAgain.Click();

        cut.WaitForAssertion(() => StringAssert.Contains(Shown(cut), SampleOverview));
        StringAssert.Contains(Shown(cut), StartDate);
        Assert.IsEmpty(cut.FindAll("[role=alert]"));
        Assert.IsEmpty(cut.FindAll("button"));
        Assert.AreEqual(2, server.Requests, "Try again asks the server again");
    }

    [TestMethod]
    public void LoadingIsShownUntilTheReplyArrives()
    {
        var server = new ScriptedServer();
        var reply = server.Hold();
        using var context = new BunitContext();
        var cut = Render(context, server);

        Assert.HasCount(1, cut.FindAll("[role=status]"));
        Assert.IsEmpty(cut.FindAll("[role=alert]"));
        Assert.DoesNotContain(PendingDates, Shown(cut), "loading is not reported as dates pending");

        reply.SetResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(ApiResponse.Success(Active(null))) });

        cut.WaitForAssertion(() => StringAssert.Contains(Shown(cut), SampleOverview));
        Assert.IsEmpty(cut.FindAll("[role=status]"));
    }

    private static EventInfoResponse Active(string? infographicUrl) => new(EventInfoStatus.Active, 2027,
        new EventScheduleWindow(new DateOnly(2027, 5, 3), new DateOnly(2027, 5, 8), SampleHours), SampleOverview,
        infographicUrl);

    private static string Shown(IRenderedComponent<EventInfoPanel> cut) => cut.Find("section").TextContent;

    private static IRenderedComponent<EventInfoPanel> Render(BunitContext context, ScriptedServer server)
    {
        context.Services.AddSingleton(server.Client());
        return context.Render<EventInfoPanel>();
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
            Assert.AreEqual("GET /api/v1/info/event", $"{request.Method} {request.RequestUri!.AbsolutePath}");
            Requests++;
            Assert.IsNotEmpty(replies, "unscripted request");
            return replies.Dequeue()();
        }
    }
}
