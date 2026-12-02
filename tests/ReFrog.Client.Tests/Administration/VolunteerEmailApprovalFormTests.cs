using System.Net;
using System.Net.Http.Json;
using ReFrog.Client.Features.Administration;
using ReFrog.Contracts.Administration;
using ReFrog.Contracts.Api;
using ReFrog.Contracts.Authentication;

namespace ReFrog.Client.Tests.Administration;

[TestClass]
public sealed class VolunteerEmailApprovalFormTests
{
    private static readonly Guid EventId = Guid.NewGuid();
    private const string Email = "volunteer@example.test";
    private static readonly string Path = "/" + VolunteerEmailApprovalApi.Path;

    [TestMethod]
    public async Task CancelAfterReadOnlyReviewSendsNoGrantRequestAndKeepsEmail()
    {
        var server = new ScriptedServer()
            .Reply(HttpMethod.Get, Path + "/context",
                ApiResponse.Success(new VolunteerEmailApprovalContext(EventId, 2027)))
            .Token()
            .Reply(HttpMethod.Post, Path + "/context",
                ApiResponse.Success(new VolunteerEmailApprovalConfirmation(EventId, 2027, Email, "proof")));
        var form = new VolunteerEmailApprovalForm(server.Client()) { Email = Email };
        await form.LoadAsync();
        await form.ReviewAsync();

        form.Cancel();

        Assert.IsNull(form.Confirmation);
        Assert.AreEqual(Email, form.Email);
        Assert.IsFalse(server.Requests.Any(request =>
            request.Method == HttpMethod.Post && request.Path == Path));
    }

    [TestMethod]
    public async Task InvalidEmailNamesFieldAndPreservesInput()
    {
        var server = new ScriptedServer()
            .Reply(HttpMethod.Get, Path + "/context",
                ApiResponse.Success(new VolunteerEmailApprovalContext(EventId, 2027)))
            .Token()
            .Reply(HttpMethod.Post, Path + "/context",
                ApiResponse.Failure<VolunteerEmailApprovalConfirmation>(new ApiError(
                    ApiErrorCategory.Validation, "VALIDATION_FAILED", "Enter a valid email address.",
                    new Dictionary<string, string> { ["email"] = "Enter a valid email address." })),
                HttpStatusCode.UnprocessableEntity);
        var form = new VolunteerEmailApprovalForm(server.Client()) { Email = "not an email" };
        await form.LoadAsync();

        await form.ReviewAsync();

        Assert.AreEqual("not an email", form.Email);
        Assert.AreEqual("Enter a valid email address.", form.FieldError("email"));
        Assert.IsNull(form.Confirmation);
    }

    [TestMethod]
    public async Task LostGrantResponseReadsBackTheExactOriginalAttempt()
    {
        var server = new ScriptedServer()
            .Reply(HttpMethod.Get, Path + "/context",
                ApiResponse.Success(new VolunteerEmailApprovalContext(EventId, 2027)))
            .Token()
            .Reply(HttpMethod.Post, Path + "/context",
                ApiResponse.Success(new VolunteerEmailApprovalConfirmation(EventId, 2027, Email, "proof")))
            .Token()
            .Drop(HttpMethod.Post, Path)
            .ReplyDynamic(HttpMethod.Get, request =>
            {
                var attempt = Guid.Parse(request.RequestUri!.AbsolutePath.Split('/').Last());
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = JsonContent.Create(ApiResponse.Success(new VolunteerEmailApprovalResult(
                        attempt, EventId, 2027, Email,
                        VolunteerEmailApprovalOutcome.AwaitingVerifiedSignIn,
                        VolunteerEmailApprovalDisposition.Outstanding))),
                };
            });
        var form = new VolunteerEmailApprovalForm(server.Client()) { Email = Email };
        await form.LoadAsync();
        await form.ReviewAsync();

        await form.ConfirmAsync();

        Assert.AreEqual(VolunteerEmailApprovalOutcome.AwaitingVerifiedSignIn, form.Result?.Outcome);
        Assert.IsNull(form.RecoveryAttemptId);
        Assert.Contains("Approval saved", form.Message!);
        var grant = server.Requests.Single(request => request.Method == HttpMethod.Post && request.Path == Path);
        var recovery = server.Requests.Single(request => request.Method == HttpMethod.Get &&
            request.Path.StartsWith(Path + "/attempts/", StringComparison.Ordinal));
        Assert.IsTrue(recovery.Path.EndsWith(grant.AttemptId!.Value.ToString("D"), StringComparison.Ordinal));
    }

    [TestMethod]
    public async Task MissingReadBackKeepsUnknownOutcomeAndDoesNotPostAgain()
    {
        var server = new ScriptedServer()
            .Reply(HttpMethod.Get, Path + "/context",
                ApiResponse.Success(new VolunteerEmailApprovalContext(EventId, 2027)))
            .Token()
            .Reply(HttpMethod.Post, Path + "/context",
                ApiResponse.Success(new VolunteerEmailApprovalConfirmation(EventId, 2027, Email, "proof")))
            .Token()
            .Drop(HttpMethod.Post, Path)
            .Reply(HttpMethod.Get, "*", ApiResponse.Failure<VolunteerEmailApprovalResult>(new ApiError(
                ApiErrorCategory.Validation, "NOT_FOUND", "The approval attempt was not found.")),
                HttpStatusCode.NotFound)
            .Reply(HttpMethod.Get, "*", ApiResponse.Failure<VolunteerEmailApprovalResult>(new ApiError(
                ApiErrorCategory.Validation, "NOT_FOUND", "The approval attempt was not found.")),
                HttpStatusCode.NotFound);
        var form = new VolunteerEmailApprovalForm(server.Client()) { Email = Email };
        await form.LoadAsync();
        await form.ReviewAsync();
        await form.ConfirmAsync();
        var unknown = form.RecoveryAttemptId;

        await form.CheckSavedAttemptAsync();

        Assert.AreEqual(unknown, form.RecoveryAttemptId);
        Assert.Contains("could not be confirmed", form.Message!);
        Assert.AreEqual(1, server.Requests.Count(request =>
            request.Method == HttpMethod.Post && request.Path == Path));
    }

    private sealed class ScriptedServer : HttpMessageHandler
    {
        private readonly Queue<(HttpMethod Method, string Path, Func<HttpRequestMessage, HttpResponseMessage> Reply)> script = [];

        public List<(HttpMethod Method, string Path, Guid? AttemptId)> Requests { get; } = [];

        public HttpClient Client() => new(this) { BaseAddress = new Uri("https://localhost/") };

        public ScriptedServer Token() => Reply(HttpMethod.Get, "/api/v1/auth/antiforgery",
            ApiResponse.Success(new AntiforgeryTokenResponse("test-token")));

        public ScriptedServer Reply<T>(
            HttpMethod method, string path, ApiResponse<T> body, HttpStatusCode status = HttpStatusCode.OK)
        {
            script.Enqueue((method, path, _ => new HttpResponseMessage(status) { Content = JsonContent.Create(body) }));
            return this;
        }

        public ScriptedServer ReplyDynamic(
            HttpMethod method, Func<HttpRequestMessage, HttpResponseMessage> reply)
        {
            script.Enqueue((method, "*", reply));
            return this;
        }

        public ScriptedServer Drop(HttpMethod method, string path)
        {
            script.Enqueue((method, path, _ => throw new HttpRequestException("Response lost after commit.")));
            return this;
        }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Assert.IsNotEmpty(script, "An unscripted request was sent.");
            var next = script.Dequeue();
            Assert.AreEqual(next.Method, request.Method);
            if (next.Path != "*")
            {
                Assert.AreEqual(next.Path, request.RequestUri!.AbsolutePath);
            }

            Guid? attemptId = null;
            if (request.Method == HttpMethod.Post && request.RequestUri!.AbsolutePath == Path)
            {
                attemptId = (await request.Content!.ReadFromJsonAsync<GrantVolunteerEmailApprovalRequest>(
                    cancellationToken))!.AttemptId;
            }

            Requests.Add((request.Method, request.RequestUri!.AbsolutePath, attemptId));
            return next.Reply(request);
        }
    }
}
