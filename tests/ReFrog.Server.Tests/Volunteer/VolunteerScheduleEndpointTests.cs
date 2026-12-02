using System.Net;
using System.Net.Http.Json;
using ReFrog.Contracts.Api;
using ReFrog.Contracts.Volunteer;
using ReFrog.Server.Features.Administration.Persistence;
using ReFrog.Server.Features.Volunteer;
using ReFrog.Server.Tests.Administration;

namespace ReFrog.Server.Tests.Volunteer;

// UC-VOL-view-schedule: VOL.md test rows "main", "pending hours", "2a", "hours",
// restricted/expired access to finishedHours (open question #10), and unauthenticated.
[TestClass]
public sealed class VolunteerScheduleEndpointTests
{
    private const string ApprovedVolunteer = "volunteer@example.org";
    private const string NewVolunteer = "newcomer@example.org";
    private const string OtherVolunteer = "other@example.org";
    private const string RestrictedVolunteer = "restricted@example.org";

    // UC-VOL-view-schedule main
    [TestMethod]
    public async Task ScheduleListsOnlyUpcomingActiveAndPendingShiftsOrderedByStartWithAddress()
    {
        await using var fixture = await AdminShiftFixture.CreateAsync();
        var volunteerId = await fixture.CreateAccountAsync(ApprovedVolunteer, isAdministrator: false, VolunteerAuthorization.VolunteerRole);
        var otherId = await fixture.CreateAccountAsync(OtherVolunteer, isAdministrator: false, VolunteerAuthorization.VolunteerRole);

        // Two upcoming shifts (later one seeded first to verify ordering), one ended shift, one cancelled, one other volunteer's
        var laterUpcoming = await CreateShiftAsync(fixture, fixture.Village,
            new DateTimeOffset(2027, 5, 4, 19, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2027, 5, 4, 22, 0, 0, TimeSpan.Zero));
        var earlierUpcoming = await CreateShiftAsync(fixture, fixture.Commons,
            new DateTimeOffset(2027, 5, 3, 19, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2027, 5, 3, 22, 0, 0, TimeSpan.Zero));
        var endedShift = await CreateShiftAsync(fixture, fixture.Commons,
            new DateTimeOffset(2027, 2, 1, 19, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2027, 2, 1, 22, 0, 0, TimeSpan.Zero));
        var cancelledUpcoming = await CreateShiftAsync(fixture, fixture.Commons,
            new DateTimeOffset(2027, 5, 5, 19, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2027, 5, 5, 22, 0, 0, TimeSpan.Zero));

        await fixture.SeedAssignmentAsync(laterUpcoming.Id, volunteerId, AssignmentStatus.Pending);
        await fixture.SeedAssignmentAsync(earlierUpcoming.Id, volunteerId, AssignmentStatus.Active);
        await fixture.SeedAssignmentAsync(endedShift.Id, volunteerId, AssignmentStatus.Active);
        await fixture.SeedAssignmentAsync(cancelledUpcoming.Id, volunteerId, AssignmentStatus.Cancelled);
        await fixture.SeedAssignmentAsync(cancelledUpcoming.Id, otherId, AssignmentStatus.Active);

        using var client = await fixture.SignedInClientAsync(ApprovedVolunteer);
        using var response = await client.GetAsync("/api/v1/me/schedule");

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        var envelope = await response.Content.ReadFromJsonAsync<ApiResponse<VolunteerScheduleDto>>();
        Assert.IsNotNull(envelope?.Data);

        Assert.HasCount(2, envelope.Data.UpcomingShifts);
        Assert.AreEqual(earlierUpcoming.Id, envelope.Data.UpcomingShifts[0].ShiftId);
        Assert.AreEqual("Commons", envelope.Data.UpcomingShifts[0].LocationName);
        Assert.IsFalse(string.IsNullOrWhiteSpace(envelope.Data.UpcomingShifts[0].LocationAddress));
        Assert.AreEqual(AssignmentStatus.Active, envelope.Data.UpcomingShifts[0].Status);

        Assert.AreEqual(laterUpcoming.Id, envelope.Data.UpcomingShifts[1].ShiftId);
        Assert.AreEqual("Village", envelope.Data.UpcomingShifts[1].LocationName);
        Assert.AreEqual(AssignmentStatus.Pending, envelope.Data.UpcomingShifts[1].Status);
    }

    // UC-VOL-view-schedule, hours
    [TestMethod]
    public async Task HoursSumEndedAndUpcomingActiveShiftsAndExcludeCancelled()
    {
        await using var fixture = await AdminShiftFixture.CreateAsync();
        var volunteerId = await fixture.CreateAccountAsync(ApprovedVolunteer, isAdministrator: false, VolunteerAuthorization.VolunteerRole);

        // Two ended 3-hour ACTIVE shifts -> finishedHours = 6
        var ended1 = await CreateShiftAsync(fixture, fixture.Commons,
            new DateTimeOffset(2027, 2, 1, 19, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2027, 2, 1, 22, 0, 0, TimeSpan.Zero));
        var ended2 = await CreateShiftAsync(fixture, fixture.Commons,
            new DateTimeOffset(2027, 2, 2, 19, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2027, 2, 2, 22, 0, 0, TimeSpan.Zero));
        // One upcoming 3-hour ACTIVE shift -> plannedHours = 3
        var upcoming = await CreateShiftAsync(fixture, fixture.Commons,
            new DateTimeOffset(2027, 5, 3, 19, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2027, 5, 3, 22, 0, 0, TimeSpan.Zero));
        // Cancelled ended and cancelled upcoming shifts -> neither
        var cancelledEnded = await CreateShiftAsync(fixture, fixture.Commons,
            new DateTimeOffset(2027, 2, 3, 19, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2027, 2, 3, 22, 0, 0, TimeSpan.Zero));
        var cancelledUpcoming = await CreateShiftAsync(fixture, fixture.Commons,
            new DateTimeOffset(2027, 5, 4, 19, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2027, 5, 4, 22, 0, 0, TimeSpan.Zero));

        await fixture.SeedAssignmentAsync(ended1.Id, volunteerId, AssignmentStatus.Active);
        await fixture.SeedAssignmentAsync(ended2.Id, volunteerId, AssignmentStatus.Active);
        await fixture.SeedAssignmentAsync(upcoming.Id, volunteerId, AssignmentStatus.Active);
        await fixture.SeedAssignmentAsync(cancelledEnded.Id, volunteerId, AssignmentStatus.Cancelled);
        await fixture.SeedAssignmentAsync(cancelledUpcoming.Id, volunteerId, AssignmentStatus.Cancelled);

        using var client = await fixture.SignedInClientAsync(ApprovedVolunteer);
        using var response = await client.GetAsync("/api/v1/me/schedule");

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        var envelope = await response.Content.ReadFromJsonAsync<ApiResponse<VolunteerScheduleDto>>();
        Assert.IsNotNull(envelope?.Data);
        Assert.AreEqual(6m, envelope.Data.FinishedHours);
        Assert.AreEqual(3m, envelope.Data.PlannedHours);
    }

    // UC-VOL-view-schedule, pending hours
    [TestMethod]
    public async Task PendingAssignmentsContributeNeitherFinishedNorPlannedHours()
    {
        await using var fixture = await AdminShiftFixture.CreateAsync();
        var volunteerId = await fixture.CreateAccountAsync(NewVolunteer, isAdministrator: false);

        var endedPending = await CreateShiftAsync(fixture, fixture.Commons,
            new DateTimeOffset(2027, 2, 1, 19, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2027, 2, 1, 22, 0, 0, TimeSpan.Zero));
        var upcomingPending = await CreateShiftAsync(fixture, fixture.Commons,
            new DateTimeOffset(2027, 5, 3, 19, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2027, 5, 3, 22, 0, 0, TimeSpan.Zero));

        await fixture.SeedAssignmentAsync(endedPending.Id, volunteerId, AssignmentStatus.Pending);
        await fixture.SeedAssignmentAsync(upcomingPending.Id, volunteerId, AssignmentStatus.Pending);

        using var client = await fixture.SignedInClientAsync(NewVolunteer);
        using var response = await client.GetAsync("/api/v1/me/schedule");

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        var envelope = await response.Content.ReadFromJsonAsync<ApiResponse<VolunteerScheduleDto>>();
        Assert.IsNotNull(envelope?.Data);
        Assert.HasCount(1, envelope.Data.UpcomingShifts);
        Assert.AreEqual(AssignmentStatus.Pending, envelope.Data.UpcomingShifts[0].Status);
        Assert.AreEqual(0m, envelope.Data.FinishedHours);
        Assert.AreEqual(0m, envelope.Data.PlannedHours);
    }

    // UC-VOL-view-schedule 2a + restricted account still sees finishedHours
    [TestMethod]
    public async Task NoUpcomingShiftsReturnsEmptyListAndPreservesFinishedHoursEvenWhenRestricted()
    {
        await using var fixture = await AdminShiftFixture.CreateAsync();
        var volunteerId = await fixture.CreateAccountAsync(RestrictedVolunteer, isAdministrator: false, VolunteerAuthorization.VolunteerRestrictedRole);

        var ended = await CreateShiftAsync(fixture, fixture.Commons,
            new DateTimeOffset(2027, 2, 1, 19, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2027, 2, 1, 22, 0, 0, TimeSpan.Zero));
        await fixture.SeedAssignmentAsync(ended.Id, volunteerId, AssignmentStatus.Active);

        using var client = await fixture.SignedInClientAsync(RestrictedVolunteer);
        using var response = await client.GetAsync("/api/v1/me/schedule");

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        var envelope = await response.Content.ReadFromJsonAsync<ApiResponse<VolunteerScheduleDto>>();
        Assert.IsNotNull(envelope?.Data);
        Assert.IsEmpty(envelope.Data.UpcomingShifts);
        Assert.AreEqual(3m, envelope.Data.FinishedHours);
        Assert.AreEqual(0m, envelope.Data.PlannedHours);
    }

    [TestMethod]
    public async Task UnauthenticatedScheduleRequestReturnsUnauthorized()
    {
        await using var fixture = await AdminShiftFixture.CreateAsync();
        var client = fixture.Host.CreateClient();

        using var response = await client.GetAsync("/api/v1/me/schedule");
        Assert.AreEqual(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    private static async Task<Shift> CreateShiftAsync(
        AdminShiftFixture fixture, Guid locationId, DateTimeOffset startsAt, DateTimeOffset endsAt)
    {
        var shift = new Shift
        {
            Id = Guid.NewGuid(),
            EventId = fixture.EventId,
            LocationId = locationId,
            StartsAt = startsAt,
            EndsAt = endsAt,
            RequiredCount = 2,
            CreateRequestId = Guid.NewGuid(),
            CreatedByAccountId = Guid.NewGuid(),
            CreatedAt = AdminShiftFixture.Now
        };

        await fixture.Host.WithAsync<AdmDbContext>(db =>
        {
            db.Shifts.Add(shift);
            return db.SaveChangesAsync();
        });

        return shift;
    }
}
