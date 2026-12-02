using System.Net;
using System.Net.Http.Json;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using ReFrog.Client.Features.Administration;
using ReFrog.Contracts.Administration;
using ReFrog.Contracts.Api;
using ReFrog.Contracts.Volunteer;

namespace ReFrog.Client.Tests.Administration;

[TestClass]
public sealed class VolunteerRequestReviewPageTests
{
    [TestMethod]
    public void EmptyPendingListIsRenderedAsEmptyNotUnavailable()
    {
        var eventId = Guid.NewGuid();
        using var context = new BunitContext();
        context.Services.AddSingleton(new ScriptedServer()
            .Reply(ApiResponse.Success(new VolunteerRequestReviewList(eventId, 2027, []))).Client());

        var cut = context.Render<VolunteerRequestReviewPage>();

        cut.WaitForAssertion(() => Assert.Contains("There are no pending volunteer requests.", cut.Markup));
        Assert.IsEmpty(cut.FindAll("[role=alert]"));
        Assert.IsEmpty(cut.FindAll(".request-list button"));
    }

    [TestMethod]
    public void SavedDecisionRendersWithoutActionControls()
    {
        var requestId = Guid.NewGuid();
        var eventId = Guid.NewGuid();
        var at = new DateTimeOffset(2027, 3, 1, 15, 0, 0, TimeSpan.Zero);
        var server = new ScriptedServer()
            .Reply(ApiResponse.Success(new VolunteerRequestReviewList(eventId, 2027,
                [new VolunteerRequestReviewSummary(requestId, "volunteer@example.test", at)])))
            .Reply(ApiResponse.Success(new VolunteerRequestReviewDetail(
                requestId, eventId, 2027, "volunteer@example.test", VolunteerRequestStatus.Declined,
                "NONE", false, at, at)));
        using var context = new BunitContext();
        context.Services.AddSingleton(server.Client());
        var cut = context.Render<VolunteerRequestReviewPage>();
        cut.WaitForAssertion(() => Assert.HasCount(1, cut.FindAll(".request-list button")));

        cut.Find(".request-list button").Click();

        cut.WaitForAssertion(() => Assert.Contains("Declined", cut.Find("dl").TextContent));
        Assert.Contains("cannot be changed", cut.Markup);
        Assert.IsEmpty(cut.FindAll(".actions button"));
    }

    private sealed class ScriptedServer : HttpMessageHandler
    {
        private readonly Queue<Func<HttpResponseMessage>> replies = new();

        public HttpClient Client() => new(this) { BaseAddress = new Uri("https://localhost/") };

        public ScriptedServer Reply<T>(ApiResponse<T> body)
        {
            replies.Enqueue(() => new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(body) });
            return this;
        }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Assert.AreEqual(HttpMethod.Get, request.Method);
            Assert.IsNotEmpty(replies, "An unscripted request was sent.");
            return Task.FromResult(replies.Dequeue()());
        }
    }
}
