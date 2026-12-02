using System.Net;
using System.Net.Http.Json;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using ReFrog.Client.Features.Volunteer;
using ReFrog.Contracts.Api;
using ReFrog.Contracts.Authentication;
using ReFrog.Contracts.IdentityVerification;
using ReFrog.Contracts.Volunteer;

namespace ReFrog.Client.Tests.Volunteer;

[TestClass]
public sealed class VolunteerAccessRequestTests
{
    private static readonly DateTimeOffset Now = new(2027, 4, 26, 15, 0, 0, TimeSpan.Zero);

    [TestMethod]
    public void SavedPendingRequestShowsApprovalMessageAndDoesNotGrantAccess()
    {
        using var server = new RequestApi();
        using var http = server.CreateClient();
        using var context = new BunitContext();
        context.Services.AddSingleton(http);
        var view = context.Render<VolunteerAccessSection>();

        view.FindAll("button").Single(button => button.TextContent == "Become a volunteer").Click();

        view.WaitForAssertion(() => Assert.Contains("Volunteer access pending approval", view.Markup));
        Assert.Contains("A pending request grants no volunteer permissions", view.Markup);
        Assert.DoesNotContain("You have volunteer access", view.Markup);
        Assert.AreEqual(1, server.Posts);
    }

    [TestMethod]
    public async Task InterruptedResponseChecksTheExactAttemptAcrossRollover()
    {
        using var server = new RequestApi { DropPostResponse = true, RollOver = true };
        using var http = server.CreateClient();
        var form = new VolunteerAccessRequestForm(http);
        await form.RefreshAsync();
        await form.SubmitAsync();

        Assert.IsFalse(form.OutcomeUnknown);
        Assert.AreEqual(server.PostAttempt, server.CheckedAttempt);
        Assert.AreEqual(2027, form.SavedResult?.EventYear);
        Assert.AreEqual(2028, form.Status?.EventYear);
        Assert.AreEqual(1, server.Posts);
    }

    [TestMethod]
    public async Task MissingReceiptDoesNotTreatANewerPendingRequestAsConfirmation()
    {
        using var server = new RequestApi { DropPostResponse = true, RollOver = true, ReceiptMissing = true };
        using var http = server.CreateClient();
        var form = new VolunteerAccessRequestForm(http);
        await form.RefreshAsync();
        await form.SubmitAsync();
        await form.CheckSubmissionAsync();

        Assert.IsTrue(form.OutcomeUnknown);
        Assert.IsNull(form.SavedResult);
        Assert.AreEqual(2028, form.Status?.EventYear);
        Assert.AreEqual(VolunteerRequestStatus.Pending, form.Status?.CurrentRequest?.Status);
        Assert.AreEqual(1, server.Posts, "Recovery is read-only.");
    }

    [TestMethod]
    public void HistoricalDeclineExplainsNextEventOrManualGrantWithoutOfferingSubmission()
    {
        using var server = new RequestApi { Declined = true };
        using var http = server.CreateClient();
        using var context = new BunitContext();
        context.Services.AddSingleton(http);
        var view = context.Render<VolunteerAccessSection>();

        view.WaitForAssertion(() => Assert.Contains("You may request again next year", view.Markup));
        Assert.Contains("grant access manually", view.Markup);
        Assert.DoesNotContain("Become a volunteer", view.Markup);
    }

    private sealed class RequestApi : HttpMessageHandler
    {
        private readonly Guid eventId = Guid.NewGuid();
        private readonly Guid nextEventId = Guid.NewGuid();
        private readonly VolunteerRequestSummary pending = new(Guid.NewGuid(), VolunteerRequestStatus.Pending, Now, Now);

        public bool DropPostResponse { get; init; }
        public bool RollOver { get; init; }
        public bool ReceiptMissing { get; init; }
        public bool Declined { get; init; }
        public int Posts { get; private set; }
        public Guid PostAttempt { get; private set; }
        public Guid CheckedAttempt { get; private set; }

        public HttpClient CreateClient() => new(this, disposeHandler: false) { BaseAddress = new Uri("https://localhost/") };

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = request.RequestUri!.AbsolutePath;
            if (path == "/api/v1/auth/antiforgery")
            {
                return Reply(new AntiforgeryTokenResponse("token"));
            }
            if (request.Method == HttpMethod.Post)
            {
                Posts++;
                Assert.AreEqual("token", request.Headers.GetValues("RequestVerificationToken").Single());
                Assert.IsNull(request.Content);
                PostAttempt = Guid.Parse(request.Headers.GetValues(VolunteerAccessRequestApi.AttemptHeader).Single());
                return DropPostResponse
                    ? throw new HttpRequestException("Connection ended after submission.")
                    : Reply(new VolunteerRequestSubmission(null, Receipt()), HttpStatusCode.Created);
            }
            if (path.StartsWith("/" + VolunteerAccessRequestApi.Path + "/attempts/", StringComparison.Ordinal))
            {
                CheckedAttempt = Guid.Parse(path[(path.LastIndexOf('/') + 1)..]);
                Assert.AreEqual(PostAttempt, CheckedAttempt);
                return ReceiptMissing
                    ? Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound))
                    : Reply(Receipt());
            }

            var rolledOver = Posts > 0 && RollOver;
            return Reply(new VolunteerRequestStatusResponse(rolledOver ? nextEventId : eventId, rolledOver ? 2028 : 2027,
                VolunteerAccessValues.None, Posts == 0 && !Declined, Declined, Posts > 0 ? pending : null, null));
        }

        private VolunteerRequestReceipt Receipt() =>
            new(PostAttempt, eventId, 2027, pending.RequestId, VolunteerRequestOutcome.Created, Now);

        private static Task<HttpResponseMessage> Reply<T>(T value, HttpStatusCode status = HttpStatusCode.OK) =>
            Task.FromResult(new HttpResponseMessage(status) { Content = JsonContent.Create(ApiResponse.Success(value)) });
    }
}
