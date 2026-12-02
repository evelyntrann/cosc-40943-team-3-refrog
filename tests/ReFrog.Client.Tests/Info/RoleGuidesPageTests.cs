using System.Net;
using System.Net.Http.Json;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using ReFrog.Client.Features.Info;
using ReFrog.Contracts.Api;
using ReFrog.Contracts.Info;

namespace ReFrog.Client.Tests.Info;

[TestClass]
public sealed class RoleGuidesPageTests
{
    [TestMethod]
    public void DefaultDonorAndEveryRoleRenderStepsRulesAndFaqsWithoutNavigation()
    {
        using var context = new BunitContext();
        var server = new GuideServer();
        context.Services.AddSingleton(server.Client());
        var cut = context.Render<RoleGuidesPage>();
        var navigation = context.Services.GetRequiredService<NavigationManager>();
        var originalUri = navigation.Uri;
        cut.WaitForAssertion(() => StringAssert.Contains(cut.Find("article").TextContent, "Sample DONOR"));
        Assert.AreEqual("Participation role", cut.Find("legend").TextContent);
        Assert.HasCount(3, cut.FindAll("input[type=radio]"));

        foreach (var role in new[] { "SHOPPER", "VOLUNTEER", "DONOR" })
        {
            cut.Find($"input[value={role}]").Change(role);
            cut.WaitForAssertion(() => StringAssert.Contains(cut.Find("article h2").TextContent, $"Sample {role}"));
            StringAssert.Contains(cut.Find("ol").TextContent, "Sample step");
            StringAssert.Contains(cut.Find("article").TextContent, "Sample rules");
            Assert.AreEqual("Sample question?", cut.Find("summary").TextContent);
            StringAssert.Contains(cut.Find("details").TextContent, "Sample answer");
            Assert.IsFalse(cut.Find("details").HasAttribute("open"));
            Assert.IsTrue(cut.Find($"input[value={role}]").HasAttribute("checked"));
            Assert.AreEqual(originalUri, navigation.Uri);
        }

        Assert.AreEqual("DONOR,SHOPPER,VOLUNTEER,DONOR", string.Join(',', server.Roles));
        Assert.AreEqual("/locations", cut.Find("article a").GetAttribute("href"));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void DistinctEmptyMessagesLeaveAllRoleChoicesAvailable(bool active)
    {
        using var context = new BunitContext();
        var server = new GuideServer { Respond = _ => Task.FromResult(Json(new RoleGuideResponse(active, null))) };
        context.Services.AddSingleton(server.Client());
        var cut = context.Render<RoleGuidesPage>();
        cut.WaitForAssertion(() => StringAssert.Contains(cut.Markup,
            active ? "This guide isn’t available yet." : "Participation guides will be available when an event is active."));
        Assert.HasCount(3, cut.FindAll("input[type=radio]"));
        cut.Find("input[value=SHOPPER]").Change("SHOPPER");
        cut.WaitForAssertion(() => Assert.HasCount(2, server.Roles));
        Assert.IsEmpty(cut.FindAll("[role=alert]"));
    }

    [TestMethod]
    [DataRow("network")]
    [DataRow("http")]
    [DataRow("json")]
    [DataRow("envelope")]
    [DataRow("timeout")]
    [DataRow("shape")]
    [DataRow("missingFields")]
    public void FailedLoadAndRetryKeepTheSelectedRole(string failure)
    {
        using var context = new BunitContext();
        var server = new GuideServer();
        context.Services.AddSingleton(server.Client());
        var cut = context.Render<RoleGuidesPage>();
        cut.WaitForAssertion(() => Assert.HasCount(1, cut.FindAll("article")));
        server.Respond = _ => failure switch
        {
            "network" => Task.FromException<HttpResponseMessage>(new HttpRequestException()),
            "timeout" => Task.FromException<HttpResponseMessage>(new TaskCanceledException()),
            "json" => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("<html>offline</html>") }),
            "envelope" => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{\"data\":null,\"error\":null}") }),
            "shape" => Task.FromResult(Json(Answer("SHOPPER") with { Guide = Answer("SHOPPER").Guide! with { Faqs = null! } })),
            "missingFields" => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{\"data\":{},\"error\":null}") }),
            _ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.InternalServerError)
            {
                Content = JsonContent.Create(ApiResponse.Failure<RoleGuideResponse>(
                    new ApiError(ApiErrorCategory.Unexpected, "UNEXPECTED_ERROR", "Sample error"))),
            }),
        };
        cut.Find("input[value=SHOPPER]").Change("SHOPPER");
        cut.WaitForAssertion(() => StringAssert.Contains(cut.Find("[role=alert]").TextContent, "could not be loaded"));
        Assert.IsEmpty(cut.FindAll("article"));
        Assert.IsTrue(cut.Find("input[value=SHOPPER]").HasAttribute("checked"));
        server.Respond = role => Task.FromResult(Json(Answer(role)));
        cut.Find("button").Click();
        cut.WaitForAssertion(() => StringAssert.Contains(cut.Find("article h2").TextContent, "Sample SHOPPER"));
        Assert.AreEqual("DONOR,SHOPPER,SHOPPER", string.Join(',', server.Roles));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task LateSuccessOrFailureCannotReplaceLatestGuide(bool failure)
    {
        var pending = new TaskCompletionSource<HttpResponseMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var server = new GuideServer { Respond = _ => pending.Task };
        using var http = server.Client();
        var view = new RoleGuidesView(http);
        var oldLoad = view.LoadAsync("DONOR");
        server.Respond = role => Task.FromResult(Json(Answer(role)));
        await view.LoadAsync("SHOPPER");
        await view.LoadAsync("DONOR");
        if (failure)
        {
            pending.SetException(new HttpRequestException());
        }
        else
        {
            pending.SetResult(Json(new RoleGuideResponse(false, null)));
        }

        await oldLoad;
        Assert.AreEqual("DONOR", view.SelectedRole);
        Assert.AreEqual("Sample DONOR", view.Response?.Guide?.Title);
        Assert.IsFalse(view.Unavailable);
        Assert.IsFalse(view.Loading);
    }

    [TestMethod]
    public async Task OlderReplyCannotClearTheCurrentLoadingState()
    {
        var old = new TaskCompletionSource<HttpResponseMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        var current = new TaskCompletionSource<HttpResponseMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var server = new GuideServer { Respond = role => role == "DONOR" ? old.Task : current.Task };
        using var http = server.Client();
        var view = new RoleGuidesView(http);
        var first = view.LoadAsync("DONOR");
        var second = view.LoadAsync("SHOPPER");
        old.SetResult(Json(Answer("DONOR")));
        await first;
        Assert.IsTrue(view.Loading);
        Assert.IsNull(view.Response);
        Assert.AreEqual("SHOPPER", view.SelectedRole);
        current.SetResult(Json(Answer("SHOPPER")));
        await second;
        Assert.IsFalse(view.Loading);
    }

    [TestMethod]
    public void LoadingAndLateRepliesPreserveTheSelectedRoleOnTheRenderedPage()
    {
        using var context = new BunitContext();
        var donor = new TaskCompletionSource<HttpResponseMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        var shopper = new TaskCompletionSource<HttpResponseMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        var server = new GuideServer { Respond = role => role == "DONOR" ? donor.Task : shopper.Task };
        context.Services.AddSingleton(server.Client());
        var cut = context.Render<RoleGuidesPage>();
        Assert.HasCount(1, cut.FindAll("[role=status]"));
        cut.Find("input[value=SHOPPER]").Change("SHOPPER");
        shopper.SetResult(Json(Answer("SHOPPER")));
        cut.WaitForAssertion(() => StringAssert.Contains(cut.Find("article h2").TextContent, "Sample SHOPPER"));
        donor.SetResult(Json(Answer("DONOR")));
        cut.WaitForAssertion(() =>
        {
            Assert.IsTrue(cut.Find("input[value=SHOPPER]").HasAttribute("checked"));
            StringAssert.Contains(cut.Find("article h2").TextContent, "Sample SHOPPER");
            Assert.IsEmpty(cut.FindAll("[role=status]"));
        });
    }

    [TestMethod]
    public void GuideTextIsEncoded()
    {
        using var context = new BunitContext();
        var answer = Answer("DONOR");
        var guide = answer.Guide! with
        {
            Title = "<script>sample()</script>",
            SummaryText = "<img src=x onerror=sample()>",
            InstructionalSteps = [new GuideStep("<b>title</b>", "<script>step()</script>")],
            RulesSummary = "<script>rules()</script>",
            Faqs = [new GuideFaq("<script>question()</script>", "<script>answer()</script>")],
        };
        var server = new GuideServer { Respond = _ => Task.FromResult(Json(answer with { Guide = guide })) };
        context.Services.AddSingleton(server.Client());
        var cut = context.Render<RoleGuidesPage>();
        cut.WaitForAssertion(() => StringAssert.Contains(cut.Find("article h2").TextContent, "<script>sample()</script>"));
        Assert.IsEmpty(cut.FindAll("article script, article img, article b"));
    }

    private static RoleGuideResponse Answer(string role) => new(true, new RoleGuide(role, $"Sample {role}", "Sample summary",
        [new GuideStep("Sample step", "Sample instructions")], "Sample rules", [new GuideFaq("Sample question?", "Sample answer")]));

    private static HttpResponseMessage Json(RoleGuideResponse answer) => new(HttpStatusCode.OK)
    {
        Content = JsonContent.Create(ApiResponse.Success(answer)),
    };

    private sealed class GuideServer : HttpMessageHandler
    {
        public List<string> Roles { get; } = [];
        public Func<string, Task<HttpResponseMessage>> Respond { get; set; } = role => Task.FromResult(Json(Answer(role)));
        public HttpClient Client() => new(this) { BaseAddress = new Uri("https://localhost/") };

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Assert.AreEqual("/api/v1/info/guides", request.RequestUri?.AbsolutePath);
            var role = request.RequestUri!.Query.Split('=')[1];
            Roles.Add(role);
            return Respond(role);
        }
    }
}
