using System.Net;
using System.Net.Http.Json;
using ReFrog.Client.Features.Volunteer;
using ReFrog.Contracts.Api;
using ReFrog.Contracts.Time;
using ReFrog.Contracts.Volunteer;

namespace ReFrog.Client.Tests.Volunteer;

// The volunteer schedule form for UC-VOL-view-schedule and cancel from schedule:
// step 3 upcoming shifts + hours, 2a empty upcoming shifts, display time (19:00 UTC -> 2:00 p.m. CDT),
// error feedback, and cancel confirmation/unknown-outcome recovery.
[TestClass]
public sealed class ScheduleFormTests
{
    private static readonly Guid ShiftId = Guid.NewGuid();
    private static readonly Guid EventId = Guid.NewGuid();
    private static readonly Guid LocationId = Guid.NewGuid();

    [TestMethod]
    public async Task LoadPopulatesScheduleAndHours()
    {
        var server = new ScriptedServer();
        var form = server.Form();

        await form.LoadAsync();

        Assert.IsNull(form.LoadError);
        Assert.IsNotNull(form.Schedule);
        Assert.HasCount(1, form.Schedule.UpcomingShifts);
        Assert.AreEqual("Commons", form.Schedule.UpcomingShifts[0].LocationName);
        Assert.AreEqual("2901 Stadium Dr", form.Schedule.UpcomingShifts[0].LocationAddress);
        Assert.AreEqual(6m, form.Schedule.FinishedHours);
        Assert.AreEqual(4m, form.Schedule.PlannedHours);
    }

    // UC-VOL-view-schedule 2a
    [TestMethod]
    public async Task LoadWithNoUpcomingShiftsPreservesFinishedHours()
    {
        var server = new ScriptedServer
        {
            ScheduleResponse = (HttpStatusCode.OK, ApiResponse.Success(
                new VolunteerScheduleDto([], 6m, 0m)))
        };
        var form = server.Form();

        await form.LoadAsync();

        Assert.IsNull(form.LoadError);
        Assert.IsNotNull(form.Schedule);
        Assert.IsEmpty(form.Schedule.UpcomingShifts);
        Assert.AreEqual(6m, form.Schedule.FinishedHours);
        Assert.AreEqual(0m, form.Schedule.PlannedHours);
    }

    // UC-VOL-view-schedule, display time (§8.2.2)
    [TestMethod]
    public void EventTimeFormatsUtcNineteenHundredAsTwoPmCentralDaylightTime()
    {
        var utc = new DateTimeOffset(2027, 5, 3, 19, 0, 0, TimeSpan.Zero);
        var local = EventTime.ToEventLocal(utc);
        var formatted = EventTime.FormatTime(TimeOnly.FromDateTime(local.DateTime));

        Assert.AreEqual("2:00 p.m.", formatted);
    }

    [TestMethod]
    public async Task LoadSetsErrorWhenUnauthenticated()
    {
        var server = new ScriptedServer
        {
            ScheduleResponse = (HttpStatusCode.Unauthorized, ApiResponse.Failure<VolunteerScheduleDto>(
                new ApiError(ApiErrorCategory.Authorization, "AUTHENTICATION_REQUIRED", "Sign in to continue.")))
        };
        var form = server.Form();

        await form.LoadAsync();

        Assert.IsNull(form.Schedule);
        Assert.IsNotNull(form.LoadError);
        Assert.AreEqual("AUTHENTICATION_REQUIRED", form.LoadError.Code);
    }

    [TestMethod]
    public async Task DismissCancelClearsPromptWithoutSendingDelete()
    {
        var server = new ScriptedServer();
        var form = server.Form();
        await form.LoadAsync();

        form.RequestCancel(form.Schedule!.UpcomingShifts[0]);
        form.DismissCancel();

        Assert.IsNull(form.PendingCancelShift);
        Assert.AreEqual(0, server.DeleteCalls);
    }

    [TestMethod]
    public async Task LostCancelResponseReportsCancelledWhenScheduleNoLongerListsShift()
    {
        var server = new ScriptedServer { ThrowOnDelete = true };
        var form = server.Form();
        await form.LoadAsync();

        var item = form.Schedule!.UpcomingShifts[0];
        // After DELETE is lost, GET /api/v1/me/schedule returns empty upcoming shifts
        server.ScheduleResponse = (HttpStatusCode.OK, ApiResponse.Success(
            new VolunteerScheduleDto([], 6m, 0m)));

        form.RequestCancel(item);
        var cancelled = await form.ConfirmCancelAsync();

        Assert.IsTrue(cancelled);
        Assert.IsNull(form.CancelError);
        Assert.AreEqual("Cancelled.", form.FeedbackMessage);
    }

    private sealed class ScriptedServer : HttpMessageHandler
    {
        public int DeleteCalls { get; private set; }
        public bool ThrowOnDelete { get; set; }

        public (HttpStatusCode, ApiResponse<VolunteerScheduleDto>) ScheduleResponse { get; set; } =
            (HttpStatusCode.OK, ApiResponse.Success(new VolunteerScheduleDto(
                [
                    new ScheduledShiftItemDto(
                        ShiftId, EventId, LocationId, "Commons", "2901 Stadium Dr",
                        new DateTimeOffset(2027, 5, 3, 19, 0, 0, TimeSpan.Zero),
                        new DateTimeOffset(2027, 5, 3, 23, 0, 0, TimeSpan.Zero),
                        AssignmentStatus.Active)
                ],
                6m,
                4m)));

        public (HttpStatusCode, ApiResponse<CancelResultDto>) CancelResponse { get; set; } =
            (HttpStatusCode.OK, ApiResponse.Success(new CancelResultDto(false)));

        public ScheduleForm Form() => new(new HttpClient(this) { BaseAddress = new Uri("https://localhost/") });

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = request.RequestUri!.AbsolutePath;
            if (request.Method == HttpMethod.Get && path == "/api/v1/me/schedule")
            {
                return Task.FromResult(Json(ScheduleResponse.Item1, ScheduleResponse.Item2));
            }

            if (request.Method == HttpMethod.Delete && path.StartsWith("/api/v1/shifts/", StringComparison.Ordinal) && path.EndsWith("/assignments/me", StringComparison.Ordinal))
            {
                DeleteCalls++;
                if (ThrowOnDelete)
                {
                    throw new HttpRequestException("Simulated connection drop.");
                }

                return Task.FromResult(Json(CancelResponse.Item1, CancelResponse.Item2));
            }

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
        }

        private static HttpResponseMessage Json<T>(HttpStatusCode status, ApiResponse<T> body) =>
            new(status) { Content = JsonContent.Create(body) };
    }
}
