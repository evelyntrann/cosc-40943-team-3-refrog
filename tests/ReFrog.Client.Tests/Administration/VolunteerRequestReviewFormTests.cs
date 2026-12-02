using System.Net;
using System.Net.Http.Json;
using ReFrog.Client.Features.Administration;
using ReFrog.Contracts.Administration;
using ReFrog.Contracts.Api;
using ReFrog.Contracts.Authentication;
using ReFrog.Contracts.IdentityVerification;
using ReFrog.Contracts.Volunteer;

namespace ReFrog.Client.Tests.Administration;

[TestClass]
public sealed class VolunteerRequestReviewFormTests
{
    private static readonly Guid EventId = Guid.NewGuid();
    private static readonly Guid RequestId = Guid.NewGuid();
    private static readonly DateTimeOffset RequestedAt = new(2027, 3, 1, 15, 0, 0, TimeSpan.Zero);

    [TestMethod]
    public async Task CancellingThePromptSendsNoDecisionRequest()
    {
        var server = new ScriptedServer()
            .Reply(HttpMethod.Get, $"/{VolunteerRequestReviewApi.Path}", ApiResponse.Success(ListWithOne()))
            .Reply(HttpMethod.Get, $"/{VolunteerRequestReviewApi.Path}/{RequestId:D}", ApiResponse.Success(Pending()));
        var form = new VolunteerRequestReviewForm(server.Client());
        await form.LoadAsync();
        await form.SelectAsync(RequestId);

        form.BeginDecision(VolunteerRequestDecision.Decline);
        Assert.AreEqual(VolunteerRequestDecision.Decline, form.PendingDecision);
        form.CancelDecision();

        Assert.IsNull(form.PendingDecision);
        Assert.HasCount(2, server.Requests);
        Assert.IsFalse(server.Requests.Any(request => request.Method == HttpMethod.Post));
    }

    [TestMethod]
    public async Task LostDecisionResponseUsesOriginalRequestDetailToConfirmTheSave()
    {
        var saved = Pending() with { Status = VolunteerRequestStatus.Declined, CanDecide = false };
        var server = new ScriptedServer()
            .Reply(HttpMethod.Get, $"/{VolunteerRequestReviewApi.Path}", ApiResponse.Success(ListWithOne()))
            .Reply(HttpMethod.Get, $"/{VolunteerRequestReviewApi.Path}/{RequestId:D}", ApiResponse.Success(Pending()))
            .Reply(HttpMethod.Get, "/api/v1/auth/antiforgery",
                ApiResponse.Success(new AntiforgeryTokenResponse("test-token")))
            .Drop(HttpMethod.Post, $"/{VolunteerRequestReviewApi.Path}/{RequestId:D}/decision")
            .Reply(HttpMethod.Get, $"/{VolunteerRequestReviewApi.Path}/{RequestId:D}", ApiResponse.Success(saved))
            .Reply(HttpMethod.Get, $"/{VolunteerRequestReviewApi.Path}",
                ApiResponse.Success(new VolunteerRequestReviewList(EventId, 2027, [])));
        var form = new VolunteerRequestReviewForm(server.Client());
        await form.LoadAsync();
        await form.SelectAsync(RequestId);
        form.BeginDecision(VolunteerRequestDecision.Decline);

        await form.ConfirmDecisionAsync();

        Assert.AreEqual(VolunteerRequestStatus.Declined, form.Detail?.Status);
        Assert.AreEqual("Volunteer request declined.", form.Message);
        Assert.IsNull(form.PendingDecision);
        Assert.IsEmpty(form.List!.Requests);
    }

    [TestMethod]
    [DataRow(HttpStatusCode.OK)]
    [DataRow(HttpStatusCode.NotFound)]
    [DataRow(HttpStatusCode.ServiceUnavailable)]
    public async Task MissingPendingOrUnavailableReadBackKeepsAnUnknownOutcomeUnconfirmed(HttpStatusCode readStatus)
    {
        var readBack = readStatus == HttpStatusCode.OK
            ? ApiResponse.Success(Pending())
            : ApiResponse.Failure<VolunteerRequestReviewDetail>(
                new ApiError(ApiErrorCategory.Unavailable, "UNAVAILABLE", "No saved result could be read."));
        var server = new ScriptedServer()
            .Reply(HttpMethod.Get, $"/{VolunteerRequestReviewApi.Path}", ApiResponse.Success(ListWithOne()))
            .Reply(HttpMethod.Get, $"/{VolunteerRequestReviewApi.Path}/{RequestId:D}", ApiResponse.Success(Pending()))
            .Reply(HttpMethod.Get, "/api/v1/auth/antiforgery",
                ApiResponse.Success(new AntiforgeryTokenResponse("test-token")))
            .Reply(HttpMethod.Post, $"/{VolunteerRequestReviewApi.Path}/{RequestId:D}/decision",
                ApiResponse.Failure<VolunteerRequestReviewDetail>(new ApiError(
                    ApiErrorCategory.Unavailable, "REQUEST_OUTCOME_UNKNOWN", "Check the saved result.")),
                HttpStatusCode.ServiceUnavailable)
            .Reply(HttpMethod.Get, $"/{VolunteerRequestReviewApi.Path}/{RequestId:D}", readBack, readStatus);
        var form = new VolunteerRequestReviewForm(server.Client());
        await form.LoadAsync();
        await form.SelectAsync(RequestId);
        form.BeginDecision(VolunteerRequestDecision.Decline);

        await form.ConfirmDecisionAsync();

        Assert.AreEqual(readStatus == HttpStatusCode.OK ? VolunteerRequestStatus.Pending : null, form.Detail?.Status);
        Assert.AreEqual(VolunteerRequestDecision.Decline, form.PendingDecision);
        Assert.Contains("could not be confirmed", form.Message!);
        Assert.AreEqual(RequestId, form.RecoveryRequestId);
        await form.ConfirmDecisionAsync();
        Assert.HasCount(5, server.Requests);
    }

    [TestMethod]
    [DataRow(VolunteerRequestDecision.Approve, VolunteerRequestStatus.Approved, VolunteerAccessValues.RoleActive)]
    [DataRow(VolunteerRequestDecision.Decline, VolunteerRequestStatus.Declined, VolunteerAccessValues.None)]
    public async Task ConfirmationDisplaysTheCommittedDecision(string choice, string status, string access)
    {
        var saved = Pending() with { Status = status, VolunteerAccess = access, CanDecide = false };
        var listPath = "/" + VolunteerRequestReviewApi.Path;
        var detailPath = listPath + "/" + RequestId.ToString("D");
        var server = new ScriptedServer()
            .Reply(HttpMethod.Get, listPath, ApiResponse.Success(ListWithOne()))
            .Reply(HttpMethod.Get, detailPath, ApiResponse.Success(Pending()))
            .Reply(HttpMethod.Get, "/api/v1/auth/antiforgery",
                ApiResponse.Success(new AntiforgeryTokenResponse("test-token")))
            .Reply(HttpMethod.Post, detailPath + "/decision", ApiResponse.Success(saved))
            .Reply(HttpMethod.Get, listPath, ApiResponse.Success(new VolunteerRequestReviewList(EventId, 2027, [])));
        var form = new VolunteerRequestReviewForm(server.Client());
        await form.LoadAsync();
        await form.SelectAsync(RequestId);
        form.BeginDecision(choice);
        Assert.IsNull(form.Message);
        await form.ConfirmDecisionAsync();
        Assert.AreEqual(saved, form.Detail);
        Assert.IsNotNull(form.Message);
        Assert.IsNull(form.PendingDecision);
    }

    private static VolunteerRequestReviewList ListWithOne() =>
        new(EventId, 2027, [new VolunteerRequestReviewSummary(RequestId, "volunteer@example.test", RequestedAt)]);

    private static VolunteerRequestReviewDetail Pending() =>
        new(RequestId, EventId, 2027, "volunteer@example.test", VolunteerRequestStatus.Pending,
            VolunteerAccessValues.None, true, RequestedAt, RequestedAt);

    private sealed class ScriptedServer : HttpMessageHandler
    {
        private readonly Queue<Func<HttpResponseMessage>> replies = new();
        private readonly Queue<(HttpMethod Method, string Path)> expected = new();

        public List<(HttpMethod Method, string Path)> Requests { get; } = [];

        public HttpClient Client() => new(this) { BaseAddress = new Uri("https://localhost/") };

        public ScriptedServer Reply<T>(
            HttpMethod method, string path, ApiResponse<T> body, HttpStatusCode status = HttpStatusCode.OK)
        {
            expected.Enqueue((method, path));
            replies.Enqueue(() => new HttpResponseMessage(status) { Content = JsonContent.Create(body) });
            return this;
        }

        public ScriptedServer Drop(HttpMethod method, string path)
        {
            expected.Enqueue((method, path));
            replies.Enqueue(() => throw new HttpRequestException("Connection dropped after commit."));
            return this;
        }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Assert.IsNotEmpty(expected, "An unscripted request was sent.");
            var next = expected.Dequeue();
            Assert.AreEqual(next.Method, request.Method);
            Assert.AreEqual(next.Path, request.RequestUri!.AbsolutePath);
            Requests.Add((request.Method, request.RequestUri.AbsolutePath));
            return Task.FromResult(replies.Dequeue()());
        }
    }
}
