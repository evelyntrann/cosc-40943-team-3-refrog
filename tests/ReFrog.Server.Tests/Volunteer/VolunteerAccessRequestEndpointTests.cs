using System.Data.Common;
using System.Net;
using System.Net.Http.Json;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using ReFrog.Contracts.Api;
using ReFrog.Contracts.IdentityVerification;
using ReFrog.Contracts.Volunteer;
using ReFrog.Server.Features.Authentication.Persistence;
using ReFrog.Server.Features.Info;
using ReFrog.Server.Features.Info.Persistence;
using ReFrog.Server.Features.Volunteer;
using ReFrog.Server.Features.Volunteer.Persistence;
using ReFrog.Server.Tests.Support;

namespace ReFrog.Server.Tests.Volunteer;

[TestClass]
public sealed class VolunteerAccessRequestEndpointTests
{
    private const string Email = "requester@example.test";
    private const string OtherEmail = "other@example.test";
    private const string Path = "/" + VolunteerAccessRequestApi.Path;

    [TestMethod]
    public async Task PendingRequestUsesTrustedAccountEventAndClock()
    {
        await using var fixture = await AffiliationFixture.CreateAsync();
        var account = await fixture.CreateAccountAsync(Email);
        var other = await fixture.CreateAccountAsync(OtherEmail);
        var current = await SeedEventAsync(fixture, 2027);
        var previous = await SeedEventAsync(fixture, 2026, ReFrogEventStatus.Closed);
        await SeedRequestAsync(fixture, other, current, VolunteerRequestStatus.Pending);
        await SeedRequestAsync(fixture, account, previous, VolunteerRequestStatus.Declined);
        using var client = await fixture.SignedInClientAsync(Email);
        var before = await StatusAsync(client);
        Assert.AreEqual(current, before.EventId);
        Assert.IsTrue(before.CanRequest);
        Assert.IsNull(before.CurrentRequest);

        var attempt = Guid.NewGuid();
        using var response = await PostAsync(client, attempt);
        Assert.AreEqual(HttpStatusCode.Created, response.StatusCode);
        var receipt = (await ReadAsync<VolunteerRequestSubmission>(response)).Data!.Receipt!;
        Assert.AreEqual(attempt, receipt.AttemptId);
        Assert.AreEqual(current, receipt.EventId);
        Assert.AreEqual(VolunteerRequestOutcome.Created, receipt.Outcome);
        var request = await fixture.Host.WithAsync<VolDbContext, VolunteerAccessRequest>(db =>
            db.Set<VolunteerAccessRequest>().SingleAsync(row => row.Id == receipt.RequestId));
        Assert.AreEqual(account, request.AccountId);
        Assert.AreEqual(AffiliationFixture.Now, request.RequestedAt);
        Assert.AreEqual(request.RequestedAt, request.StatusChangedAt);
        var after = await StatusAsync(client);
        Assert.AreEqual(VolunteerAccessValues.None, after.VolunteerAccess);
        Assert.AreEqual(VolunteerRequestStatus.Pending, after.CurrentRequest?.Status);
        Assert.AreEqual(receipt.RequestId, after.CurrentRequest?.RequestId);
        Assert.IsFalse(after.CanRequest);
    }

    [TestMethod]
    public async Task ConcurrentAndSequentialSubmissionsReuseThePendingRequest()
    {
        await using var fixture = await AffiliationFixture.CreateAsync();
        await fixture.CreateAccountAsync(Email);
        await SeedEventAsync(fixture, 2027);
        using var client = await fixture.SignedInClientAsync(Email);
        var token = await AffiliationFixture.TokenAsync(client);
        using var first = CreatePost(Guid.NewGuid(), token);
        using var second = CreatePost(Guid.NewGuid(), token);
        var responses = await Task.WhenAll(client.SendAsync(first), client.SendAsync(second));
        using var firstResponse = responses[0];
        using var secondResponse = responses[1];
        CollectionAssert.AreEquivalent(new[] { HttpStatusCode.Created, HttpStatusCode.OK },
            responses.Select(response => response.StatusCode).ToArray());
        var id = (await ReadAsync<VolunteerRequestSubmission>(firstResponse)).Data!.Receipt!.RequestId;
        Assert.AreEqual(id, (await ReadAsync<VolunteerRequestSubmission>(secondResponse)).Data!.Receipt!.RequestId);

        using var later = await PostAsync(client, Guid.NewGuid());
        Assert.AreEqual(HttpStatusCode.OK, later.StatusCode);
        Assert.AreEqual(id, (await ReadAsync<VolunteerRequestSubmission>(later)).Data!.Receipt!.RequestId);
        Assert.AreEqual(1, await RequestCountAsync(fixture));
        Assert.AreEqual(3, await ReceiptCountAsync(fixture));
    }

    [TestMethod]
    public async Task NamedDuplicateRechecksTheOriginalPendingRowAndSavesAReceipt()
    {
        var skipFirstRead = new HideOneLockedRequest();
        await using var fixture = await AffiliationFixture.CreateAsync(services =>
            services.ConfigureDbContext<VolDbContext>((_, options) => options.AddInterceptors(skipFirstRead)));
        var account = await fixture.CreateAccountAsync(Email);
        var selected = await SeedEventAsync(fixture, 2027);
        await SeedRequestAsync(fixture, account, selected, VolunteerRequestStatus.Pending);
        var originalId = await fixture.Host.WithAsync<VolDbContext, Guid>(db =>
            db.Set<VolunteerAccessRequest>().Select(row => row.Id).SingleAsync());
        using var client = await fixture.SignedInClientAsync(Email);

        using var response = await PostAsync(client, Guid.NewGuid());
        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        Assert.IsTrue(skipFirstRead.WasUsed);
        var receipt = (await ReadAsync<VolunteerRequestSubmission>(response)).Data!.Receipt!;
        Assert.AreEqual(originalId, receipt.RequestId);
        Assert.AreEqual(VolunteerRequestOutcome.Existing, receipt.Outcome);
        Assert.AreEqual(1, await RequestCountAsync(fixture));
        Assert.AreEqual(1, await ReceiptCountAsync(fixture));
    }

    [TestMethod]
    public async Task OlderSameEventDeclineStillRefusesButPriorEventDeclineDoesNot()
    {
        await using var fixture = await AffiliationFixture.CreateAsync();
        var account = await fixture.CreateAccountAsync(Email);
        var old = await SeedEventAsync(fixture, 2027);
        await SeedRequestAsync(fixture, account, old, VolunteerRequestStatus.Declined);
        await SeedGenerationAsync(fixture, account, old, 1);
        using var client = await fixture.SignedInClientAsync(Email);

        var status = await StatusAsync(client);
        Assert.IsTrue(status.DeclinedForEvent);
        Assert.IsNull(status.CurrentRequest);
        using var denied = await PostAsync(client, Guid.NewGuid());
        await AssertErrorAsync<VolunteerRequestSubmission>(denied, HttpStatusCode.Conflict, "REQUEST_DECLINED_FOR_EVENT");

        var next = await RollOverAsync(fixture, 2028);
        using var accepted = await PostAsync(client, Guid.NewGuid());
        Assert.AreEqual(HttpStatusCode.Created, accepted.StatusCode);
        Assert.AreEqual(next, (await ReadAsync<VolunteerRequestSubmission>(accepted)).Data!.Receipt!.EventId);
        Assert.AreEqual(2, await RequestCountAsync(fixture));
        Assert.AreEqual(1, await ReceiptCountAsync(fixture));
    }

    [TestMethod]
    public async Task ReceiptRemainsOwnerOnlyAndReplaysAcrossRolloverAndRestriction()
    {
        await using var fixture = await AffiliationFixture.CreateAsync();
        var account = await fixture.CreateAccountAsync(Email);
        await fixture.CreateAccountAsync(OtherEmail);
        var originalEvent = await SeedEventAsync(fixture, 2027);
        using var client = await fixture.SignedInClientAsync(Email);
        var attempt = Guid.NewGuid();
        using var first = await PostAsync(client, attempt);
        Assert.AreEqual(HttpStatusCode.Created, first.StatusCode);
        var original = (await ReadAsync<VolunteerRequestSubmission>(first)).Data!.Receipt;
        await SeedGenerationAsync(fixture, account, originalEvent, 1);
        await RollOverAsync(fixture, 2028);

        using var evidence = await client.GetAsync($"{Path}/attempts/{attempt:D}");
        Assert.AreEqual(original, (await ReadAsync<VolunteerRequestReceipt>(evidence)).Data);
        using var replay = await PostAsync(client, attempt);
        Assert.AreEqual(HttpStatusCode.OK, replay.StatusCode);
        Assert.AreEqual(original, (await ReadAsync<VolunteerRequestSubmission>(replay)).Data!.Receipt);
        Assert.IsNull((await StatusAsync(client)).CurrentRequest);

        using var other = await fixture.SignedInClientAsync(OtherEmail);
        using var unauthorized = await other.GetAsync($"{Path}/attempts/{attempt:D}");
        await AssertErrorAsync<VolunteerRequestReceipt>(unauthorized, HttpStatusCode.NotFound, "NOT_FOUND");
        await fixture.CreateAccountAsync("role-seed@example.test", VolunteerAuthorization.VolunteerRestrictedRole);
        await fixture.WithServicesAsync(async services =>
        {
            var users = services.GetRequiredService<Microsoft.AspNetCore.Identity.UserManager<AuthAccount>>();
            var user = await users.FindByEmailAsync(Email);
            Assert.IsNotNull(user);
            Assert.IsTrue((await users.AddToRoleAsync(user, VolunteerAuthorization.VolunteerRestrictedRole)).Succeeded);
            return true;
        });
        using var restrictedReceipt = await client.GetAsync($"{Path}/attempts/{attempt:D}");
        Assert.AreEqual(original, (await ReadAsync<VolunteerRequestReceipt>(restrictedReceipt)).Data);
        using var refused = await PostAsync(client, Guid.NewGuid());
        await AssertErrorAsync<VolunteerRequestSubmission>(refused, HttpStatusCode.Forbidden, "VOLUNTEER_ACCESS_INACTIVE");
        Assert.AreEqual(1, await RequestCountAsync(fixture));
        Assert.AreEqual(1, await ReceiptCountAsync(fixture));
    }

    [TestMethod]
    public async Task SubmissionHoldsTheCurrentEventSelectorUntilTheReceiptCommits()
    {
        var hold = new PauseAtRequestRead();
        await using var fixture = await AffiliationFixture.CreateAsync(services =>
            services.ConfigureDbContext<VolDbContext>((_, options) => options.AddInterceptors(hold)));
        await fixture.CreateAccountAsync(Email);
        var originalEvent = await SeedEventAsync(fixture, 2027);
        using var client = await fixture.SignedInClientAsync(Email);
        var sending = PostAsync(client, Guid.NewGuid());

        try
        {
            await hold.Reached.Task.WaitAsync(TimeSpan.FromSeconds(15));
            await using var connection = new SqlConnection(fixture.Host.ConnectionString);
            await connection.OpenAsync();
            await using var update = connection.CreateCommand();
            update.CommandText = "SET LOCK_TIMEOUT 500; UPDATE [info].[ReFrogEvents] SET [Status] = 'CLOSED' WHERE [Id] = @id";
            update.Parameters.AddWithValue("@id", originalEvent);
            var blocked = await Assert.ThrowsExactlyAsync<SqlException>(() => update.ExecuteNonQueryAsync());
            Assert.AreEqual(1222, blocked.Number, "Rollover must wait for the coordinated request.");
        }
        finally
        {
            hold.Release.TrySetResult();
        }

        using var response = await sending;
        Assert.AreEqual(HttpStatusCode.Created, response.StatusCode);
        Assert.AreEqual(originalEvent, (await ReadAsync<VolunteerRequestSubmission>(response)).Data!.Receipt!.EventId);
        var next = await RollOverAsync(fixture, 2028);
        using var nextResponse = await PostAsync(client, Guid.NewGuid());
        Assert.AreEqual(HttpStatusCode.Created, nextResponse.StatusCode);
        Assert.AreEqual(next, (await ReadAsync<VolunteerRequestSubmission>(nextResponse)).Data!.Receipt!.EventId);
    }

    [TestMethod]
    public async Task ActiveAndRestrictedAccountsCannotCreateRequests()
    {
        await using var fixture = await AffiliationFixture.CreateAsync();
        await fixture.CreateVolunteerAsync(Email);
        var restricted = await fixture.CreateAccountAsync(OtherEmail, VolunteerAuthorization.VolunteerRestrictedRole);
        var current = await GetEventAsync(fixture);
        await SeedRequestAsync(fixture, restricted, current.Id, VolunteerRequestStatus.Approved);
        using var client = await fixture.SignedInClientAsync(Email);
        using var activeResponse = await PostAsync(client, Guid.NewGuid());
        Assert.AreEqual(HttpStatusCode.OK, activeResponse.StatusCode);
        Assert.AreEqual(VolunteerAccessValues.RoleActive,
            (await ReadAsync<VolunteerRequestSubmission>(activeResponse)).Data!.VolunteerAccess);

        using var restrictedClient = await fixture.SignedInClientAsync(OtherEmail);
        using var refusal = await PostAsync(restrictedClient, Guid.NewGuid());
        await AssertErrorAsync<VolunteerRequestSubmission>(refusal, HttpStatusCode.Forbidden, "VOLUNTEER_ACCESS_INACTIVE");
        Assert.IsNull((await StatusAsync(restrictedClient)).CurrentRequest);
        Assert.AreEqual(1, await RequestCountAsync(fixture));
        Assert.AreEqual(0, await ReceiptCountAsync(fixture));
    }

    [TestMethod]
    public async Task UnexplainedApprovalFailsClosedAndEndedEventKeepsEvidencedApproval()
    {
        await using var fixture = await AffiliationFixture.CreateAsync();
        var approved = await fixture.CreateVolunteerAsync(Email);
        var unexplained = await fixture.CreateAccountAsync(OtherEmail);
        var current = await GetEventAsync(fixture);
        await SeedRequestAsync(fixture, approved, current.Id, VolunteerRequestStatus.Approved);
        await SeedRequestAsync(fixture, unexplained, current.Id, VolunteerRequestStatus.Approved);
        using var unexplainedClient = await fixture.SignedInClientAsync(OtherEmail);
        using var badStatus = await unexplainedClient.GetAsync(Path);
        await AssertErrorAsync<VolunteerRequestStatusResponse>(badStatus,
            HttpStatusCode.ServiceUnavailable, "REQUEST_STATE_UNAVAILABLE");
        using var badPost = await PostAsync(unexplainedClient, Guid.NewGuid());
        await AssertErrorAsync<VolunteerRequestSubmission>(badPost,
            HttpStatusCode.ServiceUnavailable, "REQUEST_STATE_UNAVAILABLE");

        fixture.Clock.Advance(current.VolunteerAccessEndsAt - fixture.Clock.GetUtcNow());
        using var client = await fixture.SignedInClientAsync(Email);
        var ended = await StatusAsync(client);
        Assert.AreEqual(VolunteerAccessValues.None, ended.VolunteerAccess);
        Assert.AreEqual(VolunteerRequestStatus.Approved, ended.HistoricalApproval?.Status);
        Assert.IsNull(ended.CurrentRequest);
        Assert.IsFalse(ended.CanRequest);
        using var expired = await PostAsync(client, Guid.NewGuid());
        await AssertErrorAsync<VolunteerRequestSubmission>(expired, HttpStatusCode.Conflict, "VOLUNTEER_EVENT_ENDED");
        Assert.AreEqual(2, await RequestCountAsync(fixture));
    }

    [TestMethod]
    public async Task OldPendingHistoryRemainsWhenRemovalAdvancesGeneration()
    {
        await using var fixture = await AffiliationFixture.CreateAsync();
        var account = await fixture.CreateAccountAsync(Email);
        var current = await SeedEventAsync(fixture, 2027);
        await SeedRequestAsync(fixture, account, current, VolunteerRequestStatus.Pending);
        await SeedGenerationAsync(fixture, account, current, 1);
        using var client = await fixture.SignedInClientAsync(Email);
        Assert.IsTrue((await StatusAsync(client)).CanRequest);

        using var accepted = await PostAsync(client, Guid.NewGuid());
        Assert.AreEqual(HttpStatusCode.Created, accepted.StatusCode);
        var rows = await fixture.Host.WithAsync<VolDbContext, List<VolunteerAccessRequest>>(db =>
            db.Set<VolunteerAccessRequest>().OrderBy(row => row.Generation).ToListAsync());
        CollectionAssert.AreEqual(new long[] { 0, 1 }, rows.Select(row => row.Generation).ToArray());
        Assert.IsTrue(rows.All(row => row.Status == VolunteerRequestStatus.Pending));
    }

    [TestMethod]
    public async Task EvidencedRoleRemovalShowsHistoryAndAllowsANewGenerationRequest()
    {
        await using var fixture = await AffiliationFixture.CreateAsync();
        var account = await fixture.CreateVolunteerAsync(Email);
        var current = await GetEventAsync(fixture);
        await SeedRequestAsync(fixture, account, current.Id, VolunteerRequestStatus.Approved);
        await fixture.Host.WithAsync<AuthDbContext>(async db =>
        {
            var grant = await db.VolunteerEventAccesses.SingleAsync(row => row.AccountId == account);
            grant.RevokedAt = AffiliationFixture.Now;
            await db.SaveChangesAsync();
        });
        await SeedGenerationAsync(fixture, account, current.Id, 1);
        using var client = await fixture.SignedInClientAsync(Email);
        var status = await StatusAsync(client);
        Assert.AreEqual(VolunteerAccessValues.None, status.VolunteerAccess);
        Assert.AreEqual(VolunteerRequestStatus.Approved, status.HistoricalApproval?.Status);
        Assert.IsTrue(status.CanRequest);
        using var result = await PostAsync(client, Guid.NewGuid());
        Assert.AreEqual(HttpStatusCode.Created, result.StatusCode);
        var after = await StatusAsync(client);
        Assert.AreEqual(VolunteerRequestStatus.Pending, after.CurrentRequest?.Status);
        Assert.AreEqual(status.HistoricalApproval?.RequestId, after.HistoricalApproval?.RequestId);
    }

    [TestMethod]
    public async Task MissingCurrentEventReturnsDistinctUnavailableResult()
    {
        await using var fixture = await AffiliationFixture.CreateAsync();
        await fixture.CreateAccountAsync(Email);
        using var client = await fixture.SignedInClientAsync(Email);
        using var get = await client.GetAsync(Path);
        await AssertErrorAsync<VolunteerRequestStatusResponse>(get, HttpStatusCode.ServiceUnavailable, "VOLUNTEER_EVENT_UNAVAILABLE");
        using var post = await PostAsync(client, Guid.NewGuid());
        await AssertErrorAsync<VolunteerRequestSubmission>(post, HttpStatusCode.ServiceUnavailable, "VOLUNTEER_EVENT_UNAVAILABLE");
        Assert.AreEqual(0, await RequestCountAsync(fixture));
    }

    [TestMethod]
    public async Task InvalidAuthenticationProofAndBodyCannotWriteOrSelectScope()
    {
        await using var fixture = await AffiliationFixture.CreateAsync();
        await fixture.CreateAccountAsync(Email);
        await SeedEventAsync(fixture, 2027);
        using var anonymous = fixture.Host.CreateClient();
        using var get = await anonymous.GetAsync(Path);
        Assert.AreEqual(HttpStatusCode.Unauthorized, get.StatusCode);
        using var post = await anonymous.PostAsync(Path, null);
        Assert.AreEqual(HttpStatusCode.Unauthorized, post.StatusCode);

        using var client = await fixture.SignedInClientAsync(Email);
        using var badProof = await client.PostAsync(Path, null);
        await AssertErrorAsync<VolunteerRequestSubmission>(badProof, HttpStatusCode.BadRequest, "ANTIFORGERY_INVALID");
        var token = await AffiliationFixture.TokenAsync(client);
        using var badBody = CreatePost(Guid.NewGuid(), token);
        badBody.Content = JsonContent.Create(new { accountId = Guid.NewGuid(), eventId = Guid.NewGuid(), status = "APPROVED" });
        using var rejected = await client.SendAsync(badBody);
        await AssertErrorAsync<VolunteerRequestSubmission>(rejected, HttpStatusCode.UnprocessableEntity, "VALIDATION_FAILED");
        Assert.AreEqual(0, await RequestCountAsync(fixture));
        Assert.AreEqual(0, await ReceiptCountAsync(fixture));
    }

    [TestMethod]
    public async Task AccessAndRequestReadFailuresDoNotLookLikeNoRequest()
    {
        await using var fixture = await AffiliationFixture.CreateAsync();
        await fixture.CreateAccountAsync(Email);
        await SeedEventAsync(fixture, 2027);
        using var client = await fixture.SignedInClientAsync(Email);
        await fixture.Host.WithAsync<VolDbContext>(db => db.Database.ExecuteSqlRawAsync(
            "EXEC sp_rename N'vol.VolunteerAccessRequests', N'UnreadableRequests'"));
        using var readFailure = await client.GetAsync(Path);
        await AssertErrorAsync<VolunteerRequestStatusResponse>(readFailure,
            HttpStatusCode.ServiceUnavailable, "REQUEST_STATUS_UNAVAILABLE");
        await fixture.Host.WithAsync<VolDbContext>(db => db.Database.ExecuteSqlRawAsync(
            "EXEC sp_rename N'vol.UnreadableRequests', N'VolunteerAccessRequests'"));
        await fixture.Host.WithAsync<AuthDbContext>(db => db.Database.ExecuteSqlRawAsync(
            "EXEC sp_rename N'dbo.VolunteerEventAccesses', N'UnreadableAccesses'"));
        using var accessFailure = await client.GetAsync(Path);
        await AssertErrorAsync<VolunteerRequestStatusResponse>(accessFailure,
            HttpStatusCode.ServiceUnavailable, "ACCESS_UNAVAILABLE");
        Assert.AreEqual(0, await RequestCountAsync(fixture));
    }

    [TestMethod]
    public async Task FailedReceiptWriteRollsBackTheRequestAndCanBeRetried()
    {
        await using var fixture = await AffiliationFixture.CreateAsync();
        await fixture.CreateAccountAsync(Email);
        await SeedEventAsync(fixture, 2027);
        await fixture.Host.WithAsync<VolDbContext>(db => db.Database.ExecuteSqlRawAsync("""
            CREATE TRIGGER vol.FailRequestReceipt ON vol.VolunteerAccessAttempts INSTEAD OF INSERT
            AS THROW 51000, 'Synthetic receipt write failure', 1;
            """));
        using var client = await fixture.SignedInClientAsync(Email);
        var attempt = Guid.NewGuid();
        using var failed = await PostAsync(client, attempt);
        await AssertErrorAsync<VolunteerRequestSubmission>(failed, HttpStatusCode.ServiceUnavailable, "REQUEST_NOT_RECORDED");
        Assert.AreEqual(0, await RequestCountAsync(fixture));
        Assert.AreEqual(0, await ReceiptCountAsync(fixture));
        Assert.IsTrue(fixture.Logs.Messages.Any(message => message.Contains("VolunteerRequestPersistenceFailure", StringComparison.Ordinal)));
        Assert.IsFalse(fixture.Logs.Messages.Any(message => message.Contains("Synthetic receipt write failure", StringComparison.Ordinal)));
        await fixture.Host.WithAsync<VolDbContext>(db => db.Database.ExecuteSqlRawAsync("DROP TRIGGER vol.FailRequestReceipt"));
        using var retry = await PostAsync(client, attempt);
        Assert.AreEqual(HttpStatusCode.Created, retry.StatusCode);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public async Task UnknownCommitOutcomeIsVerifiedOnlyThroughTheReceipt(bool commit)
    {
        await using var fixture = await AffiliationFixture.CreateAsync(services =>
            services.ConfigureDbContext<VolDbContext>((_, options) => options.AddInterceptors(new LoseCommitReply(commit))));
        await fixture.CreateAccountAsync(Email);
        await SeedEventAsync(fixture, 2027);
        using var client = await fixture.SignedInClientAsync(Email);
        var attempt = Guid.NewGuid();
        using var failed = await PostAsync(client, attempt);
        await AssertErrorAsync<VolunteerRequestSubmission>(failed, HttpStatusCode.ServiceUnavailable, "REQUEST_OUTCOME_UNKNOWN");

        using var recovered = await client.GetAsync($"{Path}/attempts/{attempt:D}");
        Assert.AreEqual(commit ? HttpStatusCode.OK : HttpStatusCode.NotFound, recovered.StatusCode);
        Assert.AreEqual(commit ? 1 : 0, await RequestCountAsync(fixture));
        Assert.AreEqual(commit ? 1 : 0, await ReceiptCountAsync(fixture));
    }

    private static async Task<Guid> RollOverAsync(AffiliationFixture fixture, int year)
    {
        await fixture.Host.WithAsync<InfoDbContext>(async db =>
        {
            var current = await db.Events.SingleAsync(row => row.Status == ReFrogEventStatus.Active);
            current.Status = ReFrogEventStatus.Closed;
            await db.SaveChangesAsync();
        });
        return await SeedEventAsync(fixture, year);
    }

    private static async Task<Guid> SeedEventAsync(AffiliationFixture fixture, int year, string status = ReFrogEventStatus.Active)
    {
        var id = Guid.NewGuid();
        await fixture.Host.WithAsync<InfoDbContext>(db =>
        {
            db.Events.Add(new ReFrogEvent
            {
                Id = id,
                EventYear = year,
                StartDate = new DateOnly(year, 4, 25),
                EndDate = new DateOnly(year, 5, 4),
                DailyOperatingHoursDescription = "Test hours",
                CampusOverview = "Test location",
                Status = status,
            });
            return db.SaveChangesAsync();
        });
        return id;
    }

    private static Task SeedRequestAsync(AffiliationFixture fixture, Guid accountId, Guid eventId, string status) =>
        fixture.Host.WithAsync<VolDbContext>(db =>
        {
            db.Set<VolunteerAccessRequest>().Add(new VolunteerAccessRequest
            {
                Id = Guid.NewGuid(),
                AccountId = accountId,
                EventId = eventId,
                Status = status,
                RequestedAt = AffiliationFixture.Now,
                StatusChangedAt = AffiliationFixture.Now,
            });
            return db.SaveChangesAsync();
        });

    private static Task SeedGenerationAsync(AffiliationFixture fixture, Guid accountId, Guid eventId, long generation) =>
        fixture.Host.WithAsync<AuthDbContext>(db =>
        {
            db.VolunteerEventAccesses.Add(new VolunteerEventAccess
            {
                AccountId = accountId,
                EventId = eventId,
                Generation = generation,
            });
            return db.SaveChangesAsync();
        });

    private static async Task<ConfiguredEvent> GetEventAsync(AffiliationFixture fixture) =>
        (await fixture.WithServicesAsync(services =>
            services.GetRequiredService<EventConfigService>().GetCurrentEventAsync(CancellationToken.None)))!;

    private static Task<int> RequestCountAsync(AffiliationFixture fixture) =>
        fixture.Host.WithAsync<VolDbContext, int>(db => db.Set<VolunteerAccessRequest>().CountAsync());

    private static Task<int> ReceiptCountAsync(AffiliationFixture fixture) =>
        fixture.Host.WithAsync<VolDbContext, int>(db => db.Set<VolunteerAccessAttempt>().CountAsync());

    private static async Task<HttpResponseMessage> PostAsync(HttpClient client, Guid attempt)
    {
        using var request = CreatePost(attempt, await AffiliationFixture.TokenAsync(client));
        return await client.SendAsync(request);
    }

    private static HttpRequestMessage CreatePost(Guid attempt, string antiforgery)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, Path);
        request.Headers.Add("RequestVerificationToken", antiforgery);
        request.Headers.Add(VolunteerAccessRequestApi.AttemptHeader, attempt.ToString("D"));
        return request;
    }

    private static async Task<VolunteerRequestStatusResponse> StatusAsync(HttpClient client)
    {
        using var response = await client.GetAsync(Path);
        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        return (await ReadAsync<VolunteerRequestStatusResponse>(response)).Data!;
    }

    private static async Task<ApiResponse<T>> ReadAsync<T>(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<ApiResponse<T>>())!;

    private static async Task AssertErrorAsync<T>(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        Assert.AreEqual(status, response.StatusCode);
        Assert.AreEqual(code, (await ReadAsync<T>(response)).Error?.Code);
    }

    private sealed class LoseCommitReply(bool commit) : SaveChangesInterceptor
    {
        public override async ValueTask<int> SavedChangesAsync(
            SaveChangesCompletedEventData eventData, int result, CancellationToken cancellationToken = default)
        {
            if (eventData.Context is VolDbContext db && db.ChangeTracker.Entries<VolunteerAccessAttempt>().Any() &&
                db.Database.CurrentTransaction?.GetDbTransaction() is DbTransaction transaction)
            {
                if (commit)
                {
                    await transaction.CommitAsync(cancellationToken);
                }
                else
                {
                    await transaction.RollbackAsync(cancellationToken);
                }
            }
            return result;
        }
    }

    private sealed class HideOneLockedRequest : DbCommandInterceptor
    {
        private int used;

        public bool WasUsed => used != 0;

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command,
            CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("WITH (UPDLOCK, HOLDLOCK, INDEX([UQ_VolunteerAccessRequest_Account_Event_Generation]))",
                StringComparison.Ordinal) && Interlocked.Exchange(ref used, 1) == 0)
            {
                command.CommandText = command.CommandText.Replace("WHERE [AccountId]", "WHERE 1 = 0 AND [AccountId]",
                    StringComparison.Ordinal);
            }

            return ValueTask.FromResult(result);
        }
    }

    private sealed class PauseAtRequestRead : DbCommandInterceptor
    {
        private int used;

        public TaskCompletionSource Reached { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public override async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command,
            CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("WITH (UPDLOCK, HOLDLOCK, INDEX([UQ_VolunteerAccessRequest_Account_Event_Generation]))",
                StringComparison.Ordinal) && Interlocked.Exchange(ref used, 1) == 0)
            {
                Reached.TrySetResult();
                await Release.Task.WaitAsync(cancellationToken);
            }

            return result;
        }
    }
}
