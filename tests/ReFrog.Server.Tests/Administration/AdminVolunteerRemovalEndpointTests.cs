using System.Data.Common;
using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using ReFrog.Contracts.Administration;
using ReFrog.Contracts.Api;
using ReFrog.Contracts.Authentication;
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
using static ReFrog.Contracts.Administration.VolunteerAccessRemovalApi;

namespace ReFrog.Server.Tests.Administration;

[TestClass]
public sealed class AdminVolunteerRemovalEndpointTests
{
    private const string Admin = "removal-admin@example.test";
    private const string OtherAdmin = "second-admin@example.test";
    private const string Volunteer = "removal-volunteer@example.test";
    private const string Route = "/" + VolunteerAccessRemovalApi.Path;

    [TestMethod]
    [DataRow(RemoveRole, false)]
    [DataRow(RemoveRoleAndRestrict, true)]
    public async Task RemovalPreservesVerificationAndHistoricalAssignments(string choice, bool restrict)
    {
        await using var fixture = await AdminShiftFixture.CreateAsync();
        var actor = await fixture.CreateAccountAsync(Admin, true);
        var account = await fixture.CreateAccountAsync(Volunteer, false);
        await fixture.SeedVolunteerGrantAsync(account);
        var future = await fixture.SeedShiftAsync();
        var pending = await fixture.SeedShiftAsync();
        var underway = await fixture.SeedShiftAsync();
        var completed = await fixture.SeedShiftAsync();
        var otherEvent = ReFrog.Server.Tests.Info.EventConfigServiceTests.Event(ReFrogEventStatus.Closed, 2026);
        await fixture.Host.WithAsync<InfoDbContext>(db =>
        {
            db.Events.Add(otherEvent);
            return db.SaveChangesAsync();
        });
        var other = await fixture.SeedShiftAsync(eventId: otherEvent.Id);
        await fixture.Host.WithAsync<AdmDbContext>(async db =>
        {
            var running = await db.Shifts.SingleAsync(row => row.Id == underway.Id);
            running.StartsAt = AdminShiftFixture.Now.AddHours(-1);
            running.EndsAt = AdminShiftFixture.Now.AddHours(1);
            var ended = await db.Shifts.SingleAsync(row => row.Id == completed.Id);
            ended.StartsAt = AdminShiftFixture.Now.AddHours(-2);
            ended.EndsAt = AdminShiftFixture.Now.AddHours(-1);
            await db.SaveChangesAsync();
        });
        foreach (var shift in new[] { future, underway, completed, other })
        {
            await fixture.SeedAssignmentAsync(shift.Id, account, AssignmentStatus.Active);
        }
        await fixture.SeedAssignmentAsync(pending.Id, account, AssignmentStatus.Pending);
        await fixture.Host.WithAsync<AuthDbContext>(db =>
        {
            db.TcuEmailVerifications.Add(new TcuEmailVerification
            {
                AccountId = account,
                NormalizedEmail = "VOLUNTEER@TCU.EDU",
                VerifiedAt = AdminShiftFixture.Now.AddDays(-1),
            });
            return db.SaveChangesAsync();
        });
        using var admin = await fixture.SignedInClientAsync(Admin);
        using var session = await fixture.SignedInClientAsync(Volunteer);
        var targets = await admin.GetFromJsonAsync<ApiResponse<VolunteerRemovalTarget[]>>(Url(Route + "/targets"));
        Assert.AreEqual(account, targets!.Data!.Single().TargetId);
        var context = await ContextAsync(admin, Account, account);
        var request = new VolunteerRemovalRequest(context.Confirmation, choice, Guid.NewGuid());
        using var response = await PostAsync(admin, Route, request);
        var saved = await DataAsync<VolunteerRemovalResult>(response);
        Assert.AreEqual(Removed, saved.Outcome);
        Assert.AreEqual(restrict, saved.Restricted);
        Assert.AreEqual(AssignmentStatus.Cancelled, (await fixture.AssignmentsAsync(future.Id)).Single().Status);
        Assert.AreEqual(AssignmentStatus.Cancelled, (await fixture.AssignmentsAsync(pending.Id)).Single().Status);
        foreach (var shift in new[] { underway, completed, other })
        {
            Assert.AreEqual(AssignmentStatus.Active, (await fixture.AssignmentsAsync(shift.Id)).Single().Status);
        }
        var eligibility = await session.GetFromJsonAsync<ApiResponse<ShoppingEligibilityResponse>>(
            Url("/api/v1/me/shopping-eligibility"));
        Assert.AreEqual(!restrict, eligibility!.Data!.Eligible);
        Assert.AreEqual(restrict ? VolunteerAccessValues.Restricted : VolunteerAccessValues.None,
            eligibility.Data.VolunteerAccess);
        if (!restrict)
        {
            Assert.AreEqual(EligibilityBasis.TcuEmail, eligibility.Data.Basis);
        }
        await fixture.Host.WithAsync<AuthDbContext>(async db =>
        {
            Assert.IsTrue(await db.TcuEmailVerifications.AnyAsync(row => row.AccountId == account));
            var history = await db.VolunteerEventAccesses.Where(row => row.AccountId == account)
                .OrderBy(row => row.Generation).ToArrayAsync();
            Assert.HasCount(2, history);
            Assert.AreEqual(AdminShiftFixture.Now, history[0].RevokedAt);
            Assert.AreEqual(1L, history[1].Generation);
            Assert.IsNull(history[1].GrantedAt);
        });
        var audit = (await fixture.AuditAsync()).Single();
        Assert.AreEqual(actor, audit.ActorAccountId);
        Assert.AreEqual(choice, audit.Action);
        using var replay = await PostAsync(admin, Route, request);
        Assert.AreEqual(saved, await DataAsync<VolunteerRemovalResult>(replay));
        Assert.HasCount(1, await fixture.AuditAsync());
    }

    [TestMethod]
    [DataRow(false, false)]
    [DataRow(true, false)]
    [DataRow(true, true)]
    public async Task RevocationAndCredentialClaimRespectTheSelectedApproval(bool matched, bool claimFirst)
    {
        var gate = new RemovalGate { ObserveClaim = true };
        await using var fixture = await GatedFixtureAsync(gate);
        await fixture.CreateAccountAsync(Admin, true);
        using var admin = await fixture.SignedInClientAsync(Admin);
        var confirmation = await PrepareGrantAsync(admin, fixture.EventId, Volunteer);
        using var granted = await PostAsync(admin, "/" + VolunteerEmailApprovalApi.Path,
            new GrantVolunteerEmailApprovalRequest(Guid.NewGuid(), confirmation.Confirmation));
        Assert.AreEqual(VolunteerEmailApprovalOutcome.AwaitingVerifiedSignIn,
            (await DataAsync<VolunteerEmailApprovalResult>(granted)).Outcome);
        var approvalId = await fixture.Host.WithAsync<AuthDbContext, Guid>(
            db => db.VolunteerEmailApprovals.Select(row => row.Id).SingleAsync());
        if (matched)
        {
            await fixture.CreateAccountAsync(Volunteer, false);
        }
        var context = await ContextAsync(admin, EmailApproval, approvalId);
        CollectionAssert.AreEqual(new[] { RevokeApproval }, context.AllowedChoices.ToArray());
        var attempt = new VolunteerRemovalRequest(context.Confirmation, RevokeApproval, Guid.NewGuid());
        HttpResponseMessage removal;
        if (!matched)
        {
            removal = await PostAsync(admin, Route, attempt);
        }
        else if (claimFirst)
        {
            var (claimed, stale) = await RaceAsync(gate, () => fixture.SignedInClientAsync(Volunteer),
                () => PostAsync(admin, Route, attempt));
            claimed.Dispose();
            removal = stale;
        }
        else
        {
            var (revoked, claimed) = await RaceAsync(gate, () => PostAsync(admin, Route, attempt),
                () => fixture.SignedInClientAsync(Volunteer));
            claimed.Dispose();
            removal = revoked;
        }
        using var response = removal;
        if (claimFirst)
        {
            await ErrorAsync(response, HttpStatusCode.Conflict, "REMOVAL_CONTEXT_STALE");
        }
        else
        {
            var saved = await DataAsync<VolunteerRemovalResult>(response);
            Assert.AreEqual(Removed, saved.Outcome);
            Assert.AreEqual(matched ? false : (bool?)null, saved.Restricted);
        }
        if (!matched)
        {
            await fixture.CreateAccountAsync(Volunteer, false);
        }
        using var laterSession = await fixture.SignedInClientAsync(Volunteer);
        await fixture.Host.WithAsync<AuthDbContext>(async db =>
        {
            Assert.AreEqual(claimFirst ? VolunteerEmailApprovalDisposition.Claimed : VolunteerEmailApprovalDisposition.Revoked,
                await db.VolunteerEmailApprovals.Select(row => row.Disposition).SingleAsync());
            Assert.AreEqual(claimFirst, await db.VolunteerEventAccesses.AnyAsync());
            Assert.AreEqual(1L, await db.VolunteerEmailApprovalKeys.Select(row => row.Revision).SingleAsync());
        });
        Assert.HasCount(2, await fixture.AuditAsync());
    }

    [TestMethod]
    [DataRow(RemoveRole, RemoveRoleAndRestrict)]
    [DataRow(RemoveRoleAndRestrict, RemoveRole)]
    [DataRow(RemoveRole, RemoveRole)]
    public async Task CompetingConfirmationsRequireTheSameChoiceForANoOp(string first, string second)
    {
        var gate = new RemovalGate();
        await using var fixture = await GatedFixtureAsync(gate);
        await fixture.CreateAccountAsync(Admin, true);
        await fixture.CreateAccountAsync(OtherAdmin, true);
        var account = await fixture.CreateAccountAsync(Volunteer, false);
        await fixture.SeedVolunteerGrantAsync(account);
        using var admin = await fixture.SignedInClientAsync(Admin);
        using var other = await fixture.SignedInClientAsync(OtherAdmin);
        var a = await ContextAsync(admin, Account, account);
        var b = await ContextAsync(other, Account, account);
        var firstAttempt = new VolunteerRemovalRequest(a.Confirmation, first, Guid.NewGuid());
        var otherAttempt = new VolunteerRemovalRequest(b.Confirmation, second, Guid.NewGuid());
        var replies = await RaceAsync(gate, () => PostAsync(admin, Route, firstAttempt),
            () => PostAsync(other, Route, otherAttempt));
        using var won = replies.First;
        Assert.AreEqual(Removed, (await DataAsync<VolunteerRemovalResult>(won)).Outcome);
        using var lost = replies.Second;
        if (first == second)
        {
            Assert.AreEqual(AlreadyRemoved, (await DataAsync<VolunteerRemovalResult>(lost)).Outcome);
        }
        else
        {
            await ErrorAsync(lost, HttpStatusCode.Conflict, "REMOVAL_CONTEXT_STALE");
        }
        using var wrongActor = await other.GetAsync(Url(Route + "/attempts/" + firstAttempt.AttemptId));
        await ErrorAsync(wrongActor, HttpStatusCode.NotFound, "NOT_FOUND");
        Assert.HasCount(1, await fixture.AuditAsync());
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task RollbackAndUnknownCommitAreDistinguishedByReceipt(bool commit)
    {
        var fault = new SaveFault(commit);
        await using var fixture = await AdminShiftFixture.CreateAsync(services => services.AddSingleton(fault)
            .AddScoped<EfAdminAuditLog>().AddScoped<IAdminAuditLog, FaultingAuditLog>());
        await fixture.CreateAccountAsync(Admin, true);
        var account = await fixture.CreateAccountAsync(Volunteer, false);
        await fixture.SeedVolunteerGrantAsync(account);
        var shift = await fixture.SeedShiftAsync();
        await fixture.SeedAssignmentAsync(shift.Id, account, AssignmentStatus.Active);
        await SeedOutstandingAsync(fixture, Volunteer);
        using var admin = await fixture.SignedInClientAsync(Admin);
        var context = await ContextAsync(admin, Account, account);
        var request = new VolunteerRemovalRequest(context.Confirmation, RemoveRoleAndRestrict, Guid.NewGuid());
        using var result = await PostAsync(admin, Route, request);
        await ErrorAsync(result, HttpStatusCode.ServiceUnavailable, commit ? "REQUEST_OUTCOME_UNKNOWN" : "NOT_RECORDED");
        Assert.AreEqual(commit ? AssignmentStatus.Cancelled : AssignmentStatus.Active,
            (await fixture.AssignmentsAsync(shift.Id)).Single().Status);
        Assert.HasCount(commit ? 1 : 0, await fixture.AuditAsync());
        await fixture.Host.WithAsync<AuthDbContext>(async db =>
        {
            Assert.AreEqual(commit, await db.VolunteerEventAccesses.AnyAsync(row => row.RevokedAt != null));
            Assert.AreEqual(commit ? VolunteerEmailApprovalDisposition.Revoked : VolunteerEmailApprovalDisposition.Outstanding,
                await db.VolunteerEmailApprovals.Select(row => row.Disposition).SingleAsync());
        });
        if (commit)
        {
            await CloseEventAsync(fixture);
        }
        using var lookup = await admin.GetAsync(Url(Route + "/attempts/" + request.AttemptId));
        if (commit)
        {
            Assert.AreEqual(fixture.EventId, (await DataAsync<VolunteerRemovalResult>(lookup)).EventId);
        }
        else
        {
            await ErrorAsync(lookup, HttpStatusCode.NotFound, "NOT_FOUND");
            fault.Enabled = false;
            using var retry = await PostAsync(admin, Route, request);
            Assert.AreEqual(Removed, (await DataAsync<VolunteerRemovalResult>(retry)).Outcome);
        }
    }

    [TestMethod]
    public async Task AllRoutesAuthorizeAndPostRequiresAntiforgery()
    {
        await using var fixture = await AdminShiftFixture.CreateAsync();
        var actor = await fixture.CreateAccountAsync(Admin, true);
        var account = await fixture.CreateAccountAsync(Volunteer, false);
        await fixture.SeedVolunteerGrantAsync(actor);
        using var guest = fixture.Host.CreateClient();
        using var ordinary = await fixture.SignedInClientAsync(Volunteer);
        using var admin = await fixture.SignedInClientAsync(Admin);
        foreach (var client in new[] { guest, ordinary })
        {
            var expected = client == guest ? HttpStatusCode.Unauthorized : HttpStatusCode.Forbidden;
            foreach (var path in new[] { "/targets", "/context", "/attempts/" + Guid.NewGuid() })
            {
                using var refusal = await client.GetAsync(Url(Route + path));
                Assert.AreEqual(expected, refusal.StatusCode);
            }
            using var post = await client.PostAsJsonAsync(Url(Route), new VolunteerRemovalRequest(null, null, Guid.Empty));
            Assert.AreEqual(expected, post.StatusCode);
        }
        using var invalid = await admin.PostAsJsonAsync(Url(Route), new VolunteerRemovalRequest(null, null, Guid.Empty));
        await ErrorAsync(invalid, HttpStatusCode.BadRequest, "ANTIFORGERY_INVALID");
        foreach (var id in new[] { Guid.NewGuid(), actor, account })
        {
            using var missing = await admin.GetAsync(ContextUrl(Account, id));
            await ErrorAsync(missing, HttpStatusCode.NotFound, "NOT_FOUND");
        }
        Assert.HasCount(0, await fixture.AuditAsync());
    }

    [TestMethod]
    [DataRow(RemoveRole, false)]
    [DataRow(RemoveRoleAndRestrict, false)]
    [DataRow(RemoveRole, true)]
    public async Task SignupUsesTheCommittedRemovalStateInEitherOrder(string choice, bool signUpFirst)
    {
        var gate = new RemovalGate { ObserveSignup = true };
        await using var fixture = await GatedFixtureAsync(gate);
        await fixture.CreateAccountAsync(Admin, true);
        var account = await fixture.CreateAccountAsync(Volunteer, false);
        await fixture.SeedVolunteerGrantAsync(account);
        var shift = await fixture.SeedShiftAsync();
        using var admin = await fixture.SignedInClientAsync(Admin);
        using var volunteer = await fixture.SignedInClientAsync(Volunteer);
        var preview = await ContextAsync(admin, Account, account);
        var signupUri = Url($"/api/v1/shifts/{shift.Id}/assignments");
        var attempt = new VolunteerRemovalRequest(preview.Confirmation, choice, Guid.NewGuid());
        HttpResponseMessage signUpReply;
        HttpResponseMessage removalReply;
        if (signUpFirst)
        {
            (signUpReply, removalReply) = await RaceAsync(gate, () => volunteer.PostAsync(signupUri, null),
                () => PostAsync(admin, Route, attempt));
        }
        else
        {
            (removalReply, signUpReply) = await RaceAsync(gate, () => PostAsync(admin, Route, attempt),
                () => volunteer.PostAsync(signupUri, null));
        }
        using var signup = signUpReply;
        using var removal = removalReply;
        Assert.AreEqual(Removed, (await DataAsync<VolunteerRemovalResult>(removal)).Outcome);
        if (!signUpFirst)
        {
            if (choice == RemoveRoleAndRestrict)
            {
                Assert.AreEqual(HttpStatusCode.Forbidden, signup.StatusCode);
                Assert.HasCount(0, await fixture.AssignmentsAsync(shift.Id));
            }
            else
            {
                Assert.AreEqual(AssignmentStatus.Pending, (await DataAsync<SignUpResultDto>(signup)).Status);
                Assert.HasCount(1, await fixture.AssignmentsAsync(shift.Id));
            }
        }
        else
        {
            Assert.AreEqual(AssignmentStatus.Active, (await DataAsync<SignUpResultDto>(signup)).Status);
            Assert.AreEqual(AssignmentStatus.Cancelled, (await fixture.AssignmentsAsync(shift.Id)).Single().Status);
        }
        Assert.HasCount(1, await fixture.AuditAsync());
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task DirectGrantAndRemovalPreserveGenerationsAcrossBothOrders(bool grantFirst)
    {
        var gate = new RemovalGate();
        await using var fixture = await GatedFixtureAsync(gate);
        await fixture.CreateAccountAsync(Admin, true);
        var account = await fixture.CreateAccountAsync(Volunteer, false);
        await fixture.SeedVolunteerGrantAsync(account);
        using var admin = await fixture.SignedInClientAsync(Admin);
        var initial = await ContextAsync(admin, Account, account);
        var initialAttempt = new VolunteerRemovalRequest(initial.Confirmation, RemoveRole, Guid.NewGuid());
        var existingGrant = await PrepareGrantAsync(admin, fixture.EventId, Volunteer);
        var grantRoute = "/" + VolunteerEmailApprovalApi.Path;
        var existingAttempt = new GrantVolunteerEmailApprovalRequest(Guid.NewGuid(), existingGrant.Confirmation);
        using var existing = await PostAsync(admin, grantRoute, existingAttempt);
        Assert.AreEqual(VolunteerEmailApprovalOutcome.Existing, (await DataAsync<VolunteerEmailApprovalResult>(existing)).Outcome);
        using var initialResult = await PostAsync(admin, Route, initialAttempt);
        Assert.AreEqual(Removed, (await DataAsync<VolunteerRemovalResult>(initialResult)).Outcome);
        using var replayGrant = await PostAsync(admin, grantRoute, existingAttempt);
        Assert.AreEqual(VolunteerEmailApprovalOutcome.Existing, (await DataAsync<VolunteerEmailApprovalResult>(replayGrant)).Outcome);
        using var missingGrantReceipt = await PostAsync(admin, grantRoute, existingAttempt with { AttemptId = Guid.NewGuid() });
        await ErrorAsync(missingGrantReceipt, HttpStatusCode.Conflict, "EVENT_CONTEXT_STALE");

        var freshGrant = await PrepareGrantAsync(admin, fixture.EventId, Volunteer);
        using var secondAdmin = await fixture.SignedInClientAsync(Admin);
        var preview = await ContextAsync(admin, Account, account);
        var restrict = new VolunteerRemovalRequest(preview.Confirmation, RemoveRoleAndRestrict, Guid.NewGuid());
        var freshAttempt = new GrantVolunteerEmailApprovalRequest(Guid.NewGuid(), freshGrant.Confirmation);
        if (grantFirst)
        {
            var replies = await RaceAsync(gate, () => PostAsync(admin, grantRoute, freshAttempt),
                () => PostAsync(secondAdmin, Route, restrict));
            using var granted = replies.First;
            Assert.AreEqual(VolunteerEmailApprovalOutcome.Granted, (await DataAsync<VolunteerEmailApprovalResult>(granted)).Outcome);
            using var stale = replies.Second;
            await ErrorAsync(stale, HttpStatusCode.Conflict, "REMOVAL_CONTEXT_STALE");
            using var originalReplay = await PostAsync(admin, Route, initialAttempt);
            Assert.AreEqual(Removed, (await DataAsync<VolunteerRemovalResult>(originalReplay)).Outcome);
            Assert.IsTrue(await fixture.Host.WithAsync<AuthDbContext, bool>(db =>
                db.VolunteerEventAccesses.AnyAsync(row => row.Generation == 1 && row.GrantedAt != null && row.RevokedAt == null)));
        }
        else
        {
            var replies = await RaceAsync(gate, () => PostAsync(secondAdmin, Route, restrict),
                () => PostAsync(admin, grantRoute, freshAttempt));
            using var removed = replies.First;
            Assert.AreEqual(Removed, (await DataAsync<VolunteerRemovalResult>(removed)).Outcome);
            using var refused = replies.Second;
            await ErrorAsync(refused, HttpStatusCode.Conflict, "VOLUNTEER_ACCESS_INACTIVE");
        }
        Assert.HasCount(2, await fixture.AuditAsync());
    }

    [TestMethod]
    [DataRow(false, false)]
    [DataRow(true, false)]
    [DataRow(true, true)]
    public async Task RequestReviewKeepsTheOriginalDecisionAndGeneration(bool reviewFirst, bool priorDecline)
    {
        var gate = new RemovalGate();
        await using var fixture = await GatedFixtureAsync(gate);
        await fixture.CreateAccountAsync(Admin, true);
        var account = await fixture.CreateAccountAsync(Volunteer, false);
        await fixture.SeedVolunteerGrantAsync(account);
        using var admin = await fixture.SignedInClientAsync(Admin);
        var initial = await ContextAsync(admin, Account, account);
        using var firstRemoval = await PostAsync(admin, Route,
            new VolunteerRemovalRequest(initial.Confirmation, RemoveRole, Guid.NewGuid()));
        Assert.AreEqual(Removed, (await DataAsync<VolunteerRemovalResult>(firstRemoval)).Outcome);
        var requestId = Guid.NewGuid();
        await fixture.Host.WithAsync<VolDbContext>(db =>
        {
            if (priorDecline)
            {
                db.Set<VolunteerAccessRequest>().Add(new VolunteerAccessRequest
                {
                    Id = Guid.NewGuid(),
                    AccountId = account,
                    EventId = fixture.EventId,
                    Generation = 0,
                    Status = VolunteerRequestStatus.Declined,
                    RequestedAt = AdminShiftFixture.Now.AddMinutes(-2),
                    StatusChangedAt = AdminShiftFixture.Now.AddMinutes(-1),
                });
            }
            db.Set<VolunteerAccessRequest>().Add(new VolunteerAccessRequest
            {
                Id = requestId,
                AccountId = account,
                EventId = fixture.EventId,
                Generation = 1,
                RequestedAt = AdminShiftFixture.Now,
                StatusChangedAt = AdminShiftFixture.Now,
            });
            return db.SaveChangesAsync();
        });
        var reviewRoute = $"/{VolunteerRequestReviewApi.Path}/{requestId}/decision";
        var approve = new VolunteerRequestDecisionRequest(VolunteerRequestDecision.Approve);
        var before = await ContextAsync(admin, Account, account);
        using var secondAdmin = await fixture.SignedInClientAsync(Admin);
        var removal = new VolunteerRemovalRequest(before.Confirmation, RemoveRoleAndRestrict, Guid.NewGuid());
        if (reviewFirst)
        {
            var replies = await RaceAsync(gate, () => PostAsync(admin, reviewRoute, approve),
                () => PostAsync(secondAdmin, Route, removal));
            using var decided = replies.First;
            Assert.AreEqual(VolunteerRequestStatus.Approved, (await DataAsync<VolunteerRequestReviewDetail>(decided)).Status);
            using var stale = replies.Second;
            await ErrorAsync(stale, HttpStatusCode.Conflict, "REMOVAL_CONTEXT_STALE");
            var fresh = await ContextAsync(admin, Account, account);
            using var removed = await PostAsync(admin, Route,
                new VolunteerRemovalRequest(fresh.Confirmation, RemoveRole, Guid.NewGuid()));
            Assert.AreEqual(Removed, (await DataAsync<VolunteerRemovalResult>(removed)).Outcome);
            using var replay = await PostAsync(admin, reviewRoute, approve);
            var saved = await DataAsync<VolunteerRequestReviewDetail>(replay);
            Assert.AreEqual(VolunteerRequestStatus.Approved, saved.Status);
            Assert.AreEqual(VolunteerAccessValues.None, saved.VolunteerAccess);
        }
        else
        {
            var replies = await RaceAsync(gate, () => PostAsync(secondAdmin, Route, removal),
                () => PostAsync(admin, reviewRoute, approve));
            using var removed = replies.First;
            Assert.AreEqual(Removed, (await DataAsync<VolunteerRemovalResult>(removed)).Outcome);
            using var restricted = replies.Second;
            await ErrorAsync(restricted, HttpStatusCode.Conflict, "VOLUNTEER_ACCESS_INACTIVE");
            await fixture.Host.WithAsync<AuthDbContext>(async db =>
            {
                var role = await db.Roles.SingleAsync(row => row.Name == VolunteerAuthorization.VolunteerRestrictedRole);
                db.UserRoles.Remove(await db.UserRoles.SingleAsync(row => row.RoleId == role.Id && row.UserId == account));
                await db.SaveChangesAsync();
            });
            using var afterLift = await PostAsync(admin, reviewRoute, approve);
            await ErrorAsync(afterLift, HttpStatusCode.NotFound, "NOT_FOUND");
        }
        var status = await fixture.Host.WithAsync<VolDbContext, string>(db => db.Set<VolunteerAccessRequest>()
            .Where(row => row.Id == requestId && row.Generation == 1).Select(row => row.Status).SingleAsync());
        Assert.AreEqual(reviewFirst ? VolunteerRequestStatus.Approved : VolunteerRequestStatus.Pending, status);
        Assert.HasCount(reviewFirst ? 3 : 2, await fixture.AuditAsync());
        using var volunteer = await fixture.SignedInClientAsync(Volunteer);
        using var request = new HttpRequestMessage(HttpMethod.Post, Url("/" + VolunteerAccessRequestApi.Path));
        request.Headers.Add("RequestVerificationToken", await AdminShiftFixture.TokenAsync(volunteer));
        request.Headers.Add(VolunteerAccessRequestApi.AttemptHeader, Guid.NewGuid().ToString("D"));
        using var submission = await volunteer.SendAsync(request);
        if (priorDecline)
        {
            await ErrorAsync(submission, HttpStatusCode.Conflict, "REQUEST_DECLINED_FOR_EVENT");
        }
        else
        {
            Assert.AreEqual(HttpStatusCode.Created, submission.StatusCode);
            var newRequest = await DataAsync<VolunteerRequestSubmission>(submission);
            Assert.IsNotNull(newRequest.Receipt);
            Assert.AreNotEqual(requestId, newRequest.Receipt.RequestId);
        }
    }

    [TestMethod]
    public async Task NoCurrentEventRejectsFreshRevocationAndStalesTheOriginalConfirmation()
    {
        await using var fixture = await AdminShiftFixture.CreateAsync();
        await fixture.CreateAccountAsync(Admin, true);
        var id = await SeedOutstandingAsync(fixture, Volunteer);
        using var admin = await fixture.SignedInClientAsync(Admin);
        var preview = await ContextAsync(admin, EmailApproval, id);
        await CloseEventAsync(fixture);
        using var noEvent = await admin.GetAsync(ContextUrl(EmailApproval, id));
        await ErrorAsync(noEvent, HttpStatusCode.Conflict, "NO_CURRENT_EVENT");
        var attempt = new VolunteerRemovalRequest(preview.Confirmation, RevokeApproval, Guid.NewGuid());
        using var stale = await PostAsync(admin, Route, attempt);
        await ErrorAsync(stale, HttpStatusCode.Conflict, "REMOVAL_CONTEXT_STALE");
        using var noReceipt = await admin.GetAsync(Url(Route + "/attempts/" + attempt.AttemptId));
        await ErrorAsync(noReceipt, HttpStatusCode.NotFound, "NOT_FOUND");
        Assert.HasCount(0, await fixture.AuditAsync());
    }

    [TestMethod]
    public async Task AlreadyRestrictedTargetKeepsItsRestrictionAndOnlyOffersTheApplicableChoice()
    {
        await using var fixture = await AdminShiftFixture.CreateAsync();
        await fixture.CreateAccountAsync(Admin, true);
        var account = await fixture.CreateAccountAsync(Volunteer, false, VolunteerAuthorization.VolunteerRestrictedRole);
        await fixture.SeedVolunteerGrantAsync(account);
        using var admin = await fixture.SignedInClientAsync(Admin);
        var preview = await ContextAsync(admin, Account, account);
        Assert.IsTrue(preview.Restricted);
        CollectionAssert.AreEqual(new[] { RemoveRoleAndRestrict }, preview.AllowedChoices.ToArray());
        using var invalid = await PostAsync(admin, Route,
            new VolunteerRemovalRequest(preview.Confirmation, RemoveRole, Guid.NewGuid()));
        await ErrorAsync(invalid, HttpStatusCode.UnprocessableEntity, "VALIDATION_FAILED");
        using var valid = await PostAsync(admin, Route,
            new VolunteerRemovalRequest(preview.Confirmation, RemoveRoleAndRestrict, Guid.NewGuid()));
        Assert.IsTrue((await DataAsync<VolunteerRemovalResult>(valid)).Restricted);
        Assert.HasCount(1, await fixture.AuditAsync());
        var finished = await ContextAsync(admin, Account, account);
        using var noOp = await PostAsync(admin, Route,
            new VolunteerRemovalRequest(finished.Confirmation, RemoveRoleAndRestrict, Guid.NewGuid()));
        Assert.AreEqual(AlreadyRemoved, (await DataAsync<VolunteerRemovalResult>(noOp)).Outcome);
        Assert.HasCount(1, await fixture.AuditAsync());
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task RolloverFixtureKeepsRemovalBoundToTheOriginalEvent(bool removeFirst)
    {
        await using var fixture = await AdminShiftFixture.CreateAsync();
        await fixture.CreateAccountAsync(Admin, true);
        var account = await fixture.CreateAccountAsync(Volunteer, false);
        await fixture.SeedVolunteerGrantAsync(account);
        using var admin = await fixture.SignedInClientAsync(Admin);
        var preview = await ContextAsync(admin, Account, account);
        var attempt = new VolunteerRemovalRequest(preview.Confirmation, RemoveRole, Guid.NewGuid());
        if (removeFirst)
        {
            using var removal = await PostAsync(admin, Route, attempt);
            Assert.AreEqual(fixture.EventId, (await DataAsync<VolunteerRemovalResult>(removal)).EventId);
        }
        await CloseEventAsync(fixture);
        var next = ReFrog.Server.Tests.Info.EventConfigServiceTests.Event(ReFrogEventStatus.Planned, 2028);
        await fixture.Host.WithAsync<InfoDbContext>(db =>
        {
            db.Events.Add(next);
            return db.SaveChangesAsync();
        });
        await fixture.Host.WithAsync<AuthDbContext>(db =>
        {
            db.VolunteerEventAccesses.Add(new VolunteerEventAccess
            {
                AccountId = account,
                EventId = next.Id,
                GrantedAt = AdminShiftFixture.Now,
            });
            return db.SaveChangesAsync();
        });
        using var result = await PostAsync(admin, Route, attempt);
        using var recovery = await admin.GetAsync(Url(Route + "/attempts/" + attempt.AttemptId));
        if (removeFirst)
        {
            var historical = await DataAsync<VolunteerRemovalResult>(recovery);
            Assert.AreEqual(fixture.EventId, historical.EventId);
            Assert.AreEqual(historical, await DataAsync<VolunteerRemovalResult>(result));
        }
        else
        {
            await ErrorAsync(result, HttpStatusCode.Conflict, "REMOVAL_CONTEXT_STALE");
            await ErrorAsync(recovery, HttpStatusCode.NotFound, "NOT_FOUND");
        }
        await fixture.Host.WithAsync<AuthDbContext>(async db =>
        {
            Assert.IsNull((await db.VolunteerEventAccesses.SingleAsync(row => row.EventId == next.Id)).RevokedAt);
            Assert.AreEqual(removeFirst, await db.VolunteerEventAccesses.AnyAsync(row =>
                row.EventId == fixture.EventId && row.RevokedAt != null));
        });
        Assert.HasCount(removeFirst ? 1 : 0, await fixture.AuditAsync());
    }

    [TestMethod]
    public async Task RestrictionAppliesToTheNextRequestAfterAnAuthorizedOperationFinishes()
    {
        var gate = new VerificationGate();
        await using var fixture = await AdminShiftFixture.CreateAsync(services => services.AddSingleton(gate)
            .AddScoped<EfTcuVerificationReader>().AddScoped<ITcuVerificationReader, PausedVerificationReader>());
        await fixture.CreateAccountAsync(Admin, true);
        var account = await fixture.CreateAccountAsync(Volunteer, false);
        await fixture.SeedVolunteerGrantAsync(account);
        await fixture.Host.WithAsync<AuthDbContext>(db =>
        {
            db.TcuEmailVerifications.Add(new TcuEmailVerification
            {
                AccountId = account,
                NormalizedEmail = "VOLUNTEER@TCU.EDU",
                VerifiedAt = AdminShiftFixture.Now.AddDays(-1),
            });
            return db.SaveChangesAsync();
        });
        using var admin = await fixture.SignedInClientAsync(Admin);
        using var volunteer = await fixture.SignedInClientAsync(Volunteer);
        var preview = await ContextAsync(admin, Account, account);
        const string route = "/api/v1/me/tcu-email/verification";
        var authorized = PostAsync(volunteer, route, new VerifyTcuCodeRequest("123456"));
        try
        {
            await gate.Reached.Task.WaitAsync(TimeSpan.FromSeconds(15));
            using var removal = await PostAsync(admin, Route,
                new VolunteerRemovalRequest(preview.Confirmation, RemoveRoleAndRestrict, Guid.NewGuid()));
            Assert.AreEqual(Removed, (await DataAsync<VolunteerRemovalResult>(removal)).Outcome);
        }
        finally
        {
            gate.Release.TrySetResult();
        }
        using var finished = await authorized;
        Assert.IsTrue((await DataAsync<TcuVerificationResponse>(finished)).Eligible);
        using var next = await PostAsync(volunteer, route, new VerifyTcuCodeRequest("123456"));
        Assert.AreEqual(HttpStatusCode.Forbidden, next.StatusCode);
    }

    [TestMethod]
    public async Task UnreadableAdministratorAuthorizationRefusesEveryRoute()
    {
        var fault = new AuthorizationFault();
        await using var fixture = await AdminShiftFixture.CreateAsync(services =>
            services.ConfigureDbContext<AuthDbContext>((_, options) => options.AddInterceptors(fault)));
        await fixture.CreateAccountAsync(Admin, true);
        using var admin = await fixture.SignedInClientAsync(Admin);
        var token = await AdminShiftFixture.TokenAsync(admin);
        fault.Enabled = true;
        foreach (var path in new[] { "/targets", "/context", "/attempts/" + Guid.NewGuid() })
        {
            using var refusal = await admin.GetAsync(Url(Route + path));
            await ErrorAsync(refusal, HttpStatusCode.ServiceUnavailable, "AUTHENTICATION_UNAVAILABLE");
        }
        using var request = new HttpRequestMessage(HttpMethod.Post, Url(Route))
        {
            Content = JsonContent.Create(new VolunteerRemovalRequest(null, null, Guid.Empty)),
        };
        request.Headers.Add("RequestVerificationToken", token);
        using var post = await admin.SendAsync(request);
        await ErrorAsync(post, HttpStatusCode.ServiceUnavailable, "AUTHENTICATION_UNAVAILABLE");
        Assert.HasCount(0, await fixture.AuditAsync());
    }

    private static async Task<Guid> SeedOutstandingAsync(AdminShiftFixture fixture, string email)
    {
        var actor = await fixture.Host.WithAsync<AuthDbContext, Guid>(db =>
            db.Users.Where(user => user.Email == Admin).Select(user => user.Id).SingleAsync());
        var id = Guid.NewGuid();
        await fixture.Host.WithAsync<AuthDbContext>(db =>
        {
            var key = email.ToUpperInvariant();
            db.VolunteerEmailApprovalKeys.Add(new VolunteerEmailApprovalKey { EventId = fixture.EventId, NormalizedEmail = key });
            db.VolunteerEmailApprovals.Add(new VolunteerEmailApproval
            {
                Id = id,
                EventId = fixture.EventId,
                NormalizedEmail = key,
                ApprovingAdministratorId = actor,
                ApprovedAt = AdminShiftFixture.Now,
                Disposition = VolunteerEmailApprovalDisposition.Outstanding,
            });
            return db.SaveChangesAsync();
        });
        return id;
    }

    private static Task CloseEventAsync(AdminShiftFixture fixture) => fixture.Host.WithAsync<InfoDbContext>(async db =>
    {
        var current = await db.Events.SingleAsync(row => row.Id == fixture.EventId);
        current.Status = ReFrogEventStatus.Closed;
        await db.SaveChangesAsync();
    });

    private static async Task<VolunteerEmailApprovalConfirmation> PrepareGrantAsync(HttpClient admin, Guid eventId, string email)
    {
        using var result = await PostAsync(admin, "/" + VolunteerEmailApprovalApi.Path + "/context",
            new PrepareVolunteerEmailApprovalRequest(eventId, email));
        return await DataAsync<VolunteerEmailApprovalConfirmation>(result);
    }

    private static async Task<VolunteerRemovalContext> ContextAsync(HttpClient client, string kind, Guid id)
    {
        using var response = await client.GetAsync(ContextUrl(kind, id));
        return await DataAsync<VolunteerRemovalContext>(response);
    }

    private static Uri ContextUrl(string kind, Guid id) => Url($"{Route}/context?targetKind={kind}&targetId={id}");

    private static Uri Url(string path) => new(path, UriKind.Relative);

    private static async Task<HttpResponseMessage> PostAsync<T>(HttpClient client, string path, T body)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, Url(path)) { Content = JsonContent.Create(body) };
        request.Headers.Add("RequestVerificationToken", await AdminShiftFixture.TokenAsync(client));
        return await client.SendAsync(request);
    }

    private static async Task<T> DataAsync<T>(HttpResponseMessage response) where T : class
    {
        var body = await response.Content.ReadFromJsonAsync<ApiResponse<T>>();
        Assert.IsTrue(response.IsSuccessStatusCode, $"{response.StatusCode}: {body?.Error?.Code}");
        Assert.IsNotNull(body?.Data);
        return body.Data;
    }

    private static async Task ErrorAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        Assert.AreEqual(status, response.StatusCode);
        Assert.AreEqual(code, (await response.Content.ReadFromJsonAsync<ApiResponse<object>>())?.Error?.Code);
    }

    private sealed class SaveFault(bool commit)
    {
        public bool Commit { get; } = commit;
        public bool Enabled { get; set; } = true;
    }

    private sealed class RemovalGate : DbCommandInterceptor
    {
        public bool Armed { get; set; }
        public bool ObserveClaim { get; init; }
        public bool ObserveSignup { get; init; }
        public TaskCompletionSource Reached { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource CompetitorReached { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            var text = command.CommandText;
            if (Reached.Task.IsCompleted &&
                (text.Contains("IX_ReFrogEvents_CurrentEvent", StringComparison.Ordinal) ||
                 ObserveClaim && (text.Contains("[AspNetUsers]", StringComparison.Ordinal) ||
                    text.Contains("[VolunteerEmailApprovals]", StringComparison.Ordinal)) ||
                 ObserveSignup && text.Contains("[AspNetUsers] WITH (UPDLOCK, HOLDLOCK)", StringComparison.Ordinal)))
            {
                CompetitorReached.TrySetResult();
            }
            return ValueTask.FromResult(result);
        }

        public override async ValueTask<DbDataReader> ReaderExecutedAsync(
            DbCommand command, CommandExecutedEventData eventData, DbDataReader result,
            CancellationToken cancellationToken = default)
        {
            if (Armed && ObserveSignup &&
                command.CommandText.Contains("INSERT INTO [vol].[ShiftAssignments]", StringComparison.Ordinal) &&
                Reached.TrySetResult())
            {
                await Release.Task.WaitAsync(TimeSpan.FromSeconds(20), cancellationToken);
            }
            return result;
        }
    }

    private static Task<AdminShiftFixture> GatedFixtureAsync(RemovalGate gate) =>
        AdminShiftFixture.CreateAsync(services =>
        {
            services.AddSingleton(gate).AddScoped<EfAdminAuditLog>().AddScoped<IAdminAuditLog, PausedAuditLog>();
            services.ConfigureDbContext<InfoDbContext>((_, options) => options.AddInterceptors(gate));
            if (gate.ObserveClaim || gate.ObserveSignup)
            {
                services.ConfigureDbContext<AuthDbContext>((_, options) => options.AddInterceptors(gate));
            }
            if (gate.ObserveSignup)
            {
                services.ConfigureDbContext<VolDbContext>((_, options) => options.AddInterceptors(gate));
            }
        });

    private static async Task<(TFirst First, TSecond Second)> RaceAsync<TFirst, TSecond>(
        RemovalGate gate, Func<Task<TFirst>> first, Func<Task<TSecond>> second)
    {
        gate.Armed = true;
        var winning = first();
        await gate.Reached.Task.WaitAsync(TimeSpan.FromSeconds(15));
        var competing = second();
        try
        {
            await gate.CompetitorReached.Task.WaitAsync(TimeSpan.FromSeconds(15));
            Assert.IsFalse(competing.IsCompleted);
        }
        finally
        {
            gate.Release.TrySetResult();
        }
        return (await winning, await competing);
    }

    private sealed class AuthorizationFault : DbCommandInterceptor
    {
        public bool Enabled { get; set; }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default) =>
            Enabled && command.CommandText.Contains("[AspNetRoles]", StringComparison.Ordinal)
                ? throw new InvalidOperationException("Controlled role lookup failure.")
                : ValueTask.FromResult(result);
    }

    private sealed class VerificationGate
    {
        public TaskCompletionSource Reached { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    private sealed class PausedVerificationReader(EfTcuVerificationReader reader, VerificationGate gate)
        : ITcuVerificationReader
    {
        public async Task<TcuVerificationState> ForAccountAsync(Guid accountId, CancellationToken cancellationToken)
        {
            gate.Reached.TrySetResult();
            await gate.Release.Task.WaitAsync(TimeSpan.FromSeconds(20), cancellationToken);
            return await reader.ForAccountAsync(accountId, cancellationToken);
        }
    }

    private sealed class PausedAuditLog(EfAdminAuditLog audit, RemovalGate gate) : IAdminAuditLog
    {
        public void Record(Guid actorAccountId, string action, string targetType, string targetId) =>
            audit.Record(actorAccountId, action, targetType, targetId);

        public async Task SaveAsync(CancellationToken cancellationToken)
        {
            await audit.SaveAsync(cancellationToken);
            if (gate.Armed && gate.Reached.TrySetResult())
            {
                await gate.Release.Task.WaitAsync(TimeSpan.FromSeconds(20), cancellationToken);
            }
        }
    }

    private sealed class FaultingAuditLog(EfAdminAuditLog audit, SqlUnitOfWork unitOfWork, SaveFault fault) : IAdminAuditLog
    {
        public void Record(Guid actorAccountId, string action, string targetType, string targetId) =>
            audit.Record(actorAccountId, action, targetType, targetId);

        public async Task SaveAsync(CancellationToken cancellationToken)
        {
            await audit.SaveAsync(cancellationToken);
            if (fault.Enabled && fault.Commit)
            {
                await unitOfWork.Current!.CommitAsync(cancellationToken);
            }
            else if (fault.Enabled)
            {
                throw new InvalidOperationException("Controlled failure after saving audit.");
            }
        }
    }
}
