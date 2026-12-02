using System.Net;
using System.Net.Http.Json;
using AngleSharp.Dom;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using ReFrog.Client.Features.Administration;
using ReFrog.Contracts.Administration;
using ReFrog.Contracts.Api;

namespace ReFrog.Client.Tests.Administration;

// UC-ADM-view-dashboard rendered page: ADM.md Tests rows "UC-ADM-view-dashboard main" (step 4, volunteer coverage
// only as built in #136), "UC-ADM-view-dashboard 2a", "UC-ADM-view-dashboard 3a", and "Dashboard source outage";
// times per architecture §8.2.2. Step 3 donation and shopping counts are blocked (#158). Sample data only.
[TestClass]
public sealed class AdminDashboardPageTests
{
    // 2:00 p.m. UTC on Monday May 3, 2027 is 9:00 a.m. in Chicago (CDT); 6:00 p.m. UTC is 1:00 p.m.
    private static readonly DashboardShift MorningShortShift = new(
        Guid.NewGuid(),
        new DateTimeOffset(2027, 5, 3, 14, 0, 0, TimeSpan.Zero),
        new DateTimeOffset(2027, 5, 3, 18, 0, 0, TimeSpan.Zero),
        true,
        new DashboardCoverage(4, 1, 2, 3, 1));

    // 11:00 p.m. UTC on May 3 to 1:00 a.m. UTC on May 4 is 6:00 p.m. to 8:00 p.m. on Monday May 3 in Chicago.
    private static readonly DashboardShift EveningFullShift = new(
        Guid.NewGuid(),
        new DateTimeOffset(2027, 5, 3, 23, 0, 0, TimeSpan.Zero),
        new DateTimeOffset(2027, 5, 4, 1, 0, 0, TimeSpan.Zero),
        false,
        new DashboardCoverage(1, 1, 0, 1, 0));

    private static readonly DashboardShift VillageFullShift = new(
        Guid.NewGuid(),
        new DateTimeOffset(2027, 5, 3, 19, 0, 0, TimeSpan.Zero),
        new DateTimeOffset(2027, 5, 3, 23, 0, 0, TimeSpan.Zero),
        false,
        new DashboardCoverage(2, 1, 1, 2, 0));

    private static readonly DashboardResponse Coverage = new([
        new DashboardLocation(Guid.NewGuid(), "Commons", "OPEN", true, true, new DashboardCoverage(5, 2, 2, 4, 1),
            [MorningShortShift, EveningFullShift]),
        new DashboardLocation(Guid.NewGuid(), "Village", "OPEN", true, false, VillageFullShift.Coverage, [VillageFullShift]),
    ]);

    private static readonly DashboardCoverage NoCoverage = new(0, 0, 0, 0, 0);

    [TestMethod]
    public void ALocationWithAnUnfilledShiftIsHighlightedAndACoveredOneIsNot()
    {
        using var context = new BunitContext();
        var cut = Render(context, new ScriptedServer().Reply(HttpStatusCode.OK, ApiResponse.Success(Coverage)));

        cut.WaitForAssertion(() => Assert.HasCount(2, Locations(cut)));
        var commons = Location(cut, "Commons");
        Assert.IsTrue(commons.ClassList.Contains("unfilled"), "Step 4: the location with an unfilled shift is highlighted.");
        Assert.Contains("Unfilled shifts", commons.TextContent);
        var commonsShifts = Shifts(commons);
        Assert.HasCount(2, commonsShifts);
        Assert.Contains("Unfilled", commonsShifts[0].TextContent, "The short shift is flagged.");
        Assert.DoesNotContain("Unfilled", commonsShifts[1].TextContent, "A filled shift is not flagged.");

        var village = Location(cut, "Village");
        Assert.IsFalse(village.ClassList.Contains("unfilled"), "A fully covered location is not highlighted.");
        Assert.DoesNotContain("Unfilled", village.TextContent);
        Assert.IsEmpty(cut.FindAll("[role=alert]"));
    }

    [TestMethod]
    public void PendingSignUpsAreShownApartFromApprovedOnes()
    {
        using var context = new BunitContext();
        var cut = Render(context, new ScriptedServer().Reply(HttpStatusCode.OK, ApiResponse.Success(Coverage)));

        cut.WaitForAssertion(() => Assert.HasCount(2, Locations(cut)));
        var shortShift = Shifts(Location(cut, "Commons"))[0].TextContent;
        Assert.Contains("1 approved", shortShift, "ACTIVE sign-ups are counted as approved.");
        Assert.Contains("2 awaiting approval", shortShift, "PENDING sign-ups are shown apart, as awaiting approval.");
        Assert.Contains("1 open", shortShift);
    }

    [TestMethod]
    public void ShiftTimesReadInCentralTimeOnATwelveHourClock()
    {
        using var context = new BunitContext();
        var cut = Render(context, new ScriptedServer().Reply(HttpStatusCode.OK, ApiResponse.Success(Coverage)));

        cut.WaitForAssertion(() => Assert.HasCount(2, Locations(cut)));
        var shifts = Shifts(Location(cut, "Commons"));
        var morning = shifts[0].QuerySelector(".when")!.TextContent;
        Assert.Contains("Monday, May 3, 2027", morning);
        Assert.Contains("9:00 a.m.", morning);
        Assert.Contains("1:00 p.m.", morning);
        Assert.DoesNotContain("2:00 p.m.", morning, "Not UTC.");
        Assert.DoesNotContain("14:00", morning, "Not a 24-hour clock.");
        var evening = shifts[1].QuerySelector(".when")!.TextContent;
        Assert.Contains("Monday, May 3, 2027", evening, "The Chicago date, not the UTC date.");
        Assert.Contains("6:00 p.m.", evening);
        Assert.Contains("8:00 p.m.", evening);
        Assert.DoesNotContain("May 4", evening);
    }

    [TestMethod]
    public void EveryLocationIsShownAndThoseWithoutActivityAreLabelledNotOmitted()
    {
        var summary = new DashboardResponse([
            new DashboardLocation(Guid.NewGuid(), "Commons", "OPEN", true, false, VillageFullShift.Coverage, [VillageFullShift]),
            new DashboardLocation(Guid.NewGuid(), "Village", "OPEN", false, true, new DashboardCoverage(2, 0, 0, 0, 2),
                [MorningShortShift with { Coverage = new DashboardCoverage(2, 0, 0, 0, 2) }]),
            new DashboardLocation(Guid.NewGuid(), "Garden Hall", "OPEN", false, false, NoCoverage, []),
            new DashboardLocation(Guid.NewGuid(), "North Pod", "CLOSED", false, false, NoCoverage, []),
        ]);
        using var context = new BunitContext();
        var cut = Render(context, new ScriptedServer().Reply(HttpStatusCode.OK, ApiResponse.Success(summary)));

        cut.WaitForAssertion(() => Assert.HasCount(4, Locations(cut)));
        var headings = Locations(cut).Select(x => x.QuerySelector("h2")!.TextContent.Trim()).ToList();
        var sent = summary.Locations.Select(x => x.Name).ToList();
        for (var index = 0; index < sent.Count; index++)
        {
            Assert.StartsWith(sent[index], headings[index], "3a: every location the server sent is shown, in its order.");
        }

        Assert.DoesNotContain("No activity yet.", Location(cut, "Commons").TextContent);
        Assert.Contains("No activity yet.", Location(cut, "Village").TextContent);
        Assert.Contains("Unfilled shifts", Location(cut, "Village").TextContent, "No activity still shows its gap.");
        var garden = Location(cut, "Garden Hall");
        Assert.Contains("No activity yet.", garden.TextContent);
        Assert.Contains("No shifts.", garden.TextContent);
        var closed = Location(cut, "North Pod");
        Assert.Contains("No activity yet.", closed.TextContent);
        Assert.Contains("No shifts.", closed.TextContent);
        Assert.Contains("closed", closed.QuerySelector("h2")!.TextContent, StringComparison.OrdinalIgnoreCase,
            "A closed location is listed and marked closed.");
        foreach (var name in new[] { "Commons", "Village", "Garden Hall" })
        {
            Assert.DoesNotContain("closed", Location(cut, name).QuerySelector("h2")!.TextContent,
                StringComparison.OrdinalIgnoreCase, $"{name} is open.");
        }

        Assert.IsEmpty(cut.FindAll("[role=alert]"), "3a: no activity is not shown as unavailable.");
    }

    [TestMethod]
    [DataRow(HttpStatusCode.Unauthorized, "AUTHENTICATION_REQUIRED", "Sign in to continue.")]
    [DataRow(HttpStatusCode.Forbidden, "ADMINISTRATOR_REQUIRED", "Only ReFrog administrators can do this.")]
    public void ARefusedCallerSeesTheServersMessageAndNoDashboard(HttpStatusCode status, string code, string message)
    {
        var server = new ScriptedServer().Reply(status, ApiResponse.Failure<DashboardResponse>(
            new ApiError(ApiErrorCategory.Authorization, code, message)));
        using var context = new BunitContext();
        var cut = Render(context, server);

        cut.WaitForAssertion(() => Assert.AreEqual(message, cut.Find("[role=alert]").TextContent.Trim()));
        Assert.IsEmpty(Locations(cut), "2a1: no dashboard data.");
        Assert.DoesNotContain("signed up", cut.Markup, "2a1: no coverage figures.");
        Assert.IsEmpty(cut.FindAll("button"), "2a1: a refusal is not offered as a retry.");
        Assert.AreEqual(1, server.Requests);
        if (code == "AUTHENTICATION_REQUIRED")
        {
            Assert.ContainsSingle(cut.FindAll("a").Where(x => x.GetAttribute("href") == "/sign-in?returnPath=%2Fadmin%2Fdashboard"),
                "A signed-out caller is offered sign-in that returns to the dashboard.");
        }
    }

    [TestMethod]
    [DataRow("UNAVAILABLE", "Dashboard information is temporarily unavailable. Try again.")]
    [DataRow("AUTHENTICATION_UNAVAILABLE", "Sign-in is temporarily unavailable. Try again.")]
    [DataRow(null, null)]
    public void AnUnavailableSourceShowsNoDataAndTryAgainRecovers(string? code, string? message)
    {
        var server = new ScriptedServer();
        if (code is null)
        {
            server.Drop();
        }
        else
        {
            server.Reply(HttpStatusCode.ServiceUnavailable, ApiResponse.Failure<DashboardResponse>(
                new ApiError(ApiErrorCategory.Unavailable, code, message!)));
        }

        server.Reply(HttpStatusCode.OK, ApiResponse.Success(Coverage));
        using var context = new BunitContext();
        var cut = Render(context, server);

        cut.WaitForAssertion(() => Assert.IsNotEmpty(cut.FindAll("[role=alert]")));
        var alert = cut.Find("[role=alert]").TextContent.Trim();
        if (message is not null)
        {
            Assert.AreEqual(message, alert);
        }
        else
        {
            Assert.Contains("unavailable", alert, StringComparison.OrdinalIgnoreCase, "A dropped connection says unavailable.");
        }

        Assert.IsEmpty(Locations(cut), "No partial or zero totals are shown as current.");
        Assert.DoesNotContain("signed up", cut.Markup);
        var retry = cut.Find("button");
        Assert.AreEqual("Try again", retry.TextContent.Trim());

        retry.Click();

        cut.WaitForAssertion(() => Assert.HasCount(2, Locations(cut)));
        Assert.IsEmpty(cut.FindAll("[role=alert]"));
        // #186: the recovered page has View insights buttons, so this checks the retry itself is gone.
        Assert.IsFalse(cut.FindAll("button").Any(x => x.TextContent.Trim() == "Try again"), "The retry is gone once the data loads.");
        Assert.AreEqual(2, server.Requests);
    }

    // Issue #136 and #158: step 3's donation and shopping counts wait for UC-DON-log-donation and
    // UC-SHP-log-item-taken, so the page says so instead of showing figures (FR-DISPLAY-unavailable-data).
    [TestMethod]
    public void DonationAndShoppingCountsAreSaidToBeNotRecordedAndNoFigureIsShown()
    {
        using var context = new BunitContext();
        var cut = Render(context, new ScriptedServer().Reply(HttpStatusCode.OK, ApiResponse.Success(Coverage)));

        cut.WaitForAssertion(() => Assert.HasCount(2, Locations(cut)));
        var mentions = cut.FindAll("*")
            .Where(x => x.ChildElementCount == 0 && (x.TextContent.Contains("donation", StringComparison.OrdinalIgnoreCase) ||
                x.TextContent.Contains("shopping", StringComparison.OrdinalIgnoreCase)))
            .ToList();
        Assert.HasCount(1, mentions, "Only the notice mentions donations or shopping.");
        var notice = mentions[0].TextContent;
        Assert.Contains("donation", notice, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("shopping", notice, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("not recorded", notice, StringComparison.OrdinalIgnoreCase);
        Assert.IsFalse(notice.Any(char.IsDigit), "No count, not even zero, is shown.");
        foreach (var location in Locations(cut))
        {
            Assert.DoesNotContain("donat", location.TextContent, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("shop", location.TextContent, StringComparison.OrdinalIgnoreCase);
        }
    }

    // Presentation (#172): the tiles only add up the server's figures (§8.2.4), and a covered location says so.
    [TestMethod]
    public void TheSummaryTilesAddUpTheServersFiguresAndACoveredLocationSaysSo()
    {
        using var context = new BunitContext();
        var cut = Render(context, new ScriptedServer().Reply(HttpStatusCode.OK, ApiResponse.Success(Coverage)));

        cut.WaitForAssertion(() => Assert.HasCount(2, Locations(cut)));
        var tiles = cut.FindAll(".stat")
            .Select(x => string.Join(' ', x.TextContent.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)))
            .ToList();
        CollectionAssert.AreEqual(
            new List<string>
            {
                "Locations 2", "Shifts 3", "Volunteers signed up 6 of 7", "Unfilled shifts 1",
                "Awaiting approval 3", "Approved volunteer hours 10",
            }, tiles);
        Assert.IsTrue(cut.FindAll(".stat")[3].ClassList.Contains("stat-alert"), "unfilled shifts stand out");
        Assert.AreEqual("Covered", Location(cut, "Village").QuerySelector(".covered")!.TextContent.Trim());
        Assert.IsNull(Location(cut, "Commons").QuerySelector(".covered"), "an unfilled location is not called covered");
        Assert.AreEqual("true", cut.Find(".legend").GetAttribute("aria-hidden"), "the bar key is decorative; the text says it");
    }

    // Issue #186: the insight sections restate the same answer; the location cards and their hooks are unchanged.
    [TestMethod]
    public void NeedsAttentionStandsOutAndCoverageByDayShowsEachLocationsShare()
    {
        using var context = new BunitContext();
        var cut = Render(context, new ScriptedServer().Reply(HttpStatusCode.OK, ApiResponse.Success(Coverage)));

        cut.WaitForAssertion(() => Assert.HasCount(2, Locations(cut)));
        Assert.AreEqual("1 unfilled shift", Squash(cut.Find(".attention-card .attention-count").TextContent));
        var attention = cut.FindAll("ol.attention > li");
        Assert.HasCount(1, attention, "only the server's unfilled shift");
        Assert.AreEqual("Commons Monday, May 3, 2027, 9:00 a.m. to 1:00 p.m. 1 of 4 open", Squash(attention[0].TextContent));
        Assert.AreEqual("--i: 0", attention[0].GetAttribute("style"), "the stagger index the entrance animation reads");
        Assert.AreEqual("true", cut.Find(".attention-card h2 svg").GetAttribute("aria-hidden"), "the icon is decorative; the heading says it");

        var heatHeadings = cut.FindAll(".heatmap thead th").Select(x => Squash(x.TextContent)).ToList();
        CollectionAssert.AreEqual(new List<string> { "Location", "Mon May 3" }, heatHeadings, "one Chicago day, though a shift ends on May 4 in UTC");
        var commonsCell = cut.Find(".heatmap tbody tr:first-child td");
        Assert.IsTrue(commonsCell.ClassList.Contains("heat-4"), "4 of 5 held is the 75-99% step");
        Assert.AreEqual("80% 4/5", Squash(commonsCell.TextContent));
        Assert.IsTrue(cut.Find(".heatmap tbody tr:nth-child(2) td").ClassList.Contains("heat-5"));

        Assert.IsEmpty(cut.FindAll(".facts"), "no key facts section");
        Assert.IsEmpty(cut.FindAll(".hours-table"), "no hours section; the tile keeps the total");
    }

    [TestMethod]
    public void WhenEveryShiftIsCoveredNeedsAttentionSaysSo()
    {
        using var context = new BunitContext();
        var covered = new DashboardResponse([Coverage.Locations[1]]);
        var cut = Render(context, new ScriptedServer().Reply(HttpStatusCode.OK, ApiResponse.Success(covered)));

        cut.WaitForAssertion(() => Assert.HasCount(1, Locations(cut)));
        Assert.IsTrue(cut.Find(".attention-card").ClassList.Contains("attention-clear"));
        StringAssert.Contains(cut.Find(".all-clear").TextContent, "No unfilled shifts");
        Assert.IsEmpty(cut.FindAll("ol.attention"));
    }

    // Issue #186: each card keeps the summary; its shifts live in a native dialog the View insights button opens.
    [TestMethod]
    public void EachLocationOpensItsInsightsInADialog()
    {
        using var context = new BunitContext();
        var module = context.JSInterop.SetupModule("./js/dashboard-dialog.js");
        module.SetupVoid("showModal", _ => true);
        var cut = Render(context, new ScriptedServer().Reply(HttpStatusCode.OK, ApiResponse.Success(Coverage)));

        cut.WaitForAssertion(() => Assert.HasCount(2, Locations(cut)));
        var commons = Location(cut, "Commons");
        var button = commons.QuerySelector("button.insights-button")!;
        Assert.AreEqual("View insights for Commons", Squash(button.TextContent), "the button names its location for screen readers");
        Assert.AreEqual("4 of 5 signed up · 1 open", Squash(commons.QuerySelector(".coverage-summary")!.TextContent));

        var dialog = commons.QuerySelector("dialog.insights-dialog")!;
        Assert.IsFalse(dialog.HasAttribute("open"), "closed until asked");
        Assert.AreEqual(dialog.QuerySelector("h2")!.Id, dialog.GetAttribute("aria-labelledby"));
        Assert.HasCount(2, dialog.QuerySelectorAll("ul.shifts > li"), "the shifts are in the dialog");
        Assert.AreEqual("Shifts 2, Approved 2, Awaiting approval 2, Open 1", string.Join(", ", dialog.QuerySelectorAll(".dialog-stats > div")
            .Select(x => x.QuerySelector("dt")!.TextContent + " " + x.QuerySelector("dd")!.TextContent)));
        Assert.HasCount(2, dialog.QuerySelectorAll("form[method=dialog] button"), "the × and Close both close it without script");

        button.Click();

        var call = module.VerifyInvoke("showModal");
        Assert.HasCount(1, call.Arguments);
    }

    private static string Squash(string text) =>
        string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private static IRenderedComponent<AdminDashboardPage> Render(BunitContext context, ScriptedServer server)
    {
        context.Services.AddSingleton(server.Client());
        return context.Render<AdminDashboardPage>();
    }

    private static IReadOnlyList<IElement> Locations(IRenderedComponent<AdminDashboardPage> cut) =>
        cut.FindAll("ul.locations > li");

    private static IElement Location(IRenderedComponent<AdminDashboardPage> cut, string name) =>
        Locations(cut).Single(x => x.QuerySelector("h2")!.TextContent.Trim().StartsWith(name, StringComparison.Ordinal));

    private static List<IElement> Shifts(IElement location) => [.. location.QuerySelectorAll("ul.shifts > li")];

    /// <summary>Answers <c>GET /api/v1/admin/dashboard</c> with the scripted replies, in order.</summary>
    private sealed class ScriptedServer : HttpMessageHandler
    {
        private readonly Queue<Func<HttpResponseMessage>> replies = new();

        public int Requests { get; private set; }

        public HttpClient Client() => new(this) { BaseAddress = new Uri("https://localhost/") };

        public ScriptedServer Reply<T>(HttpStatusCode status, ApiResponse<T> body)
        {
            replies.Enqueue(() => new HttpResponseMessage(status) { Content = JsonContent.Create(body) });
            return this;
        }

        public ScriptedServer Drop()
        {
            replies.Enqueue(() => throw new HttpRequestException("Connection dropped."));
            return this;
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Assert.AreEqual(HttpMethod.Get, request.Method);
            Assert.AreEqual("/api/v1/admin/dashboard", request.RequestUri!.AbsolutePath);
            Requests++;
            Assert.IsNotEmpty(replies, "An unscripted dashboard call.");
            return Task.FromResult(replies.Dequeue()());
        }
    }
}
