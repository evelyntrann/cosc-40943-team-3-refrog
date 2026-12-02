using System.Net;
using System.Net.Http.Json;
using AngleSharp.Dom;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using ReFrog.Client.Layout;
using ReFrog.Contracts.Api;
using ReFrog.Contracts.Authentication;

namespace ReFrog.Client.Tests.Layout;

// The site navigation (#172): which links each visitor sees, the current-page marking, and the phone menu. The
// administrator links are display only; the server's refusals are tested with UC-ADM-manage-shifts and
// UC-ADM-view-dashboard (architecture §8.1). Accounts are sample data.
[TestClass]
public sealed class SiteNavTests
{
    private static readonly CurrentSessionResponse Volunteer = new(Guid.NewGuid(), "volunteer@example.com", false);
    private static readonly CurrentSessionResponse Administrator = new(Guid.NewGuid(), "admin@example.com", true);

    [TestMethod]
    public void ASignedOutVisitorSeesPublicLinksAndSignInButNoAdministration()
    {
        var server = new SessionServer().SignedOut();
        using var context = new BunitContext();
        var cut = Render(context, server);

        cut.WaitForAssertion(() => Assert.IsNotNull(Link(cut, "Sign in")));
        CollectionAssert.AreEqual(new List<string> { "/", "/locations", "/participate", "/get-app", "/volunteer/shifts", "/volunteer/schedule" }, MainHrefs(cut));
        Assert.AreEqual("/register", Link(cut, "Register")!.GetAttribute("href"));
        Assert.IsNull(Link(cut, "Account"));
        Assert.IsEmpty(cut.FindAll(".admin-group"));
    }

    [TestMethod]
    public void ASignedInVolunteerSeesTheirAccountButNoAdministration()
    {
        var server = new SessionServer().SignedIn(Volunteer);
        using var context = new BunitContext();
        var cut = Render(context, server);

        cut.WaitForAssertion(() => Assert.HasCount(1, cut.FindAll("a.account-link")));
        StringAssert.Contains(cut.Find("a.account-link").TextContent, "volunteer@example.com");
        Assert.AreEqual("/account", cut.Find("a.account-link").GetAttribute("href"));
        Assert.IsNull(Link(cut, "Sign in"));
        Assert.IsEmpty(cut.FindAll(".admin-group"));
        Assert.IsEmpty(cut.FindAll(".role-badge"));
    }

    [TestMethod]
    public void AnAdministratorSeesManageShiftsAndTheDashboard()
    {
        var server = new SessionServer().SignedIn(Administrator);
        using var context = new BunitContext();
        var cut = Render(context, server);

        cut.WaitForAssertion(() => Assert.HasCount(1, cut.FindAll(".admin-group")));
        Assert.AreEqual("/admin/shifts", Link(cut, "Manage shifts")!.GetAttribute("href"));
        Assert.AreEqual("/admin/dashboard", Link(cut, "Dashboard")!.GetAttribute("href"));
        Assert.AreEqual("Administrator", cut.Find(".role-badge").TextContent.Trim());
    }

    [TestMethod]
    public void AnUnavailableSessionOffersSignInAndAccountButNoAdministration()
    {
        var server = new SessionServer().Unavailable();
        using var context = new BunitContext();
        var cut = Render(context, server);

        cut.WaitForAssertion(() => Assert.IsNotNull(Link(cut, "Sign in")));
        Assert.AreEqual("/account", Link(cut, "Account")!.GetAttribute("href"));
        Assert.IsEmpty(cut.FindAll(".admin-group"));
    }

    [TestMethod]
    public void NothingIsGuessedWhileTheSessionIsLoading()
    {
        var server = new SessionServer();
        var reply = server.Hold();
        using var context = new BunitContext();
        var cut = Render(context, server);

        Assert.IsEmpty(cut.FindAll(".nav-account"), "no Sign in or Account before the answer");
        Assert.IsEmpty(cut.FindAll(".admin-group"));
        Assert.HasCount(6, MainHrefs(cut), "public links do not wait for the session");

        reply.SetResult(SessionServer.Json(HttpStatusCode.OK, ApiResponse.Success(Administrator)));

        cut.WaitForAssertion(() => Assert.HasCount(1, cut.FindAll(".admin-group")));
    }

    [TestMethod]
    [DataRow("/admin/shifts", "Manage shifts", "page")]
    [DataRow("/admin/dashboard", "Dashboard", "page")]
    [DataRow("/locations", "Locations", "page")]
    [DataRow("/locations/de400000-0000-0000-0000-000000000101", "Locations", "true")]
    [DataRow("/?from=sample", "Home", "page")]
    public void TheCurrentPageOrSectionIsMarked(string path, string label, string expected)
    {
        var server = new SessionServer().SignedIn(Administrator);
        using var context = new BunitContext();
        context.Services.AddSingleton(server.Client());
        context.Services.GetRequiredService<NavigationManager>().NavigateTo(path);
        var cut = context.Render<SiteNav>();

        cut.WaitForAssertion(() => Assert.HasCount(1, cut.FindAll(".admin-group")));
        Assert.AreEqual(expected, Link(cut, label)!.GetAttribute("aria-current"));
        Assert.HasCount(1, cut.FindAll("nav a[aria-current]").Where(x => x.ClassList.Contains("nav-link")).ToList(),
            "only one navigation link is current");
    }

    [TestMethod]
    public void SigningInOnAnotherPageIsPickedUpOnTheNextPageChange()
    {
        var server = new SessionServer().SignedOut().SignedIn(Administrator);
        using var context = new BunitContext();
        var cut = Render(context, server);
        cut.WaitForAssertion(() => Assert.IsNotNull(Link(cut, "Sign in")));

        context.Services.GetRequiredService<NavigationManager>().NavigateTo("/volunteer/shifts");

        cut.WaitForAssertion(() => Assert.HasCount(1, cut.FindAll(".admin-group")));
        Assert.IsNull(Link(cut, "Sign in"));
        Assert.AreEqual(2, server.Requests, "the session is read again after the page change");
    }

    [TestMethod]
    public void TheMenuButtonOpensTheMenuAndAPageChangeClosesIt()
    {
        var server = new SessionServer().SignedOut();
        using var context = new BunitContext();
        var cut = Render(context, server);
        var button = cut.Find("button.menu-button");
        Assert.AreEqual("false", button.GetAttribute("aria-expanded"));
        Assert.AreEqual("site-nav", button.GetAttribute("aria-controls"));

        button.Click();

        Assert.AreEqual("true", cut.Find("button.menu-button").GetAttribute("aria-expanded"));
        Assert.IsTrue(cut.Find("nav#site-nav").ClassList.Contains("is-open"));
        Assert.AreEqual("Close", cut.Find("button.menu-button").TextContent.Trim());

        context.Services.GetRequiredService<NavigationManager>().NavigateTo("/locations");

        cut.WaitForAssertion(() => Assert.AreEqual("false", cut.Find("button.menu-button").GetAttribute("aria-expanded")));
        Assert.IsFalse(cut.Find("nav#site-nav").ClassList.Contains("is-open"));
    }

    [TestMethod]
    public void EscapeClosesTheMenuAndReturnsFocusToTheButton()
    {
        var server = new SessionServer().SignedOut();
        using var context = new BunitContext();
        var cut = Render(context, server);
        cut.Find("button.menu-button").Click();

        cut.Find("nav#site-nav").KeyDown(new KeyboardEventArgs { Key = "Escape" });

        Assert.AreEqual("false", cut.Find("button.menu-button").GetAttribute("aria-expanded"));
        context.JSInterop.VerifyFocusAsyncInvoke();
    }

    [TestMethod]
    public async Task AnAnswerThatArrivesAfterANewerOneIsIgnored()
    {
        var server = new SessionServer();
        var older = server.Hold();
        var newer = server.Hold();
        var session = new NavSession(server.Client());

        var first = session.LoadAsync();
        var second = session.LoadAsync();
        newer.SetResult(SessionServer.Json(HttpStatusCode.OK, ApiResponse.Success(Administrator)));
        await second;
        older.SetResult(SessionServer.Json(HttpStatusCode.Unauthorized, ApiResponse.Failure<CurrentSessionResponse>(
            new ApiError(ApiErrorCategory.Authorization, "AUTHENTICATION_REQUIRED", "Sign in to continue."))));
        await first;

        Assert.AreEqual(NavSessionState.SignedIn, session.State);
        Assert.IsTrue(session.IsAdministrator);
    }

    [TestMethod]
    public void TheSkipControlComesFirstAndMovesFocusToTheMainContent()
    {
        var server = new SessionServer().SignedOut();
        using var context = new BunitContext();
        context.Services.AddSingleton(server.Client());
        var cut = context.Render<MainLayout>(parameters => parameters.Add(x => x.Body, (RenderFragment)(builder =>
            builder.AddMarkupContent(0, "<h1>Sample page</h1>"))));

        var first = cut.Find("button, a");
        Assert.AreEqual("Skip to main content", first.TextContent.Trim(), "the first control on every page");
        Assert.AreEqual("-1", cut.Find("main#main-content").GetAttribute("tabindex"));
        StringAssert.Contains(cut.Find("main#main-content").TextContent, "Sample page");

        first.Click();

        context.JSInterop.VerifyFocusAsyncInvoke();
    }

    private static IRenderedComponent<SiteNav> Render(BunitContext context, SessionServer server)
    {
        context.Services.AddSingleton(server.Client());
        return context.Render<SiteNav>();
    }

    private static List<string> MainHrefs(IRenderedComponent<SiteNav> cut) =>
        cut.FindAll("nav ul[aria-labelledby=nav-event] a, nav ul[aria-labelledby=nav-volunteer] a")
            .Select(x => x.GetAttribute("href") ?? string.Empty).ToList();

    private static IElement? Link(IRenderedComponent<SiteNav> cut, string text) =>
        cut.FindAll("nav a").SingleOrDefault(x => x.TextContent.Trim() == text);

    /// <summary>Answers <c>GET /api/v1/me/session</c> with the scripted replies in order; the last one repeats.</summary>
    private sealed class SessionServer : HttpMessageHandler
    {
        private readonly List<Func<Task<HttpResponseMessage>>> replies = [];

        public int Requests { get; private set; }

        public HttpClient Client() => new(this) { BaseAddress = new Uri("https://localhost/") };

        public static HttpResponseMessage Json<T>(HttpStatusCode status, ApiResponse<T> body) =>
            new(status) { Content = JsonContent.Create(body) };

        public SessionServer SignedIn(CurrentSessionResponse session) =>
            Add(() => Json(HttpStatusCode.OK, ApiResponse.Success(session)));

        public SessionServer SignedOut() => Add(() => Json(HttpStatusCode.Unauthorized, ApiResponse.Failure<CurrentSessionResponse>(
            new ApiError(ApiErrorCategory.Authorization, "AUTHENTICATION_REQUIRED", "Sign in to continue."))));

        public SessionServer Unavailable() => Add(() => Json(HttpStatusCode.ServiceUnavailable, ApiResponse.Failure<CurrentSessionResponse>(
            new ApiError(ApiErrorCategory.Unavailable, "AUTHENTICATION_UNAVAILABLE", "Authentication is temporarily unavailable. Try again."))));

        public TaskCompletionSource<HttpResponseMessage> Hold()
        {
            var pending = new TaskCompletionSource<HttpResponseMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
            replies.Add(() => pending.Task);
            return pending;
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Assert.AreEqual("GET /api/v1/me/session", $"{request.Method} {request.RequestUri!.AbsolutePath}");
            Assert.IsNotEmpty(replies, "unscripted request");
            var reply = replies[Math.Min(Requests, replies.Count - 1)];
            Requests++;
            return reply();
        }

        private SessionServer Add(Func<HttpResponseMessage> reply)
        {
            replies.Add(() => Task.FromResult(reply()));
            return this;
        }
    }
}
