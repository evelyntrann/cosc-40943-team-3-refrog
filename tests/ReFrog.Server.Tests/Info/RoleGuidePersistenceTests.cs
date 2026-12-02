using Microsoft.EntityFrameworkCore;
using ReFrog.Server.Features.Info.Persistence;
using ReFrog.Server.Tests.Support;

namespace ReFrog.Server.Tests.Info;

[TestClass]
public sealed class RoleGuidePersistenceTests
{
    [TestMethod]
    [DataRow("duplicate")]
    [DataRow("role")]
    [DataRow("case")]
    [DataRow("spaces")]
    [DataRow("event")]
    [DataRow("steps")]
    [DataRow("faqs")]
    public async Task DatabaseRejectsInvalidGuides(string violation)
    {
        await using var host = await SqlTestHost.CreateAsync(DateTimeOffset.UnixEpoch);
        var active = SampleEvent();
        await host.WithAsync<InfoDbContext>(async db =>
        {
            db.Events.Add(active);
            db.Guidelines.Add(SampleGuide(active.Id));
            await db.SaveChangesAsync();
        });
        var invalid = SampleGuide(active.Id);
        switch (violation)
        {
            case "role": invalid.TargetRole = "ALL"; break;
            case "case": invalid.TargetRole = "donor"; break;
            case "spaces": invalid.TargetRole = "DONOR "; break;
            case "event": invalid.EventId = Guid.NewGuid(); break;
            case "steps": invalid.TargetRole = "SHOPPER"; invalid.DetailedStepsJson = "{}"; break;
            case "faqs": invalid.TargetRole = "SHOPPER"; invalid.FaqsJson = "invalid"; break;
        }

        await Assert.ThrowsExactlyAsync<DbUpdateException>(() => host.WithAsync<InfoDbContext>(db =>
        {
            db.Guidelines.Add(invalid);
            return db.SaveChangesAsync();
        }));
    }

    internal static ReFrogEvent SampleEvent(string status = ReFrogEventStatus.Active) => new()
    {
        Id = Guid.NewGuid(),
        EventYear = 2027,
        StartDate = new DateOnly(2027, 5, 3),
        EndDate = new DateOnly(2027, 5, 8),
        Status = status,
        DailyOperatingHoursDescription = "Sample hours",
        CampusOverview = "Sample overview",
    };

    internal static EventGuideline SampleGuide(Guid eventId, string role = "DONOR") => new()
    {
        Id = Guid.NewGuid(),
        EventId = eventId,
        TargetRole = role,
        Title = $"Sample {role}",
        SummaryText = $"Sample summary {role}",
        DetailedStepsJson = "[{\"title\":\"Sample step\",\"body\":\"Sample instructions\"}]",
        RulesSummary = "Sample rules",
        FaqsJson = "[{\"question\":\"Sample question?\",\"answer\":\"Sample answer\"}]",
    };
}
