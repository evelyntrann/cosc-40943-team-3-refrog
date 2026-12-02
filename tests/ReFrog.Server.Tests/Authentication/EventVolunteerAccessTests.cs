using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ReFrog.Server.Features.Authentication;
using ReFrog.Server.Features.Authentication.Persistence;
using ReFrog.Server.Features.Info;
using ReFrog.Server.Features.Info.Persistence;
using ReFrog.Server.Features.Volunteer;
using ReFrog.Server.Persistence;
using ReFrog.Server.Tests.Support;

namespace ReFrog.Server.Tests.Authentication;

[TestClass]
public sealed class EventVolunteerAccessTests
{
    [TestMethod]
    [DataRow(2027, 3, 14, 5)]
    [DataRow(2027, 11, 7, 6)]
    public void CutoffIsNextChicagoMidnightAcrossDaylightSaving(int year, int month, int day, int utcHour)
    {
        var lastDay = new DateOnly(year, month, day);
        var item = new ConfiguredEvent(Guid.NewGuid(), year, lastDay, lastDay, ReFrogEventStatus.Active);
        var nextDayUtc = new DateTimeOffset(lastDay.AddDays(1).ToDateTime(new TimeOnly(utcHour, 0)), TimeSpan.Zero);

        Assert.AreEqual(nextDayUtc, item.VolunteerAccessEndsAt);
    }

    [TestMethod]
    public async Task GrantEndsExactlyAtTheCutoffAndCannotAuthorizeAnotherEvent()
    {
        await using var fixture = await AffiliationFixture.CreateAsync();
        var account = await fixture.CreateVolunteerAsync("volunteer@example.test");
        var current = await CurrentEventAsync(fixture);
        var wrongEvent = await fixture.Host.WithAsync<InfoDbContext, Guid>(async db =>
        {
            var other = new ReFrogEvent
            {
                Id = Guid.NewGuid(),
                EventYear = 2026,
                StartDate = new DateOnly(2026, 4, 26),
                EndDate = new DateOnly(2026, 5, 4),
                Status = ReFrogEventStatus.Closed,
                DailyOperatingHoursDescription = "Test hours",
                CampusOverview = "Test event",
            };
            db.Events.Add(other);
            await db.SaveChangesAsync();
            return other.Id;
        });
        fixture.Clock.Advance(current.VolunteerAccessEndsAt - fixture.Clock.GetUtcNow() - TimeSpan.FromTicks(1));
        await using var scope = fixture.Host.Factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var events = services.GetRequiredService<EventConfigService>();
        var access = services.GetRequiredService<IEventVolunteerAccessProvider>();
        var currentAccess = services.GetRequiredService<IVolunteerAccessStateProvider>();

        Assert.AreEqual(new EventVolunteerAccess(VolunteerAccessState.None, 0),
            await access.ForEventAsync(account, wrongEvent, CancellationToken.None));
        Assert.AreEqual(VolunteerAccessState.RoleActive, await currentAccess.CurrentStateAsync(account, CancellationToken.None));

        fixture.Clock.Advance(TimeSpan.FromTicks(1));
        var unitOfWork = services.GetRequiredService<SqlUnitOfWork>();
        await using var tx = await unitOfWork.BeginAsync(CancellationToken.None);
        var locked = await events.GetCurrentEventForUpdateAsync(CancellationToken.None);
        Assert.AreEqual(current.VolunteerAccessEndsAt, locked?.VolunteerAccessEndsAt);
        Assert.AreEqual(current.VolunteerAccessEndsAt,
            (await events.FindEventAsync(current.Id, CancellationToken.None))?.VolunteerAccessEndsAt);
        Assert.AreEqual(new EventVolunteerAccess(VolunteerAccessState.None, 0),
            await access.ForEventForUpdateAsync(account, current.Id, CancellationToken.None));
        Assert.AreEqual(new VolunteerAccessEndEvidence(current.Id, 0, VolunteerAccessEndReason.Expired,
                current.VolunteerAccessEndsAt),
            await access.EndEvidenceForUpdateAsync(account, current.Id, 0, CancellationToken.None));
        Assert.IsNull(await access.EndEvidenceForUpdateAsync(account, current.Id, 1, CancellationToken.None));
        await tx.CommitAsync(CancellationToken.None);

        fixture.Clock.Advance(TimeSpan.FromTicks(1));
        Assert.AreEqual(VolunteerAccessState.None, await currentAccess.CurrentStateAsync(account, CancellationToken.None));
    }

    [TestMethod]
    public async Task RevocationEvidenceIsBoundToTheOriginalGeneration()
    {
        await using var fixture = await AffiliationFixture.CreateAsync();
        var account = await fixture.CreateVolunteerAsync("removed@example.test");
        var current = await CurrentEventAsync(fixture);
        var now = fixture.Clock.GetUtcNow();
        await fixture.Host.WithAsync<AuthDbContext>(async db =>
        {
            var original = await db.VolunteerEventAccesses.SingleAsync();
            original.RevokedAt = now;
            db.VolunteerEventAccesses.Add(new VolunteerEventAccess
            {
                AccountId = account,
                EventId = current.Id,
                Generation = 1,
            });
            await db.SaveChangesAsync();
        });

        await using var scope = fixture.Host.Factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var access = services.GetRequiredService<IEventVolunteerAccessProvider>();
        var unitOfWork = services.GetRequiredService<SqlUnitOfWork>();
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() =>
            access.ForEventForUpdateAsync(account, current.Id, CancellationToken.None));
        await using var tx = await unitOfWork.BeginAsync(CancellationToken.None);
        await services.GetRequiredService<EventConfigService>().GetCurrentEventForUpdateAsync(CancellationToken.None);
        Assert.AreEqual(new EventVolunteerAccess(VolunteerAccessState.None, 1),
            await access.ForEventForUpdateAsync(account, current.Id, CancellationToken.None));
        Assert.AreEqual(new VolunteerAccessEndEvidence(current.Id, 0, VolunteerAccessEndReason.Removed, now),
            await access.EndEvidenceForUpdateAsync(account, current.Id, 0, CancellationToken.None));
        Assert.IsNull(await access.EndEvidenceForUpdateAsync(account, current.Id, 1, CancellationToken.None));
        await tx.CommitAsync(CancellationToken.None);
    }

    [TestMethod]
    public async Task MissingEventForABoundGrantMakesAccessUnavailable()
    {
        await using var fixture = await AffiliationFixture.CreateAsync();
        var account = await fixture.CreateAccountAsync("missing-event@example.test");
        var invalidEventId = Guid.NewGuid();
        await fixture.Host.WithAsync<AuthDbContext>(db =>
        {
            db.VolunteerEventAccesses.Add(new VolunteerEventAccess
            {
                AccountId = account,
                EventId = invalidEventId,
                GrantedAt = AffiliationFixture.Now,
            });
            return db.SaveChangesAsync();
        });

        await using var scope = fixture.Host.Factory.Services.CreateAsyncScope();
        var access = scope.ServiceProvider.GetRequiredService<IEventVolunteerAccessProvider>();
        await Assert.ThrowsExactlyAsync<AccessStateUnavailableException>(() =>
            access.ForEventAsync(account, invalidEventId, CancellationToken.None));
    }

    [TestMethod]
    public async Task SharedWriterGrantsOnlyTheLockedExpectedGeneration()
    {
        await using var fixture = await AffiliationFixture.CreateAsync();
        await fixture.CreateVolunteerAsync("event-seed@example.test");
        var account = await fixture.CreateAccountAsync("new-volunteer@example.test");
        var current = await CurrentEventAsync(fixture);

        await using var scope = fixture.Host.Factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var unitOfWork = services.GetRequiredService<SqlUnitOfWork>();
        var events = services.GetRequiredService<EventConfigService>();
        var reader = services.GetRequiredService<IEventVolunteerAccessProvider>();
        var writer = services.GetRequiredService<IEventVolunteerAccessWriter>();
        await using var tx = await unitOfWork.BeginAsync(CancellationToken.None);
        await events.GetCurrentEventForUpdateAsync(CancellationToken.None);
        Assert.AreEqual(new EventVolunteerAccess(VolunteerAccessState.None, 0),
            await reader.ForEventForUpdateAsync(account, current.Id, CancellationToken.None));
        Assert.AreEqual(VolunteerGrantOutcome.StaleGeneration,
            await writer.GrantForUpdateAsync(account, current.Id, 1, AffiliationFixture.Now, CancellationToken.None));
        Assert.AreEqual(VolunteerGrantOutcome.Granted,
            await writer.GrantForUpdateAsync(account, current.Id, 0, AffiliationFixture.Now, CancellationToken.None));
        Assert.AreEqual(VolunteerGrantOutcome.Existing,
            await writer.GrantForUpdateAsync(account, current.Id, 0, AffiliationFixture.Now, CancellationToken.None));
        await tx.CommitAsync(CancellationToken.None);

        Assert.AreEqual(new EventVolunteerAccess(VolunteerAccessState.RoleActive, 0),
            await reader.ForEventAsync(account, current.Id, CancellationToken.None));
    }

    private static async Task<ConfiguredEvent> CurrentEventAsync(AffiliationFixture fixture) =>
        (await fixture.WithServicesAsync(services =>
            services.GetRequiredService<EventConfigService>().GetCurrentEventAsync(CancellationToken.None)))!;
}
