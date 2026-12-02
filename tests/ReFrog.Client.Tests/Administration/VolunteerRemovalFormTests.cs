using System.Net;
using System.Net.Http.Json;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using ReFrog.Client.Features.Administration;
using ReFrog.Contracts.Administration;
using ReFrog.Contracts.Api;
using ReFrog.Contracts.Authentication;
using static ReFrog.Contracts.Administration.VolunteerAccessRemovalApi;

namespace ReFrog.Client.Tests.Administration;

[TestClass]
public sealed class VolunteerRemovalFormTests
{
    [TestMethod]
    public void AdministratorCanSelectAndConfirmRoleRemovalOnThePage()
    {
        using var server = new RemovalServer();
        using var client = server.Client();
        using var context = new BunitContext();
        context.Services.AddSingleton(client);
        var page = context.Render<VolunteerRemovalPage>();
        page.WaitForAssertion(() => Assert.HasCount(1, page.FindAll("li button")));
        page.Find("li button").Click();
        page.WaitForAssertion(() => Assert.HasCount(2, page.FindAll("input[type=radio]")));
        page.Find($"input[value={RemoveRole}]").Change(RemoveRole);
        page.Find("button.button-primary").Click();
        page.WaitForAssertion(() => Assert.Contains("Volunteer access removed.", page.Find("[role=status]").TextContent));
        Assert.AreEqual(RemoveRole, server.Posts.Single().Choice);
    }

    [TestMethod]
    public async Task CancelSendsNoWrite()
    {
        using var server = new RemovalServer();
        using var client = server.Client();
        var form = new VolunteerRemovalForm(client);
        await form.LoadAsync();
        await form.SelectAsync(server.Target);
        form.Choice = RemoveRole;
        form.Cancel();

        Assert.IsNull(form.Context);
        Assert.HasCount(0, server.Posts);
    }

    [TestMethod]
    [DataRow(RemoveRole, false)]
    [DataRow(RemoveRoleAndRestrict, false)]
    [DataRow(RevokeApproval, true)]
    public async Task FormConfirmsAllThreeChoices(string choice, bool approval)
    {
        using var server = new RemovalServer(approval);
        using var client = server.Client();
        var form = new VolunteerRemovalForm(client);
        await form.LoadAsync();
        await form.SelectAsync(server.Target);
        form.Choice = choice;
        await form.ConfirmAsync();

        Assert.AreEqual(choice, server.Posts.Single().Choice);
        Assert.IsNull(form.Context);
        Assert.IsNull(form.Error);
        Assert.AreEqual(approval ? "Email approval revoked." :
            choice == RemoveRoleAndRestrict ? "Volunteer access removed. The account is restricted." :
            "Volunteer access removed.", form.Message);
    }

    [TestMethod]
    public async Task MissingEvidencePreservesUncertaintyAndRecoversByTheOriginalId()
    {
        using var server = new RemovalServer { Drop = true };
        using var client = server.Client();
        var form = new VolunteerRemovalForm(client);
        await form.SelectAsync(server.Target);
        form.Choice = RemoveRole;
        await form.ConfirmAsync();

        var posted = server.Posts.Single();
        Assert.IsTrue(form.Uncertain);
        Assert.AreEqual(posted, form.Attempt);
        Assert.IsNull(form.Message);
        server.Evidence = true;
        await form.RecoverAsync();

        Assert.IsFalse(form.Uncertain);
        Assert.HasCount(1, server.Posts);
        CollectionAssert.AreEqual(new[] { posted.AttemptId, posted.AttemptId }, server.Lookups);
        Assert.AreEqual("Volunteer access removed.", form.Message);
    }

    private sealed class RemovalServer(bool approval = false) : HttpMessageHandler
    {
        private readonly Guid eventId = Guid.NewGuid();
        public VolunteerRemovalTarget Target { get; } =
            new(approval ? EmailApproval : Account, Guid.NewGuid(), "volunteer@example.test");
        public List<VolunteerRemovalRequest> Posts { get; } = [];
        public List<Guid> Lookups { get; } = [];
        public bool Drop { get; init; }
        public bool Evidence { get; set; }

        public HttpClient Client() => new(this, disposeHandler: false) { BaseAddress = new Uri("https://localhost/") };

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = request.RequestUri!.AbsolutePath;
            if (path == "/" + VolunteerAccessRemovalApi.Path + "/targets")
            {
                return Reply(new[] { Target });
            }
            if (path.EndsWith("/context", StringComparison.Ordinal))
            {
                return Reply(new VolunteerRemovalContext(eventId, Target.TargetKind, Target.TargetId, Target.Label,
                    approval ? VolunteerEmailApprovalDisposition.Outstanding : "ROLE_ACTIVE", approval ? null : false,
                    approval ? [RevokeApproval] : [RemoveRole, RemoveRoleAndRestrict], "protected-context"));
            }
            if (path == "/api/v1/auth/antiforgery")
            {
                return Reply(new AntiforgeryTokenResponse("test-only"));
            }
            if (request.Method == HttpMethod.Post)
            {
                Assert.IsTrue(request.Headers.Contains("RequestVerificationToken"));
                var attempt = await request.Content!.ReadFromJsonAsync<VolunteerRemovalRequest>(cancellationToken);
                Assert.IsNotNull(attempt);
                Posts.Add(attempt);
                return Drop ? throw new HttpRequestException("Controlled lost response") : Reply(Result(attempt));
            }
            Lookups.Add(Guid.Parse(path.Split('/').Last()));
            return Evidence ? Reply(Result(Posts.Single())) : new HttpResponseMessage(HttpStatusCode.NotFound)
            {
                Content = JsonContent.Create(ApiResponse.Failure<VolunteerRemovalResult>(
                    new ApiError(ApiErrorCategory.Validation, "NOT_FOUND", "No saved attempt."))),
            };
        }

        private VolunteerRemovalResult Result(VolunteerRemovalRequest request) =>
            new(request.AttemptId, eventId, Target.TargetKind, Target.TargetId, request.Choice!, Removed,
                approval ? null : request.Choice == RemoveRoleAndRestrict);

        private static HttpResponseMessage Reply<T>(T data) =>
            new(HttpStatusCode.OK) { Content = JsonContent.Create(ApiResponse.Success(data)) };
    }
}
