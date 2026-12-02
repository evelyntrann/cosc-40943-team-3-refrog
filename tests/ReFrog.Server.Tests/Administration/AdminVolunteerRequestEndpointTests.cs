using System.Data.Common;
using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using ReFrog.Contracts.Administration;
using ReFrog.Contracts.Api;
using ReFrog.Contracts.IdentityVerification;
using ReFrog.Contracts.Volunteer;
using ReFrog.Server.Features.Administration;
using ReFrog.Server.Features.Administration.Persistence;
using ReFrog.Server.Features.Authentication;
using ReFrog.Server.Features.Authentication.Persistence;
using ReFrog.Server.Features.Info.Persistence;
using ReFrog.Server.Features.Volunteer;
using ReFrog.Server.Features.Volunteer.Persistence;
using ReFrog.Server.Persistence;
using ReFrog.Server.Tests.Support;

namespace ReFrog.Server.Tests.Administration;

// UC-ADM-review-volunteer-request and the ADM.md decision and recovery test rows.
[TestClass]
public sealed class AdminVolunteerRequestEndpointTests
{
    private const string Admin = "request-admin@example.test";
    private const string Volunteer = "request-volunteer@example.test";
    private const string Path = "/" + VolunteerRequestReviewApi.Path;

    [TestMethod]
    public async Task AdministratorListsAndReadsTheSelectedPendingRequest()
    {
        await using var fixture = await AdminShiftFixture.CreateAsync();
        await fixture.CreateAccountAsync(Admin, true);
        var account = await fixture.CreateAccountAsync(Volunteer, false);
        var requestId = await SeedRequestAsync(fixture, account, fixture.EventId);
        using var client = await fixture.SignedInClientAsync(Admin);

        using var listResponse = await client.GetAsync(Path);
        Assert.AreEqual(HttpStatusCode.OK, listResponse.StatusCode);
        var list = (await ReadAsync<VolunteerRequestReviewList>(listResponse)).Data!;
        Assert.AreEqual(fixture.EventId, list.EventId);
        Assert.AreEqual(2027, list.EventYear);
        Assert.HasCount(1, list.Requests);
        Assert.AreEqual(requestId, list.Requests[0].RequestId);
        Assert.AreEqual(Volunteer, list.Requests[0].AccountEmail);

        using var detailResponse = await client.GetAsync($"{Path}/{requestId:D}");
        Assert.AreEqual(HttpStatusCode.OK, detailResponse.StatusCode);
        var detail = (await ReadAsync<VolunteerRequestReviewDetail>(detailResponse)).Data!;
        Assert.AreEqual(requestId, detail.RequestId);
        Assert.AreEqual(Volunteer, detail.AccountEmail);
        Assert.AreEqual(VolunteerRequestStatus.Pending, detail.Status);
        Assert.AreEqual(VolunteerAccessValues.None, detail.VolunteerAccess);
        Assert.IsTrue(detail.CanDecide);
    }

    [TestMethod]
    public async Task EmptyListAndAuthorizationRefusalsReturnNoRequestData()
    {
        await using var fixture = await AdminShiftFixture.CreateAsync();
        await fixture.CreateAccountAsync(Admin, true);
        await fixture.CreateAccountAsync(Volunteer, false);
        using var admin = await fixture.SignedInClientAsync(Admin);
        using var ordinary = await fixture.SignedInClientAsync(Volunteer);
        using var anonymous = fixture.Host.CreateClient();

        using var empty = await admin.GetAsync(Path);
        Assert.IsEmpty((await ReadAsync<VolunteerRequestReviewList>(empty)).Data!.Requests);

        foreach (var (client, status, code) in new[]
                 {
                     (anonymous, HttpStatusCode.Unauthorized, "AUTHENTICATION_REQUIRED"),
                     (ordinary, HttpStatusCode.Forbidden, "ADMINISTRATOR_REQUIRED"),
                 })
        {
            using var list = await client.GetAsync(Path);
            await AssertErrorAsync<VolunteerRequestReviewList>(list, status, code);
            using var detail = await client.GetAsync($"{Path}/{Guid.NewGuid():D}");
            await AssertErrorAsync<VolunteerRequestReviewDetail>(detail, status, code);
            using var decision = await client.PostAsJsonAsync(
                new Uri(Path + "/" + Guid.NewGuid().ToString("D") + "/decision", UriKind.Relative),
                new VolunteerRequestDecisionRequest(VolunteerRequestDecision.Approve));
            await AssertErrorAsync<VolunteerRequestReviewDetail>(decision, status, code);
        }
        using var missing = await admin.GetAsync(new Uri(Path + "/" + Guid.NewGuid().ToString("D"), UriKind.Relative));
        await AssertErrorAsync<VolunteerRequestReviewDetail>(missing, HttpStatusCode.NotFound, "NOT_FOUND");
    }

    [TestMethod]
    public async Task DeclineCommitsOneDecisionAndAuditWithoutChangingAuth()
    {
        var email = new AffiliationFixture.CaptureEmailSender();
        await using var fixture = await CreateWithEmailCaptureAsync(email);
        var actor = await fixture.CreateAccountAsync(Admin, true);
        var account = await fixture.CreateAccountAsync(Volunteer, false);
        var requestId = await SeedRequestAsync(fixture, account, fixture.EventId);
        var shift = await fixture.SeedShiftAsync();
        await fixture.SeedAssignmentAsync(shift.Id, account, AssignmentStatus.Pending);
        using var client = await fixture.SignedInClientAsync(Admin);

        using var response = await DecideAsync(client, requestId, VolunteerRequestDecision.Decline);
        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        var detail = (await ReadAsync<VolunteerRequestReviewDetail>(response)).Data!;
        Assert.AreEqual(VolunteerRequestStatus.Declined, detail.Status);
        Assert.AreEqual(VolunteerAccessValues.None, detail.VolunteerAccess);
        Assert.IsFalse(detail.CanDecide);

        var saved = await RequestAsync(fixture, requestId);
        Assert.AreEqual(VolunteerRequestStatus.Declined, saved.Status);
        var audits = await fixture.AuditAsync();
        Assert.HasCount(1, audits);
        Assert.AreEqual(actor, audits[0].ActorAccountId);
        Assert.AreEqual("VOLUNTEER_REQUEST_DECLINED", audits[0].Action);
        Assert.AreEqual(requestId.ToString(), audits[0].TargetId);
        Assert.AreEqual(0, await fixture.Host.WithAsync<AuthDbContext, int>(db =>
            db.VolunteerEventAccesses.CountAsync(row => row.AccountId == account)));
        Assert.AreEqual(AssignmentStatus.Pending, (await fixture.AssignmentsAsync(shift.Id)).Single().Status);
        Assert.AreEqual(0, email.Count);

        using var repeat = await DecideAsync(client, requestId, VolunteerRequestDecision.Decline);
        Assert.AreEqual(HttpStatusCode.OK, repeat.StatusCode);
        Assert.HasCount(1, await fixture.AuditAsync());
    }

    [TestMethod]
    public async Task InvalidProofInvalidChoiceAndRestrictedApprovalWriteNothing()
    {
        await using var fixture = await AdminShiftFixture.CreateAsync();
        await fixture.CreateAccountAsync(Admin, true);
        var account = await fixture.CreateAccountAsync(Volunteer, false, VolunteerAuthorization.VolunteerRestrictedRole);
        var requestId = await SeedRequestAsync(fixture, account, fixture.EventId);
        using var client = await fixture.SignedInClientAsync(Admin);

        using var noProof = await client.PostAsJsonAsync(
            $"{Path}/{requestId:D}/decision", new VolunteerRequestDecisionRequest(VolunteerRequestDecision.Decline));
        await AssertErrorAsync<VolunteerRequestReviewDetail>(noProof, HttpStatusCode.BadRequest, "ANTIFORGERY_INVALID");

        using var invalid = await DecideAsync(client, requestId, "DELETE");
        await AssertErrorAsync<VolunteerRequestReviewDetail>(invalid, HttpStatusCode.UnprocessableEntity, "VALIDATION_FAILED");

        using var blocked = await DecideAsync(client, requestId, VolunteerRequestDecision.Approve);
        await AssertErrorAsync<VolunteerRequestReviewDetail>(
            blocked, HttpStatusCode.Conflict, "VOLUNTEER_ACCESS_INACTIVE");

        Assert.AreEqual(VolunteerRequestStatus.Pending, (await RequestAsync(fixture, requestId)).Status);
        Assert.IsEmpty(await fixture.AuditAsync());
    }

    [TestMethod]
    public async Task OldGenerationAndPriorEventRequestsRemainReadOnlyByOriginalId()
    {
        await using var fixture = await AdminShiftFixture.CreateAsync();
        await fixture.CreateAccountAsync(Admin, true);
        var account = await fixture.CreateAccountAsync(Volunteer, false);
        var requestId = await SeedRequestAsync(fixture, account, fixture.EventId);
        await fixture.Host.WithAsync<AuthDbContext>(db =>
        {
            db.VolunteerEventAccesses.Add(new VolunteerEventAccess
            {
                AccountId = account,
                EventId = fixture.EventId,
                Generation = 1,
            });
            return db.SaveChangesAsync();
        });
        using var client = await fixture.SignedInClientAsync(Admin);

        Assert.IsEmpty((await ReadAsync<VolunteerRequestReviewList>(await client.GetAsync(Path))).Data!.Requests);
        var oldGeneration = (await ReadAsync<VolunteerRequestReviewDetail>(
            await client.GetAsync($"{Path}/{requestId:D}"))).Data!;
        Assert.IsFalse(oldGeneration.CanDecide);
        using var stale = await DecideAsync(client, requestId, VolunteerRequestDecision.Approve);
        await AssertErrorAsync<VolunteerRequestReviewDetail>(stale, HttpStatusCode.NotFound, "NOT_FOUND");
        Assert.IsEmpty(await fixture.AuditAsync());

        await fixture.Host.WithAsync<ReFrog.Server.Features.Info.Persistence.InfoDbContext>(async db =>
        {
            var current = await db.Events.SingleAsync(row => row.Id == fixture.EventId);
            current.Status = ReFrog.Server.Features.Info.Persistence.ReFrogEventStatus.Closed;
            await db.SaveChangesAsync();
        });
        var prior = (await ReadAsync<VolunteerRequestReviewDetail>(
            await client.GetAsync($"{Path}/{requestId:D}"))).Data!;
        Assert.AreEqual(fixture.EventId, prior.EventId);
        Assert.AreEqual(VolunteerRequestStatus.Pending, prior.Status);
        Assert.IsNull(prior.AccountEmail);
        Assert.IsNull(prior.VolunteerAccess);
        Assert.IsFalse(prior.CanDecide);
    }

    [TestMethod]
    public async Task AuditFailureRollsBackTheDecisionAndAllowsRetry()
    {
        var failing = new SwitchableAuditLog();
        await using var fixture = await AdminShiftFixture.CreateAsync(services =>
        {
            services.RemoveAll<IAdminAuditLog>();
            services.AddSingleton<IAdminAuditLog>(failing);
        });
        await fixture.CreateAccountAsync(Admin, true);
        var account = await fixture.CreateAccountAsync(Volunteer, false);
        var requestId = await SeedRequestAsync(fixture, account, fixture.EventId);
        var shift = await fixture.SeedShiftAsync();
        await fixture.SeedAssignmentAsync(shift.Id, account, AssignmentStatus.Pending);
        using var client = await fixture.SignedInClientAsync(Admin);

        using var failed = await DecideAsync(client, requestId, VolunteerRequestDecision.Approve);
        await AssertErrorAsync<VolunteerRequestReviewDetail>(failed, HttpStatusCode.ServiceUnavailable, "NOT_RECORDED");
        Assert.AreEqual(VolunteerRequestStatus.Pending, (await RequestAsync(fixture, requestId)).Status);
        Assert.AreEqual(AssignmentStatus.Pending, (await fixture.AssignmentsAsync(shift.Id)).Single().Status);
        Assert.IsEmpty(await fixture.AuditAsync());
        Assert.AreEqual(0, await fixture.Host.WithAsync<AuthDbContext, int>(db => db.VolunteerEventAccesses.CountAsync()));

        failing.Fail = false;
        using var retry = await DecideAsync(client, requestId, VolunteerRequestDecision.Approve);
        Assert.AreEqual(HttpStatusCode.OK, retry.StatusCode);
        Assert.AreEqual(VolunteerRequestStatus.Approved, (await RequestAsync(fixture, requestId)).Status);
        Assert.AreEqual(AssignmentStatus.Active, (await fixture.AssignmentsAsync(shift.Id)).Single().Status);
    }

    [TestMethod]
    public async Task ApprovalConfirmsOnlySameEventHoldsAndReplayCannotRestoreRemovedAccess()
    {
        var email = new AffiliationFixture.CaptureEmailSender();
        await using var fixture = await CreateWithEmailCaptureAsync(email);
        var actor = await fixture.CreateAccountAsync(Admin, true);
        var account = await fixture.CreateAccountAsync(Volunteer, false);
        var requestId = await SeedRequestAsync(fixture, account, fixture.EventId);
        var current = await fixture.SeedShiftAsync(requiredCount: 1);
        var oldEvent = ReFrog.Server.Tests.Info.EventConfigServiceTests.Event(ReFrogEventStatus.Closed, 2026);
        await fixture.Host.WithAsync<InfoDbContext>(db =>
        {
            db.Events.Add(oldEvent);
            return db.SaveChangesAsync();
        });
        var other = await fixture.SeedShiftAsync(eventId: oldEvent.Id);
        using var volunteer = await fixture.SignedInClientAsync(Volunteer);
        using var signup = await volunteer.PostAsync($"/api/v1/shifts/{current.Id}/assignments", null);
        Assert.AreEqual(HttpStatusCode.Created, signup.StatusCode);
        Assert.AreEqual(AssignmentStatus.Pending, (await ReadAsync<SignUpResultDto>(signup)).Data?.Status);
        await fixture.SeedAssignmentAsync(other.Id, account, AssignmentStatus.Pending);
        var originalHold = (await fixture.AssignmentsAsync(current.Id)).Single().Id;
        using var client = await fixture.SignedInClientAsync(Admin);

        using var approved = await DecideAsync(client, requestId, VolunteerRequestDecision.Approve);
        Assert.AreEqual(HttpStatusCode.OK, approved.StatusCode);
        var result = (await ReadAsync<VolunteerRequestReviewDetail>(approved)).Data!;
        Assert.AreEqual(VolunteerRequestStatus.Approved, result.Status);
        Assert.AreEqual(VolunteerAccessValues.RoleActive, result.VolunteerAccess);
        var confirmed = (await fixture.AssignmentsAsync(current.Id)).Single();
        Assert.AreEqual(originalHold, confirmed.Id);
        Assert.AreEqual(AssignmentStatus.Active, confirmed.Status);
        Assert.AreEqual(AssignmentStatus.Pending, (await fixture.AssignmentsAsync(other.Id)).Single().Status);
        Assert.AreEqual(0, email.Count);
        var audit = (await fixture.AuditAsync()).Single();
        Assert.AreEqual(actor, audit.ActorAccountId);
        Assert.AreEqual("VOLUNTEER_REQUEST_APPROVED", audit.Action);
        Assert.AreEqual(requestId.ToString(), audit.TargetId);
        await fixture.Host.WithAsync<AuthDbContext>(async db =>
        {
            var grant = await db.VolunteerEventAccesses.SingleAsync();
            Assert.AreEqual(fixture.EventId, grant.EventId);
            Assert.AreEqual(account, grant.AccountId);
            Assert.IsFalse(await db.TcuEmailVerifications.AnyAsync());
            grant.RevokedAt = AdminShiftFixture.Now;
            db.VolunteerEventAccesses.Add(new VolunteerEventAccess
            {
                AccountId = account,
                EventId = fixture.EventId,
                Generation = 1,
            });
            await db.SaveChangesAsync();
        });

        using var replay = await DecideAsync(client, requestId, VolunteerRequestDecision.Approve);
        Assert.AreEqual(HttpStatusCode.OK, replay.StatusCode);
        var replayed = (await ReadAsync<VolunteerRequestReviewDetail>(replay)).Data!;
        Assert.AreEqual(VolunteerRequestStatus.Approved, replayed.Status);
        Assert.AreEqual(VolunteerAccessValues.None, replayed.VolunteerAccess);
        Assert.HasCount(1, await fixture.AuditAsync());
        Assert.AreEqual(1, await fixture.Host.WithAsync<AuthDbContext, int>(db =>
            db.VolunteerEventAccesses.CountAsync(row => row.GrantedAt != null)));

        await fixture.Host.WithAsync<InfoDbContext>(async db =>
        {
            (await db.Events.SingleAsync(row => row.Id == fixture.EventId)).Status = ReFrogEventStatus.Closed;
            await db.SaveChangesAsync();
            db.Events.Add(ReFrog.Server.Tests.Info.EventConfigServiceTests.Event(ReFrogEventStatus.Planned, 2028));
            await db.SaveChangesAsync();
        });
        using var history = await client.GetAsync($"{Path}/{requestId:D}");
        var historical = (await ReadAsync<VolunteerRequestReviewDetail>(history)).Data!;
        Assert.AreEqual(fixture.EventId, historical.EventId);
        Assert.AreEqual(VolunteerRequestStatus.Approved, historical.Status);
        Assert.IsNull(historical.AccountEmail);
        Assert.IsNull(historical.VolunteerAccess);
        Assert.IsFalse(historical.CanDecide);
        using var stale = await DecideAsync(client, requestId, VolunteerRequestDecision.Approve);
        await AssertErrorAsync<VolunteerRequestReviewDetail>(stale, HttpStatusCode.NotFound, "NOT_FOUND");
        Assert.HasCount(1, await fixture.AuditAsync());
    }

    [TestMethod]
    [DataRow(VolunteerRequestDecision.Approve, VolunteerRequestDecision.Approve)]
    [DataRow(VolunteerRequestDecision.Decline, VolunteerRequestDecision.Decline)]
    [DataRow(VolunteerRequestDecision.Approve, VolunteerRequestDecision.Decline)]
    [DataRow(VolunteerRequestDecision.Decline, VolunteerRequestDecision.Approve)]
    public async Task CompetingDecisionsStoreOneTransitionAndAudit(string firstChoice, string secondChoice)
    {
        var gate = new DecisionGate();
        await using var fixture = await AdminShiftFixture.CreateAsync(services =>
        {
            services.AddSingleton(gate).AddScoped<EfAdminAuditLog>().AddScoped<IAdminAuditLog, PausedAuditLog>();
            services.ConfigureDbContext<InfoDbContext>((_, options) => options.AddInterceptors(gate));
        });
        await fixture.CreateAccountAsync(Admin, true);
        const string otherAdmin = "other-admin@example.test";
        await fixture.CreateAccountAsync(otherAdmin, true);
        var account = await fixture.CreateAccountAsync(Volunteer, false);
        var requestId = await SeedRequestAsync(fixture, account, fixture.EventId);
        using var first = await fixture.SignedInClientAsync(Admin);
        using var second = await fixture.SignedInClientAsync(otherAdmin);

        var firstDecision = DecideAsync(first, requestId, firstChoice);
        await gate.Reached.Task.WaitAsync(TimeSpan.FromSeconds(15));
        var secondDecision = DecideAsync(second, requestId, secondChoice);
        try
        {
            await gate.CompetitorReached.Task.WaitAsync(TimeSpan.FromSeconds(15));
            Assert.IsFalse(secondDecision.IsCompleted);
        }
        finally
        {
            gate.Release.TrySetResult();
        }
        var replies = await Task.WhenAll(firstDecision, secondDecision);
        using var firstReply = replies[0];
        using var secondReply = replies[1];
        var saved = await RequestAsync(fixture, requestId);
        Assert.AreEqual(firstChoice == VolunteerRequestDecision.Approve
            ? VolunteerRequestStatus.Approved : VolunteerRequestStatus.Declined, saved.Status);
        Assert.HasCount(1, await fixture.AuditAsync());
        Assert.AreEqual(saved.Status == VolunteerRequestStatus.Approved ? 1 : 0,
            await fixture.Host.WithAsync<AuthDbContext, int>(db => db.VolunteerEventAccesses.CountAsync()));
        foreach (var (reply, choice) in new[] { (firstReply, firstChoice), (secondReply, secondChoice) })
        {
            var matches = saved.Status == (choice == VolunteerRequestDecision.Approve
                ? VolunteerRequestStatus.Approved : VolunteerRequestStatus.Declined);
            if (matches)
            {
                Assert.AreEqual(HttpStatusCode.OK, reply.StatusCode);
                Assert.AreEqual(saved.Status, (await ReadAsync<VolunteerRequestReviewDetail>(reply)).Data?.Status);
            }
            else
            {
                await AssertErrorAsync<VolunteerRequestReviewDetail>(
                    reply, HttpStatusCode.Conflict, "VOLUNTEER_REQUEST_ALREADY_DECIDED");
            }
        }
    }

    private sealed class DecisionGate : DbCommandInterceptor
    {
        public TaskCompletionSource Reached { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource CompetitorReached { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            if (Reached.Task.IsCompleted &&
                command.CommandText.Contains("IX_ReFrogEvents_CurrentEvent", StringComparison.Ordinal))
            {
                CompetitorReached.TrySetResult();
            }

            return ValueTask.FromResult(result);
        }
    }

    private static Task<AdminShiftFixture> CreateWithEmailCaptureAsync(AffiliationFixture.CaptureEmailSender email) =>
        AdminShiftFixture.CreateAsync(services =>
        {
            services.RemoveAll<IEmailSender>();
            services.AddSingleton<IEmailSender>(email);
        });

    [TestMethod]
    public async Task ApprovalInProgressAndRealSignUpLeaveAnActiveHold()
    {
        var gate = new DecisionGate();
        await using var fixture = await AdminShiftFixture.CreateAsync(services =>
            services.AddSingleton(gate).AddScoped<EfAdminAuditLog>()
                .AddScoped<IAdminAuditLog, PausedAuditLog>());
        await fixture.CreateAccountAsync(Admin, true);
        var account = await fixture.CreateAccountAsync(Volunteer, false);
        var shift = await fixture.SeedShiftAsync(requiredCount: 1);
        var requestId = await SeedRequestAsync(fixture, account, fixture.EventId);
        using var admin = await fixture.SignedInClientAsync(Admin);
        using var volunteer = await fixture.SignedInClientAsync(Volunteer);

        var approving = DecideAsync(admin, requestId, VolunteerRequestDecision.Approve);
        await gate.Reached.Task.WaitAsync(TimeSpan.FromSeconds(15));
        var signingUp = volunteer.PostAsync($"/api/v1/shifts/{shift.Id}/assignments", null);
        gate.Release.TrySetResult();
        using var approved = await approving;
        using var signedUp = await signingUp;
        Assert.AreEqual(HttpStatusCode.OK, approved.StatusCode);
        Assert.AreEqual(HttpStatusCode.Created, signedUp.StatusCode);
        Assert.AreEqual(AssignmentStatus.Active, (await fixture.AssignmentsAsync(shift.Id)).Single().Status);
    }

    [TestMethod]
    public async Task LostCommitAcknowledgementCanBeRecoveredByOriginalIdAfterExpiry()
    {
        await using var fixture = await AdminShiftFixture.CreateAsync(services =>
            services.AddScoped<EfAdminAuditLog>().AddScoped<IAdminAuditLog, LostCommitAuditLog>());
        await fixture.CreateAccountAsync(Admin, true);
        var account = await fixture.CreateAccountAsync(Volunteer, false);
        var requestId = await SeedRequestAsync(fixture, account, fixture.EventId);
        using var client = await fixture.SignedInClientAsync(Admin);
        using var unknown = await DecideAsync(client, requestId, VolunteerRequestDecision.Approve);
        await AssertErrorAsync<VolunteerRequestReviewDetail>(
            unknown, HttpStatusCode.ServiceUnavailable, "REQUEST_OUTCOME_UNKNOWN");

        fixture.Host.Clock.Advance(TimeSpan.FromDays(70));
        using var renewedSession = await fixture.SignedInClientAsync(Admin);
        using var lookup = await renewedSession.GetAsync(new Uri(Path + "/" + requestId.ToString("D"), UriKind.Relative));
        Assert.AreEqual(HttpStatusCode.OK, lookup.StatusCode);
        var saved = (await ReadAsync<VolunteerRequestReviewDetail>(lookup)).Data!;
        Assert.AreEqual(requestId, saved.RequestId);
        Assert.AreEqual(VolunteerRequestStatus.Approved, saved.Status);
        Assert.AreEqual(VolunteerAccessValues.None, saved.VolunteerAccess);
        Assert.HasCount(1, await fixture.AuditAsync());
    }

    private sealed class LostCommitAuditLog(EfAdminAuditLog inner, SqlUnitOfWork unitOfWork) : IAdminAuditLog
    {
        public void Record(Guid actorAccountId, string action, string targetType, string targetId) =>
            inner.Record(actorAccountId, action, targetType, targetId);

        public async Task SaveAsync(CancellationToken cancellationToken)
        {
            await inner.SaveAsync(cancellationToken);
            await unitOfWork.Current!.CommitAsync(cancellationToken);
        }
    }

    private sealed class PausedAuditLog(EfAdminAuditLog inner, DecisionGate gate) : IAdminAuditLog
    {
        public void Record(Guid actorAccountId, string action, string targetType, string targetId) =>
            inner.Record(actorAccountId, action, targetType, targetId);

        public async Task SaveAsync(CancellationToken cancellationToken)
        {
            await inner.SaveAsync(cancellationToken);
            gate.Reached.TrySetResult();
            await gate.Release.Task.WaitAsync(TimeSpan.FromSeconds(15), cancellationToken);
        }
    }

    private static async Task<Guid> SeedRequestAsync(AdminShiftFixture fixture, Guid accountId, Guid eventId)
    {
        var id = Guid.NewGuid();
        await fixture.Host.WithAsync<VolDbContext>(db =>
        {
            db.Set<VolunteerAccessRequest>().Add(new VolunteerAccessRequest
            {
                Id = id,
                AccountId = accountId,
                EventId = eventId,
                Status = VolunteerRequestStatus.Pending,
                RequestedAt = AdminShiftFixture.Now,
                StatusChangedAt = AdminShiftFixture.Now,
            });
            return db.SaveChangesAsync();
        });
        return id;
    }

    private static Task<VolunteerAccessRequest> RequestAsync(AdminShiftFixture fixture, Guid requestId) =>
        fixture.Host.WithAsync<VolDbContext, VolunteerAccessRequest>(db =>
            db.Set<VolunteerAccessRequest>().AsNoTracking().SingleAsync(row => row.Id == requestId));

    private static async Task<HttpResponseMessage> DecideAsync(HttpClient client, Guid requestId, string decision)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{Path}/{requestId:D}/decision")
        {
            Content = JsonContent.Create(new VolunteerRequestDecisionRequest(decision)),
        };
        request.Headers.Add("RequestVerificationToken", await AdminShiftFixture.TokenAsync(client));
        return await client.SendAsync(request);
    }

    private static async Task<ApiResponse<T>> ReadAsync<T>(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<ApiResponse<T>>())!;

    private static async Task AssertErrorAsync<T>(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        Assert.AreEqual(status, response.StatusCode);
        Assert.AreEqual(code, (await ReadAsync<T>(response)).Error?.Code);
    }

    private sealed class SwitchableAuditLog : IAdminAuditLog
    {
        public bool Fail { get; set; } = true;

        public void Record(Guid actorAccountId, string action, string targetType, string targetId)
        {
        }

        public Task SaveAsync(CancellationToken cancellationToken) =>
            Fail ? throw new InvalidOperationException("Injected audit failure.") : Task.CompletedTask;
    }
}
