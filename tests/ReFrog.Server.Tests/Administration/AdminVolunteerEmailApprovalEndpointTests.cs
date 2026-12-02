using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using ReFrog.Server.Features.Administration;
using ReFrog.Contracts.Administration;
using ReFrog.Contracts.Api;
using ReFrog.Contracts.Authentication;
using ReFrog.Contracts.Volunteer;
using ReFrog.Server.Features.Administration.Persistence;
using ReFrog.Server.Features.Authentication.Persistence;
using ReFrog.Server.Features.Info.Persistence;
using ReFrog.Server.Persistence;
using ReFrog.Server.Features.Volunteer.Persistence;

namespace ReFrog.Server.Tests.Administration;

// UC-ADM-grant-volunteer-access and the ADM.md manual-grant recovery, audit and lifecycle rows.
[TestClass]
public sealed class AdminVolunteerEmailApprovalEndpointTests
{
    private const string Admin = "grant-admin@example.test";
    private const string OtherAdmin = "grant-other-admin@example.test";
    private const string Volunteer = "grant-volunteer@example.test";
    private static readonly string Path = "/" + VolunteerEmailApprovalApi.Path;

    [TestMethod]
    public async Task DirectVerifiedGrantCommitsAccessSameEventConfirmationsAttemptAndOneAudit()
    {
        await using var fixture = await AdminShiftFixture.CreateAsync();
        var actor = await fixture.CreateAccountAsync(Admin, true);
        var account = await fixture.CreateAccountAsync(Volunteer, false);
        var currentShift = await fixture.SeedShiftAsync();
        var priorEvent = ReFrog.Server.Tests.Info.EventConfigServiceTests.Event(ReFrogEventStatus.Closed, 2026);
        await fixture.Host.WithAsync<InfoDbContext>(db =>
        {
            db.Events.Add(priorEvent);
            return db.SaveChangesAsync();
        });
        var priorShift = await fixture.SeedShiftAsync(eventId: priorEvent.Id);
        await fixture.SeedAssignmentAsync(currentShift.Id, account, AssignmentStatus.Pending);
        await fixture.SeedAssignmentAsync(priorShift.Id, account, AssignmentStatus.Pending);
        var requestId = Guid.NewGuid();
        await fixture.Host.WithAsync<VolDbContext>(db =>
        {
            db.Set<VolunteerAccessRequest>().Add(new VolunteerAccessRequest
            {
                Id = requestId,
                AccountId = account,
                EventId = fixture.EventId,
                Status = VolunteerRequestStatus.Pending,
                RequestedAt = AdminShiftFixture.Now.AddMinutes(-2),
                StatusChangedAt = AdminShiftFixture.Now.AddMinutes(-2),
            });
            return db.SaveChangesAsync();
        });
        await fixture.Host.WithAsync<AuthDbContext>(db =>
        {
            db.TcuEmailVerifications.Add(new TcuEmailVerification
            {
                AccountId = account,
                NormalizedEmail = "GRANT-VOLUNTEER@EXAMPLE.TEST",
                VerifiedAt = AdminShiftFixture.Now.AddDays(-1),
            });
            return db.SaveChangesAsync();
        });
        using var client = await fixture.SignedInClientAsync(Admin);

        var confirmation = await PrepareAsync(client, fixture.EventId, Volunteer);
        var attemptId = Guid.NewGuid();
        using var response = await GrantAsync(client, attemptId, confirmation.Confirmation);

        Assert.AreEqual(HttpStatusCode.Created, response.StatusCode);
        var saved = (await ReadAsync<VolunteerEmailApprovalResult>(response)).Data!;
        Assert.AreEqual(VolunteerEmailApprovalOutcome.Granted, saved.Outcome);
        Assert.AreEqual(VolunteerEmailApprovalDisposition.Claimed, saved.ApprovalDisposition);
        Assert.AreEqual(AssignmentStatus.Active, (await fixture.AssignmentsAsync(currentShift.Id)).Single().Status);
        Assert.AreEqual(AssignmentStatus.Pending, (await fixture.AssignmentsAsync(priorShift.Id)).Single().Status);
        Assert.AreEqual(VolunteerRequestStatus.Pending,
            await fixture.Host.WithAsync<VolDbContext, string>(db => db.Set<VolunteerAccessRequest>()
                .Where(row => row.Id == requestId).Select(row => row.Status).SingleAsync()));
        var auth = await fixture.Host.WithAsync<AuthDbContext, (int Grants, int Attempts, int Verification)>(async db =>
            (await db.VolunteerEventAccesses.CountAsync(row => row.AccountId == account && row.EventId == fixture.EventId && row.GrantedAt != null),
             await db.VolunteerEmailApprovalAttempts.CountAsync(row => row.ActorAccountId == actor && row.AttemptId == attemptId),
             await db.TcuEmailVerifications.CountAsync(row => row.AccountId == account)));
        Assert.AreEqual((1, 1, 1), auth);
        var audit = (await fixture.AuditAsync()).Single();
        Assert.AreEqual(actor, audit.ActorAccountId);
        Assert.AreEqual("VOLUNTEER_EMAIL_ACCESS_GRANTED", audit.Action);

        await fixture.Host.WithAsync<AuthDbContext>(async db =>
        {
            var user = await db.Users.SingleAsync(row => row.Id == account);
            user.Email = "changed@example.test";
            user.NormalizedEmail = "CHANGED@EXAMPLE.TEST";
            await db.SaveChangesAsync();
        });
        Assert.AreEqual(1, await fixture.Host.WithAsync<AuthDbContext, int>(db =>
            db.VolunteerEventAccesses.CountAsync(row =>
                row.AccountId == account && row.EventId == fixture.EventId && row.GrantedAt != null)));

        using var replay = await GrantAsync(client, attemptId, confirmation.Confirmation);
        Assert.AreEqual(HttpStatusCode.OK, replay.StatusCode);
        Assert.HasCount(1, await fixture.AuditAsync());
        Assert.AreEqual(1, await fixture.Host.WithAsync<AuthDbContext, int>(db =>
            db.VolunteerEmailApprovalAttempts.CountAsync()));
    }

    [TestMethod]
    public async Task OutstandingApprovalIsClaimedOnlyByLaterMatchingVerifiedCredentialSignIn()
    {
        await using var fixture = await AdminShiftFixture.CreateAsync();
        var actor = await fixture.CreateAccountAsync(Admin, true);
        var account = await CreateAccountAsync(fixture, Volunteer, emailConfirmed: false);
        var shift = await fixture.SeedShiftAsync();
        await fixture.SeedAssignmentAsync(shift.Id, account, AssignmentStatus.Pending);
        using var admin = await fixture.SignedInClientAsync(Admin);

        var confirmation = await PrepareAsync(admin, fixture.EventId, Volunteer);
        using var pendingResponse = await GrantAsync(admin, Guid.NewGuid(), confirmation.Confirmation);
        Assert.AreEqual(HttpStatusCode.Created, pendingResponse.StatusCode);
        Assert.AreEqual(VolunteerEmailApprovalOutcome.AwaitingVerifiedSignIn,
            (await ReadAsync<VolunteerEmailApprovalResult>(pendingResponse)).Data?.Outcome);
        Assert.AreEqual(0, await fixture.Host.WithAsync<AuthDbContext, int>(db =>
            db.VolunteerEventAccesses.CountAsync(row => row.AccountId == account && row.GrantedAt != null)));
        Assert.AreEqual(AssignmentStatus.Pending, (await fixture.AssignmentsAsync(shift.Id)).Single().Status);

        using var wrong = await fixture.SignedInClientAsync(Admin);
        Assert.AreEqual(1, await fixture.Host.WithAsync<AuthDbContext, int>(db =>
            db.VolunteerEmailApprovals.CountAsync(row => row.Disposition == VolunteerEmailApprovalDisposition.Outstanding)));

        var affiliate = await fixture.CreateAccountAsync("affiliate@example.test", false);
        await fixture.Host.WithAsync<AuthDbContext>(db =>
        {
            db.TcuEmailVerifications.Add(new TcuEmailVerification
            {
                AccountId = affiliate,
                NormalizedEmail = "GRANT-VOLUNTEER@EXAMPLE.TEST",
                VerifiedAt = AdminShiftFixture.Now,
            });
            return db.SaveChangesAsync();
        });
        using var affiliationOnly = await fixture.SignedInClientAsync("affiliate@example.test");
        Assert.AreEqual(1, await fixture.Host.WithAsync<AuthDbContext, int>(db =>
            db.VolunteerEmailApprovals.CountAsync(row => row.Disposition == VolunteerEmailApprovalDisposition.Outstanding)));

        using var unverified = await fixture.Host.CreateClient().PostAsJsonAsync(
            "/api/v1/auth/session", new SignInRequest(Volunteer, AdminShiftFixture.Password));
        Assert.AreEqual(HttpStatusCode.OK, unverified.StatusCode);
        Assert.IsNull((await ReadAsync<SignInResponse>(unverified)).Data?.VolunteerApprovalClaim);

        await fixture.Host.WithAsync<AuthDbContext>(async db =>
        {
            var saved = await db.Users.SingleAsync(row => row.Id == account);
            saved.EmailConfirmed = true;
            await db.SaveChangesAsync();
        });
        using var claim = await fixture.Host.CreateClient().PostAsJsonAsync(
            "/api/v1/auth/session", new SignInRequest(Volunteer, AdminShiftFixture.Password));

        Assert.AreEqual(HttpStatusCode.OK, claim.StatusCode);
        Assert.AreEqual(VolunteerApprovalClaimOutcome.Granted,
            (await ReadAsync<SignInResponse>(claim)).Data?.VolunteerApprovalClaim);
        Assert.AreEqual(AssignmentStatus.Active, (await fixture.AssignmentsAsync(shift.Id)).Single().Status);
        var approval = await fixture.Host.WithAsync<AuthDbContext, VolunteerEmailApproval>(db =>
            db.VolunteerEmailApprovals.AsNoTracking().SingleAsync());
        Assert.AreEqual(VolunteerEmailApprovalDisposition.Claimed, approval.Disposition);
        Assert.AreEqual(account, approval.AccountId);
        Assert.AreEqual(1L, await fixture.Host.WithAsync<AuthDbContext, long>(db =>
            db.VolunteerEmailApprovalKeys.Select(row => row.Revision).SingleAsync()));
        var audits = await fixture.AuditAsync();
        Assert.HasCount(2, audits);
        Assert.IsTrue(audits.All(row => row.ActorAccountId == actor));
        Assert.HasCount(1, audits.Where(row => row.Action == "VOLUNTEER_EMAIL_APPROVAL_RECORDED"));
        Assert.HasCount(1, audits.Where(row => row.Action == "VOLUNTEER_EMAIL_ACCESS_GRANTED"));
    }

    [TestMethod]
    public async Task ExistingReceiptAndUnrecordedConfirmationCannotRestoreAfterRevocationRevision()
    {
        await using var fixture = await AdminShiftFixture.CreateAsync();
        await fixture.CreateAccountAsync(Admin, true);
        await fixture.CreateAccountAsync(OtherAdmin, true);
        using var first = await fixture.SignedInClientAsync(Admin);
        using var second = await fixture.SignedInClientAsync(OtherAdmin);

        var create = await PrepareAsync(first, fixture.EventId, "future@example.test");
        using var created = await GrantAsync(first, Guid.NewGuid(), create.Confirmation);
        Assert.AreEqual(VolunteerEmailApprovalOutcome.AwaitingVerifiedSignIn,
            (await ReadAsync<VolunteerEmailApprovalResult>(created)).Data?.Outcome);

        var existing = await PrepareAsync(second, fixture.EventId, "future@example.test");
        var savedAttempt = Guid.NewGuid();
        using var existingResult = await GrantAsync(second, savedAttempt, existing.Confirmation);
        Assert.AreEqual(VolunteerEmailApprovalOutcome.Existing,
            (await ReadAsync<VolunteerEmailApprovalResult>(existingResult)).Data?.Outcome);

        var unsaved = await PrepareAsync(second, fixture.EventId, "future@example.test");
        await fixture.Host.WithAsync<AuthDbContext>(async db =>
        {
            var approval = await db.VolunteerEmailApprovals.SingleAsync();
            approval.Disposition = VolunteerEmailApprovalDisposition.Revoked;
            approval.RevokedAt = AdminShiftFixture.Now;
            var key = await db.VolunteerEmailApprovalKeys.SingleAsync();
            key.Revision++;
            await db.SaveChangesAsync();
        });

        using var replay = await GrantAsync(second, savedAttempt, existing.Confirmation);
        Assert.AreEqual(HttpStatusCode.OK, replay.StatusCode);
        Assert.AreEqual(VolunteerEmailApprovalOutcome.Existing,
            (await ReadAsync<VolunteerEmailApprovalResult>(replay)).Data?.Outcome);
        using var stale = await GrantAsync(second, Guid.NewGuid(), unsaved.Confirmation);
        await AssertErrorAsync<VolunteerEmailApprovalResult>(stale, HttpStatusCode.Conflict, "EVENT_CONTEXT_STALE");
        Assert.AreEqual(0, await fixture.Host.WithAsync<AuthDbContext, int>(db =>
            db.VolunteerEventAccesses.CountAsync(row => row.GrantedAt != null)));
        var fresh = await PrepareAsync(second, fixture.EventId, "future@example.test");
        using var renewed = await GrantAsync(second, Guid.NewGuid(), fresh.Confirmation);
        Assert.AreEqual(HttpStatusCode.Created, renewed.StatusCode);
        var dispositions = await fixture.Host.WithAsync<AuthDbContext, List<string>>(db =>
            db.VolunteerEmailApprovals.AsNoTracking().OrderBy(row => row.Revision)
                .Select(row => row.Disposition).ToListAsync());
        CollectionAssert.AreEqual(new[]
        {
            VolunteerEmailApprovalDisposition.Revoked,
            VolunteerEmailApprovalDisposition.Outstanding,
        }, dispositions);
    }

    [TestMethod]
    public async Task OldAccountGenerationCannotGrantButFreshExplicitConfirmationCan()
    {
        await using var fixture = await AdminShiftFixture.CreateAsync();
        await fixture.CreateAccountAsync(Admin, true);
        var account = await fixture.CreateAccountAsync(Volunteer, false);
        using var admin = await fixture.SignedInClientAsync(Admin);
        var old = await PrepareAsync(admin, fixture.EventId, Volunteer);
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

        using var stale = await GrantAsync(admin, Guid.NewGuid(), old.Confirmation);
        await AssertErrorAsync<VolunteerEmailApprovalResult>(
            stale, HttpStatusCode.Conflict, "EVENT_CONTEXT_STALE");
        Assert.AreEqual(0, await fixture.Host.WithAsync<AuthDbContext, int>(db =>
            db.VolunteerEventAccesses.CountAsync(row => row.AccountId == account && row.GrantedAt != null)));

        var fresh = await PrepareAsync(admin, fixture.EventId, Volunteer);
        using var granted = await GrantAsync(admin, Guid.NewGuid(), fresh.Confirmation);
        Assert.AreEqual(HttpStatusCode.Created, granted.StatusCode);
        Assert.AreEqual(VolunteerEmailApprovalOutcome.Granted,
            (await ReadAsync<VolunteerEmailApprovalResult>(granted)).Data?.Outcome);
        Assert.AreEqual(1, await fixture.Host.WithAsync<AuthDbContext, int>(db =>
            db.VolunteerEventAccesses.CountAsync(row =>
                row.AccountId == account && row.Generation == 1 && row.GrantedAt != null)));
    }

    [TestMethod]
    public async Task RecoveryUsesOriginalAdministratorAttemptAndSurvivesRollover()
    {
        await using var fixture = await AdminShiftFixture.CreateAsync();
        await fixture.CreateAccountAsync(Admin, true);
        await fixture.CreateAccountAsync(OtherAdmin, true);
        using var owner = await fixture.SignedInClientAsync(Admin);
        using var other = await fixture.SignedInClientAsync(OtherAdmin);
        var confirmation = await PrepareAsync(owner, fixture.EventId, "future@example.test");
        var attemptId = Guid.NewGuid();
        using var granted = await GrantAsync(owner, attemptId, confirmation.Confirmation);
        Assert.AreEqual(HttpStatusCode.Created, granted.StatusCode);

        await fixture.Host.WithAsync<InfoDbContext>(async db =>
        {
            (await db.Events.SingleAsync(row => row.Id == fixture.EventId)).Status = ReFrogEventStatus.Closed;
            await db.SaveChangesAsync();
        });

        using var recovered = await owner.GetAsync(
            $"{Path}/attempts/{attemptId:D}?eventId={fixture.EventId:D}");
        Assert.AreEqual(HttpStatusCode.OK, recovered.StatusCode);
        Assert.AreEqual(attemptId, (await ReadAsync<VolunteerEmailApprovalResult>(recovered)).Data?.AttemptId);
        using var hidden = await other.GetAsync(
            $"{Path}/attempts/{attemptId:D}?eventId={fixture.EventId:D}");
        await AssertErrorAsync<VolunteerEmailApprovalResult>(hidden, HttpStatusCode.NotFound, "NOT_FOUND");
        using var wrongEvent = await owner.GetAsync(
            $"{Path}/attempts/{attemptId:D}?eventId={Guid.NewGuid():D}");
        await AssertErrorAsync<VolunteerEmailApprovalResult>(wrongEvent, HttpStatusCode.NotFound, "NOT_FOUND");

        // The saved attempt is checked before the now-missing current event, but changed input cannot reuse it.
        await fixture.Host.WithAsync<InfoDbContext>(async db =>
        {
            (await db.Events.SingleAsync(row => row.Id == fixture.EventId)).Status = ReFrogEventStatus.Planned;
            await db.SaveChangesAsync();
        });
        var changed = await PrepareAsync(owner, fixture.EventId, "different@example.test");
        using var reused = await GrantAsync(owner, attemptId, changed.Confirmation);
        await AssertErrorAsync<VolunteerEmailApprovalResult>(
            reused, HttpStatusCode.Conflict, "REQUEST_ID_REUSED");
    }

    [TestMethod]
    public async Task AlreadyActiveClaimChangesOnlyApprovalDisposition()
    {
        await using var fixture = await AdminShiftFixture.CreateAsync();
        await fixture.CreateAccountAsync(Admin, true);
        var account = await CreateAccountAsync(fixture, Volunteer, emailConfirmed: false);
        var shift = await fixture.SeedShiftAsync();
        await fixture.SeedAssignmentAsync(shift.Id, account, AssignmentStatus.Pending);
        using var admin = await fixture.SignedInClientAsync(Admin);
        var confirmation = await PrepareAsync(admin, fixture.EventId, Volunteer);
        using var pending = await GrantAsync(admin, Guid.NewGuid(), confirmation.Confirmation);
        Assert.AreEqual(HttpStatusCode.Created, pending.StatusCode);
        await fixture.SeedVolunteerGrantAsync(account);
        await fixture.Host.WithAsync<AuthDbContext>(async db =>
        {
            (await db.Users.SingleAsync(row => row.Id == account)).EmailConfirmed = true;
            await db.SaveChangesAsync();
        });

        using var signIn = await fixture.Host.CreateClient().PostAsJsonAsync(
            "/api/v1/auth/session", new SignInRequest(Volunteer, AdminShiftFixture.Password));

        Assert.AreEqual(HttpStatusCode.OK, signIn.StatusCode);
        Assert.AreEqual(VolunteerApprovalClaimOutcome.AlreadyActive,
            (await ReadAsync<SignInResponse>(signIn)).Data?.VolunteerApprovalClaim);
        Assert.AreEqual(AssignmentStatus.Pending, (await fixture.AssignmentsAsync(shift.Id)).Single().Status);
        Assert.AreEqual(VolunteerEmailApprovalDisposition.Claimed,
            (await fixture.Host.WithAsync<AuthDbContext, VolunteerEmailApproval>(db =>
                db.VolunteerEmailApprovals.AsNoTracking().SingleAsync())).Disposition);
        Assert.HasCount(1, await fixture.AuditAsync());
    }

    [TestMethod]
    public async Task ClaimAuditFailurePreservesValidSignInAndRollsBackEveryClaimEffect()
    {
        await using var fixture = await AdminShiftFixture.CreateAsync(services =>
        {
            services.RemoveAll<IAdminAuditLog>();
            services.AddSingleton<IAdminAuditLog>(new FailingAuditLog());
        });
        var actor = await fixture.CreateAccountAsync(Admin, true);
        var account = await fixture.CreateAccountAsync(Volunteer, false);
        var shift = await fixture.SeedShiftAsync();
        await fixture.SeedAssignmentAsync(shift.Id, account, AssignmentStatus.Pending);
        await fixture.Host.WithAsync<AuthDbContext>(db =>
        {
            db.VolunteerEmailApprovalKeys.Add(new VolunteerEmailApprovalKey
            {
                EventId = fixture.EventId,
                NormalizedEmail = "GRANT-VOLUNTEER@EXAMPLE.TEST",
            });
            db.VolunteerEmailApprovals.Add(new VolunteerEmailApproval
            {
                Id = Guid.NewGuid(),
                EventId = fixture.EventId,
                NormalizedEmail = "GRANT-VOLUNTEER@EXAMPLE.TEST",
                ApprovingAdministratorId = actor,
                ApprovedAt = AdminShiftFixture.Now.AddMinutes(-1),
                Disposition = VolunteerEmailApprovalDisposition.Outstanding,
            });
            return db.SaveChangesAsync();
        });

        using var signIn = await fixture.Host.CreateClient().PostAsJsonAsync(
            "/api/v1/auth/session", new SignInRequest(Volunteer, AdminShiftFixture.Password));

        Assert.AreEqual(HttpStatusCode.OK, signIn.StatusCode);
        Assert.AreEqual(VolunteerApprovalClaimOutcome.NotRecorded,
            (await ReadAsync<SignInResponse>(signIn)).Data?.VolunteerApprovalClaim);
        Assert.AreEqual(0, await fixture.Host.WithAsync<AuthDbContext, int>(db =>
            db.VolunteerEventAccesses.CountAsync(row => row.AccountId == account && row.GrantedAt != null)));
        Assert.AreEqual(VolunteerEmailApprovalDisposition.Outstanding,
            (await fixture.Host.WithAsync<AuthDbContext, VolunteerEmailApproval>(db =>
                db.VolunteerEmailApprovals.AsNoTracking().SingleAsync())).Disposition);
        Assert.AreEqual(0L, await fixture.Host.WithAsync<AuthDbContext, long>(db =>
            db.VolunteerEmailApprovalKeys.Select(row => row.Revision).SingleAsync()));
        Assert.AreEqual(AssignmentStatus.Pending, (await fixture.AssignmentsAsync(shift.Id)).Single().Status);
        Assert.IsEmpty(await fixture.AuditAsync());
    }

    [TestMethod]
    public async Task AuthorizationAntiforgeryAndInvalidEmailRefuseBeforeWrites()
    {
        await using var fixture = await AdminShiftFixture.CreateAsync();
        await fixture.CreateAccountAsync(Admin, true);
        await fixture.CreateAccountAsync(Volunteer, false);
        using var anonymous = fixture.Host.CreateClient();
        using var ordinary = await fixture.SignedInClientAsync(Volunteer);
        using var admin = await fixture.SignedInClientAsync(Admin);

        await AssertErrorAsync<VolunteerEmailApprovalContext>(
            await anonymous.GetAsync(Path + "/context"), HttpStatusCode.Unauthorized, "AUTHENTICATION_REQUIRED");
        await AssertErrorAsync<VolunteerEmailApprovalContext>(
            await ordinary.GetAsync(Path + "/context"), HttpStatusCode.Forbidden, "ADMINISTRATOR_REQUIRED");
        using var noProof = await admin.PostAsJsonAsync(Path + "/context",
            new PrepareVolunteerEmailApprovalRequest(fixture.EventId, Volunteer));
        await AssertErrorAsync<VolunteerEmailApprovalConfirmation>(
            noProof, HttpStatusCode.BadRequest, "ANTIFORGERY_INVALID");
        var token = await AdminShiftFixture.TokenAsync(admin);
        using var invalidRequest = new HttpRequestMessage(HttpMethod.Post, Path + "/context")
        {
            Content = JsonContent.Create(new PrepareVolunteerEmailApprovalRequest(fixture.EventId, "not an email")),
        };
        invalidRequest.Headers.Add("RequestVerificationToken", token);
        using var invalid = await admin.SendAsync(invalidRequest);
        await AssertErrorAsync<VolunteerEmailApprovalConfirmation>(
            invalid, HttpStatusCode.UnprocessableEntity, "VALIDATION_FAILED", "email");
        Assert.AreEqual(0, await fixture.Host.WithAsync<AuthDbContext, int>(db =>
            db.VolunteerEmailApprovals.CountAsync()));
        Assert.IsEmpty(await fixture.AuditAsync());
    }

    [TestMethod]
    public async Task AmbiguousNormalizedIdentityWritesNothing()
    {
        await using var fixture = await AdminShiftFixture.CreateAsync(services =>
        {
            services.RemoveAll<VolunteerEmailApprovalStore>();
            services.AddScoped<VolunteerEmailApprovalStore>(provider => new AmbiguousIdentityStore(
                provider.GetRequiredService<AuthDbContext>(), provider.GetRequiredService<SqlUnitOfWork>()));
        });
        await fixture.CreateAccountAsync(Admin, true);
        using var admin = await fixture.SignedInClientAsync(Admin);
        var token = await AdminShiftFixture.TokenAsync(admin);
        using var request = new HttpRequestMessage(HttpMethod.Post, Path + "/context")
        {
            Content = JsonContent.Create(new PrepareVolunteerEmailApprovalRequest(fixture.EventId, Volunteer)),
        };
        request.Headers.Add("RequestVerificationToken", token);

        using var response = await admin.SendAsync(request);

        await AssertErrorAsync<VolunteerEmailApprovalConfirmation>(
            response, HttpStatusCode.Conflict, "ACCOUNT_RESOLUTION_REQUIRED");
        Assert.AreEqual(0, await fixture.Host.WithAsync<AuthDbContext, int>(db =>
            db.VolunteerEmailApprovals.CountAsync()));
        Assert.IsEmpty(await fixture.AuditAsync());
    }

    private static async Task<Guid> CreateAccountAsync(
        AdminShiftFixture fixture, string email, bool emailConfirmed)
    {
        await using var scope = fixture.Host.Factory.Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<AuthAccount>>();
        var account = new AuthAccount
        {
            Id = Guid.NewGuid(),
            Email = email,
            UserName = email,
            EmailConfirmed = emailConfirmed,
            LockoutEnabled = true,
        };
        Assert.IsTrue((await users.CreateAsync(account, AdminShiftFixture.Password)).Succeeded);
        return account.Id;
    }

    private static async Task<VolunteerEmailApprovalConfirmation> PrepareAsync(
        HttpClient client, Guid eventId, string email)
    {
        var token = await AdminShiftFixture.TokenAsync(client);
        using var request = new HttpRequestMessage(HttpMethod.Post, Path + "/context")
        {
            Content = JsonContent.Create(new PrepareVolunteerEmailApprovalRequest(eventId, email)),
        };
        request.Headers.Add("RequestVerificationToken", token);
        using var response = await client.SendAsync(request);
        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode,
            await response.Content.ReadAsStringAsync());
        return (await ReadAsync<VolunteerEmailApprovalConfirmation>(response)).Data!;
    }

    private static async Task<HttpResponseMessage> GrantAsync(
        HttpClient client, Guid attemptId, string confirmation)
    {
        var token = await AdminShiftFixture.TokenAsync(client);
        using var request = new HttpRequestMessage(HttpMethod.Post, Path)
        {
            Content = JsonContent.Create(new GrantVolunteerEmailApprovalRequest(attemptId, confirmation)),
        };
        request.Headers.Add("RequestVerificationToken", token);
        return await client.SendAsync(request);
    }

    private static async Task<ApiResponse<T>> ReadAsync<T>(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<ApiResponse<T>>())!;

    private static async Task AssertErrorAsync<T>(
        HttpResponseMessage response, HttpStatusCode status, string code, string? field = null)
    {
        Assert.AreEqual(status, response.StatusCode);
        var answer = await ReadAsync<T>(response);
        Assert.AreEqual(code, answer.Error?.Code);
        if (field is not null)
        {
            Assert.IsTrue(answer.Error?.Fields?.ContainsKey(field));
        }
    }

    private sealed class FailingAuditLog : IAdminAuditLog
    {
        public void Record(Guid actorAccountId, string action, string targetType, string targetId)
        {
        }

        public Task SaveAsync(CancellationToken cancellationToken) =>
            throw new InvalidOperationException("Controlled audit failure.");
    }

    private sealed class AmbiguousIdentityStore(AuthDbContext db, SqlUnitOfWork unitOfWork)
        : VolunteerEmailApprovalStore(db, unitOfWork)
    {
        public override Task<IReadOnlyList<VolunteerEmailIdentity>> LockIdentityAsync(
            string normalizedEmail, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<VolunteerEmailIdentity>>([
                new(Guid.NewGuid(), true),
                new(Guid.NewGuid(), true),
            ]);
    }
}
