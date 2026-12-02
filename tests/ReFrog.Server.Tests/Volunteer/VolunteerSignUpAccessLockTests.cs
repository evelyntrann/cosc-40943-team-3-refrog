using System.Data.Common;
using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using ReFrog.Contracts.Api;
using ReFrog.Contracts.Volunteer;
using ReFrog.Server.Features.Administration;
using ReFrog.Server.Features.Authentication;
using ReFrog.Server.Features.Authentication.Persistence;
using ReFrog.Server.Features.Volunteer;
using ReFrog.Server.Features.Volunteer.Persistence;
using ReFrog.Server.Persistence;
using ReFrog.Server.Tests.Administration;

namespace ReFrog.Server.Tests.Volunteer;

[TestClass]
public sealed class VolunteerSignUpAccessLockTests
{
    private const string Email = "signup-lock@example.test";

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public async Task ReleaseFutureHoldsUsesTheCallersTransaction(bool commit)
    {
        await using var fixture = await AdminShiftFixture.CreateAsync();
        var account = await SeedAccountAsync(fixture);
        var shift = await fixture.SeedShiftAsync(requiredCount: 1);
        await fixture.SeedAssignmentAsync(shift.Id, account, AssignmentStatus.Active);

        await using (var scope = fixture.Host.Factory.Services.CreateAsyncScope())
        {
            var services = scope.ServiceProvider;
            var unit = services.GetRequiredService<SqlUnitOfWork>();
            await using var tx = await unit.BeginAsync(CancellationToken.None);
            await LockAccountAsync(services, fixture, account);
            await services.GetRequiredService<AssignmentService>()
                .ReleaseFutureHoldsAsync(account, fixture.EventId, CancellationToken.None);
            if (commit)
            {
                await tx.CommitAsync(CancellationToken.None);
            }
        }

        Assert.AreEqual(commit ? AssignmentStatus.Cancelled : AssignmentStatus.Active,
            (await fixture.AssignmentsAsync(shift.Id)).Single().Status);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public async Task RemovalFirstMakesSignUpSeeTheCommittedAccess(bool restrict)
    {
        var watch = new AccountLockWatch();
        await using var fixture = await CreateAsync(watch);
        var account = await SeedAccountAsync(fixture);
        var shift = await fixture.SeedShiftAsync(requiredCount: 1);
        using var client = await fixture.SignedInClientAsync(Email);

        await using var scope = fixture.Host.Factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        await using var tx = await services.GetRequiredService<SqlUnitOfWork>().BeginAsync(CancellationToken.None);
        await LockAccountAsync(services, fixture, account);
        watch.Enabled = true;

        var signup = client.PostAsync($"/api/v1/shifts/{shift.Id}/assignments", null);
        await watch.Reached.Task.WaitAsync(TimeSpan.FromSeconds(15));
        Assert.IsFalse(signup.IsCompleted);
        await StageRemovalAsync(services, fixture, account, restrict);
        await tx.CommitAsync(CancellationToken.None);

        using var response = await signup;
        var answer = await response.Content.ReadFromJsonAsync<ApiResponse<SignUpResultDto>>();
        var rows = await fixture.AssignmentsAsync(shift.Id);
        if (restrict)
        {
            Assert.AreEqual(HttpStatusCode.Forbidden, response.StatusCode);
            Assert.AreEqual("VOLUNTEER_ACCESS_INACTIVE", answer?.Error?.Code);
            Assert.IsEmpty(rows);
        }
        else
        {
            Assert.AreEqual(HttpStatusCode.Created, response.StatusCode);
            Assert.AreEqual(AssignmentStatus.Pending, answer?.Data?.Status);
            Assert.AreEqual(0, answer?.Data?.OpenSlots);
            Assert.AreEqual(AssignmentStatus.Pending, rows.Single().Status);
        }
    }

    [TestMethod]
    public async Task SignUpFirstLeavesTheCommittedHoldVisibleToRemoval()
    {
        var watch = new AccountLockWatch();
        var pause = new PauseAssignmentSave();
        await using var fixture = await CreateAsync(watch, pause);
        var account = await SeedAccountAsync(fixture);
        var shift = await fixture.SeedShiftAsync(requiredCount: 1);
        using var client = await fixture.SignedInClientAsync(Email);

        var signup = client.PostAsync($"/api/v1/shifts/{shift.Id}/assignments", null);
        await pause.Reached.Task.WaitAsync(TimeSpan.FromSeconds(15));
        watch.Enabled = true;
        var removal = RemoveAndReleaseAsync(fixture, account, shift.Id);
        try
        {
            await watch.Reached.Task.WaitAsync(TimeSpan.FromSeconds(15));
            Assert.IsFalse(removal.IsCompleted);
        }
        finally
        {
            pause.Release.TrySetResult();
        }

        using var response = await signup;
        Assert.AreEqual(HttpStatusCode.Created, response.StatusCode);
        await removal;
        Assert.AreEqual(AssignmentStatus.Cancelled, (await fixture.AssignmentsAsync(shift.Id)).Single().Status);
        using var retry = await client.PostAsync($"/api/v1/shifts/{shift.Id}/assignments", null);
        Assert.AreEqual(HttpStatusCode.Forbidden, retry.StatusCode);
    }

    [TestMethod]
    public async Task UnavailableLockedAccessDoesNotCreateAPendingHold()
    {
        var watch = new AccountLockWatch { Fail = true };
        await using var fixture = await CreateAsync(watch);
        await fixture.CreateAccountAsync(Email, isAdministrator: false);
        var shift = await fixture.SeedShiftAsync();
        using var client = await fixture.SignedInClientAsync(Email);
        watch.Enabled = true;

        using var response = await client.PostAsync($"/api/v1/shifts/{shift.Id}/assignments", null);

        Assert.AreEqual(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.AreEqual("ACCESS_UNAVAILABLE",
            (await response.Content.ReadFromJsonAsync<ApiResponse<SignUpResultDto>>())?.Error?.Code);
        Assert.IsEmpty(await fixture.AssignmentsAsync(shift.Id));
    }

    private static Task<AdminShiftFixture> CreateAsync(AccountLockWatch watch, PauseAssignmentSave? pause = null) =>
        AdminShiftFixture.CreateAsync(services =>
        {
            services.ConfigureDbContext<AuthDbContext>((_, options) => options.AddInterceptors(watch));
            if (pause is not null)
            {
                services.ConfigureDbContext<VolDbContext>((_, options) => options.AddInterceptors(pause));
            }
        });

    private static async Task<Guid> SeedAccountAsync(AdminShiftFixture fixture)
    {
        await fixture.CreateAccountAsync("restriction-role-seed@example.test", false,
            VolunteerAuthorization.VolunteerRestrictedRole);
        var id = await fixture.CreateAccountAsync(Email, false, VolunteerAuthorization.VolunteerRole);
        await fixture.SeedVolunteerGrantAsync(id);
        return id;
    }

    private static Task<EventVolunteerAccess> LockAccountAsync(
        IServiceProvider services, AdminShiftFixture fixture, Guid account) =>
        services.GetRequiredService<IEventVolunteerAccessProvider>()
            .ForEventForUpdateAsync(account, fixture.EventId, CancellationToken.None);

    private static async Task StageRemovalAsync(
        IServiceProvider services, AdminShiftFixture fixture, Guid account, bool restrict)
    {
        var auth = services.GetRequiredService<AuthDbContext>();
        var grant = await auth.VolunteerEventAccesses.SingleAsync(row => row.AccountId == account);
        grant.RevokedAt = AdminShiftFixture.Now;
        auth.VolunteerEventAccesses.Add(new VolunteerEventAccess
        {
            AccountId = account,
            EventId = fixture.EventId,
            Generation = 1,
        });
        await auth.SaveChangesAsync();
        if (restrict)
        {
            var users = services.GetRequiredService<UserManager<AuthAccount>>();
            var user = await users.FindByIdAsync(account.ToString());
            Assert.IsNotNull(user);
            Assert.IsTrue((await users.AddToRoleAsync(user, VolunteerAuthorization.VolunteerRestrictedRole)).Succeeded);
        }
    }

    private static async Task RemoveAndReleaseAsync(AdminShiftFixture fixture, Guid account, Guid shift)
    {
        await using var scope = fixture.Host.Factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var uow = services.GetRequiredService<SqlUnitOfWork>();
        await using var tx = await uow.BeginAsync(CancellationToken.None);
        await LockAccountAsync(services, fixture, account);
        await StageRemovalAsync(services, fixture, account, restrict: true);
        await services.GetRequiredService<ShiftService>().LockForAssignmentAsync(shift, CancellationToken.None);
        var vol = services.GetRequiredService<VolDbContext>();
        await uow.EnlistAsync(vol, CancellationToken.None);
        var held = await vol.ShiftAssignments.SingleAsync(row => row.ShiftId == shift && row.VolunteerId == account);
        Assert.AreEqual(AssignmentStatus.Active, held.Status);
        held.Status = AssignmentStatus.Cancelled;
        held.CancelledAt = AdminShiftFixture.Now;
        await vol.SaveChangesAsync();
        await tx.CommitAsync(CancellationToken.None);
    }

    private sealed class AccountLockWatch : DbCommandInterceptor
    {
        public volatile bool Enabled;
        public bool Fail { get; init; }
        public TaskCompletionSource Reached { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            if (Enabled && command.CommandText.Contains("[AspNetUsers] WITH (UPDLOCK, HOLDLOCK)", StringComparison.Ordinal))
            {
                Reached.TrySetResult();
                if (Fail)
                {
                    throw new InvalidOperationException("Injected account lock failure.");
                }
            }

            return ValueTask.FromResult(result);
        }
    }

    private sealed class PauseAssignmentSave : SaveChangesInterceptor
    {
        public TaskCompletionSource Reached { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (eventData.Context is VolDbContext vol &&
                vol.ChangeTracker.Entries<ShiftAssignment>().Any(row => row.State == EntityState.Added))
            {
                Reached.TrySetResult();
                await Release.Task.WaitAsync(TimeSpan.FromSeconds(15), cancellationToken);
            }

            return result;
        }
    }
}
