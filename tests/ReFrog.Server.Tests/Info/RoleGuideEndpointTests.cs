using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using ReFrog.Contracts.Api;
using ReFrog.Contracts.Info;
using ReFrog.Server.Features.Info;
using ReFrog.Server.Features.Info.Persistence;
using ReFrog.Server.Features.Volunteer;
using ReFrog.Server.Tests.Support;

namespace ReFrog.Server.Tests.Info;

[TestClass]
public sealed class RoleGuideEndpointTests
{
    private const string Route = "/api/v1/info/guides";
    private static readonly string[] Roles = ["DONOR", "SHOPPER", "VOLUNTEER"];

    [TestMethod]
    public async Task DefaultsToDonorAndFiltersEveryRoleToTheActiveEvent()
    {
        await using var host = await SqlTestHost.CreateAsync(DateTimeOffset.UnixEpoch);
        var active = RoleGuidePersistenceTests.SampleEvent();
        var past = RoleGuidePersistenceTests.SampleEvent(ReFrogEventStatus.Closed);
        await host.WithAsync<InfoDbContext>(async db =>
        {
            db.Events.AddRange(active, past);
            foreach (var role in Roles)
            {
                db.Guidelines.Add(RoleGuidePersistenceTests.SampleGuide(active.Id, role));
                var old = RoleGuidePersistenceTests.SampleGuide(past.Id, role);
                old.Title = "Past guide must not appear";
                db.Guidelines.Add(old);
            }

            await db.SaveChangesAsync();
        });
        using var client = host.CreateClient();
        foreach (var role in new[] { "DONOR", "SHOPPER", "VOLUNTEER", "" })
        {
            var body = await client.GetFromJsonAsync<ApiResponse<RoleGuideResponse>>(
                new Uri(Route + (role.Length == 0 ? "" : $"?role={role}"), UriKind.Relative));
            var expected = role.Length == 0 ? "DONOR" : role;
            Assert.IsNull(body?.Error);
            Assert.IsTrue(body!.Data!.HasActiveEvent);
            Assert.AreEqual(expected, body.Data.Guide?.Role);
            Assert.AreEqual($"Sample {expected}", body.Data.Guide?.Title);
            Assert.AreEqual("Sample instructions", body.Data.Guide?.InstructionalSteps[0].Body);
            Assert.AreEqual("Sample rules", body.Data.Guide?.RulesSummary);
            Assert.AreEqual("Sample answer", body.Data.Guide?.Faqs[0].Answer);
        }
    }

    [TestMethod]
    [DataRow("NONE")]
    [DataRow("PLANNED")]
    [DataRow("CLOSED")]
    [DataRow("ARCHIVED")]
    [DataRow("ACTIVE")]
    public async Task EmptyResultsDistinguishOffSeasonFromMissingGuide(string status)
    {
        await using var host = await SqlTestHost.CreateAsync(DateTimeOffset.UnixEpoch);
        if (status != "NONE")
        {
            await host.WithAsync<InfoDbContext>(async db =>
            {
                var season = RoleGuidePersistenceTests.SampleEvent(status);
                db.Events.Add(season);
                if (status != "ACTIVE")
                {
                    db.Guidelines.Add(RoleGuidePersistenceTests.SampleGuide(season.Id));
                }

                await db.SaveChangesAsync();
            });
        }

        using var client = host.CreateClient();
        var body = await client.GetFromJsonAsync<ApiResponse<RoleGuideResponse>>(new Uri(Route, UriKind.Relative));
        Assert.IsNull(body?.Error);
        Assert.AreEqual(status == "ACTIVE", body!.Data!.HasActiveEvent);
        Assert.IsNull(body.Data.Guide);
    }

    [TestMethod]
    [DataRow("?role=")]
    [DataRow("?role=ALL")]
    [DataRow("?role=donor")]
    [DataRow("?role=OTHER")]
    [DataRow("?role=DONOR&role=SHOPPER")]
    public async Task InvalidRolesReturnFieldErrorsBeforeTheStoreIsRead(string query)
    {
        await using var factory = Factory(new BrokenStore());
        using var client = Client(factory);
        using var response = await client.GetAsync(new Uri(Route + query, UriKind.Relative));
        Assert.AreEqual(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<ApiResponse<RoleGuideResponse>>();
        Assert.IsNull(body?.Data);
        Assert.AreEqual(ApiErrorCategory.Validation, body?.Error?.Category);
        Assert.AreEqual("VALIDATION_ERROR", body?.Error?.Code);
        Assert.IsTrue(body?.Error?.Fields?.ContainsKey("role"));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task StoreOrContentFailureReturnsSafeSharedUnexpectedError(bool malformedContent)
    {
        using var logs = new AffiliationFixture.CapturingLoggerProvider();
        await using var factory = Factory(malformedContent ? new MalformedStore() : new BrokenStore(),
            services => services.AddSingleton<ILoggerProvider>(logs));
        using var client = Client(factory);
        using var response = await client.GetAsync(new Uri(Route, UriKind.Relative));
        Assert.AreEqual(HttpStatusCode.InternalServerError, response.StatusCode);
        var json = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("Private sample failure", json);
        var body = await response.Content.ReadFromJsonAsync<ApiResponse<RoleGuideResponse>>();
        Assert.IsNull(body?.Data);
        Assert.AreEqual("UNEXPECTED_ERROR", body?.Error?.Code);
        Assert.AreEqual(ApiErrorCategory.Unexpected, body?.Error?.Category);
        var diagnostics = string.Join('\n', logs.Messages);
        StringAssert.Contains(diagnostics, "RoleGuideReadFailure");
        StringAssert.Contains(diagnostics, "trace ");
        Assert.DoesNotContain("Private sample failure", diagnostics);
    }

    [TestMethod]
    public async Task AnonymousAccessOverridesFallbackAuthorization()
    {
        await using var factory = Factory(new EmptyStore(), services =>
            services.AddAuthorizationBuilder().SetFallbackPolicy(
                new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build()));
        using var client = Client(factory);
        using var control = await client.GetAsync(new Uri("/api/v1/not-a-route", UriKind.Relative));
        Assert.AreNotEqual(HttpStatusCode.OK, control.StatusCode);
        Assert.AreNotEqual(HttpStatusCode.NotFound, control.StatusCode);
        using var response = await client.GetAsync(new Uri(Route, UriKind.Relative));
        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
    }

    [TestMethod]
    public async Task RestrictedAccountCanStillReadPublicGuides()
    {
        await using var fixture = await AffiliationFixture.CreateAsync();
        await fixture.CreateAccountAsync("guide-restricted@example.org", VolunteerAuthorization.VolunteerRestrictedRole);
        using var client = await fixture.SignedInClientAsync("guide-restricted@example.org");
        using var response = await client.GetAsync(new Uri(Route, UriKind.Relative));
        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        Assert.IsNull((await response.Content.ReadFromJsonAsync<ApiResponse<RoleGuideResponse>>())?.Error);
    }

    private static WebApplicationFactory<Program> Factory(IRoleGuideStore store, Action<IServiceCollection>? more = null) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(host => host.ConfigureServices(services =>
        {
            services.RemoveAll<IRoleGuideStore>();
            services.AddSingleton(store);
            more?.Invoke(services);
        }));

    private static HttpClient Client(WebApplicationFactory<Program> factory) => factory.CreateClient(
        new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost/"), AllowAutoRedirect = false });

    private sealed class EmptyStore : IRoleGuideStore
    {
        public Task<RoleGuideRead> FindActiveGuideAsync(string role, CancellationToken cancellationToken) =>
            Task.FromResult(new RoleGuideRead(false, null));
    }

    private sealed class BrokenStore : IRoleGuideStore
    {
        public Task<RoleGuideRead> FindActiveGuideAsync(string role, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("Private sample failure");
    }

    private sealed class MalformedStore : IRoleGuideStore
    {
        public Task<RoleGuideRead> FindActiveGuideAsync(string role, CancellationToken cancellationToken) =>
            Task.FromResult(new RoleGuideRead(true, new StoredRoleGuide(role, "Sample title", "Sample summary",
                "not-json", "Sample rules", "[]")));
    }
}
