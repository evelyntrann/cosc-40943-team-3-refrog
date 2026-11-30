using System.Net;
using System.Net.Http.Json;
using ReFrog.Client.Features.Volunteer;
using ReFrog.Contracts.Api;
using ReFrog.Contracts.Volunteer;

namespace ReFrog.Client.Tests.Volunteer;

// The volunteer open shifts form for UC-VOL-signup:
// step 2 open list, 2a empty list, step 6 active confirmation, 5c2 pending approval, 4b/5b already assigned,
// and 4a/4c/1a error feedback.
[TestClass]
public sealed class OpenShiftsFormTests
{
    private static readonly Guid ShiftId = Guid.NewGuid();
    private static readonly Guid EventId = Guid.NewGuid();
    private static readonly Guid LocationId = Guid.NewGuid();

    [TestMethod]
    public async Task LoadPopulatesOpenShiftsList()
    {
        var server = new ScriptedServer();
        var form = server.Form();

        await form.LoadAsync();

        Assert.IsNull(form.LoadError);
        Assert.HasCount(1, form.Shifts);
        Assert.AreEqual("Commons", form.Shifts[0].LocationName);
        Assert.AreEqual(2, form.Shifts[0].OpenSlots);
        Assert.IsFalse(form.Shifts[0].AssignedToMe);
    }

    [TestMethod]
    public async Task LoadSetsLoadErrorOnServerRefusal()
    {
        var server = new ScriptedServer
        {
            ListResponse = (HttpStatusCode.Forbidden, ApiResponse.Failure<IReadOnlyList<OpenShiftDto>>(new ApiError(
                ApiErrorCategory.Authorization, "VOLUNTEER_ACCESS_INACTIVE", "Volunteer access is inactive.")))
        };
        var form = server.Form();

        await form.LoadAsync();

        Assert.IsEmpty(form.Shifts);
        Assert.IsNotNull(form.LoadError);
        Assert.AreEqual("VOLUNTEER_ACCESS_INACTIVE", form.LoadError.Code);
    }

    [TestMethod]
    public async Task SignUpConfirmedSetsConfirmedFeedbackMessage()
    {
        var server = new ScriptedServer();
        var form = server.Form();

        var result = await form.SignUpAsync(ShiftId);

        Assert.IsNotNull(result);
        Assert.AreEqual(AssignmentStatus.Active, result.Status);
        Assert.AreEqual("Sign-up confirmed!", form.FeedbackMessage);
        Assert.IsNull(form.SignUpError);
    }

    [TestMethod]
    public async Task SignUpPendingSetsAwaitingApprovalFeedbackMessage()
    {
        var server = new ScriptedServer
        {
            SignUpResponse = (HttpStatusCode.Created, ApiResponse.Success(new SignUpResultDto(
                Guid.NewGuid(), ShiftId, AssignmentStatus.Pending, 1, false)))
        };
        var form = server.Form();

        var result = await form.SignUpAsync(ShiftId);

        Assert.IsNotNull(result);
        Assert.AreEqual(AssignmentStatus.Pending, result.Status);
        Assert.AreEqual("Signed up, awaiting administrator approval.", form.FeedbackMessage);
    }

    [TestMethod]
    public async Task SignUpAlreadyAssignedSetsAlreadyAssignedFeedbackMessage()
    {
        var server = new ScriptedServer
        {
            SignUpResponse = (HttpStatusCode.OK, ApiResponse.Success(new SignUpResultDto(
                Guid.NewGuid(), ShiftId, AssignmentStatus.Active, 1, true)))
        };
        var form = server.Form();

        var result = await form.SignUpAsync(ShiftId);

        Assert.IsNotNull(result);
        Assert.IsTrue(result.AlreadyAssigned);
        Assert.AreEqual("You are already signed up for this shift.", form.FeedbackMessage);
    }

    [TestMethod]
    public async Task SignUpRefusalSetsSignUpError()
    {
        var server = new ScriptedServer
        {
            SignUpResponse = (HttpStatusCode.Conflict, ApiResponse.Failure<SignUpResultDto>(new ApiError(
                ApiErrorCategory.Validation, "SHIFT_FULL", "This shift is already full.")))
        };
        var form = server.Form();

        var result = await form.SignUpAsync(ShiftId);

        Assert.IsNull(result);
        Assert.IsNotNull(form.SignUpError);
        Assert.AreEqual("SHIFT_FULL", form.SignUpError.Code);
        Assert.AreEqual("This shift is already full.", form.SignUpError.Message);
    }

    // UC-VOL-cancel-shift 5a
    [TestMethod]
    public void DismissCancelClearsPendingConfirmationWithoutSendingRequest()
    {
        var server = new ScriptedServer();
        var form = server.Form();
        var shift = new OpenShiftDto(ShiftId, EventId, LocationId, "Commons",
            new DateTimeOffset(2027, 5, 3, 19, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2027, 5, 3, 23, 0, 0, TimeSpan.Zero),
            3, 2, true);

        form.RequestCancel(shift);
        Assert.AreEqual(shift, form.PendingCancelShift);

        form.DismissCancel();

        Assert.IsNull(form.PendingCancelShift);
        Assert.AreEqual(0, server.DeleteCalls);
    }

    // UC-VOL-cancel-shift main
    [TestMethod]
    public async Task ConfirmCancelSucceedsSetsCancelledFeedbackAndReloads()
    {
        var server = new ScriptedServer();
        var form = server.Form();
        var shift = new OpenShiftDto(ShiftId, EventId, LocationId, "Commons",
            new DateTimeOffset(2027, 5, 3, 19, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2027, 5, 3, 23, 0, 0, TimeSpan.Zero),
            3, 2, true);

        form.RequestCancel(shift);
        var cancelled = await form.ConfirmCancelAsync();

        Assert.IsTrue(cancelled);
        Assert.AreEqual(1, server.DeleteCalls);
        Assert.IsNull(form.PendingCancelShift);
        Assert.IsNull(form.CancelError);
        Assert.AreEqual("Cancelled.", form.FeedbackMessage);
    }

    // UC-VOL-cancel-shift 6a
    [TestMethod]
    public async Task ConfirmCancelFailureSetsCancelErrorAndLeavesNoSuccessFeedback()
    {
        var server = new ScriptedServer
        {
            CancelResponse = (HttpStatusCode.InternalServerError, ApiResponse.Failure<CancelResultDto>(new ApiError(
                ApiErrorCategory.Unexpected, "SAVE_FAILED", "Cancellation did not complete. You remain assigned to this shift.")))
        };
        var form = server.Form();
        var shift = new OpenShiftDto(ShiftId, EventId, LocationId, "Commons",
            new DateTimeOffset(2027, 5, 3, 19, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2027, 5, 3, 23, 0, 0, TimeSpan.Zero),
            3, 2, true);

        form.RequestCancel(shift);
        var cancelled = await form.ConfirmCancelAsync();

        Assert.IsFalse(cancelled);
        Assert.IsNull(form.FeedbackMessage);
        Assert.IsNotNull(form.CancelError);
        Assert.AreEqual("SAVE_FAILED", form.CancelError.Code);
    }

    // UC-VOL-cancel-shift, unknown outcome (FR-SAVE-unknown-outcome)
    [TestMethod]
    public async Task LostCancelResponseReportsCancelledWhenReloadShowsNotAssigned()
    {
        var server = new ScriptedServer { ThrowOnDelete = true };
        var form = server.Form();
        var shift = new OpenShiftDto(ShiftId, EventId, LocationId, "Commons",
            new DateTimeOffset(2027, 5, 3, 19, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2027, 5, 3, 23, 0, 0, TimeSpan.Zero),
            3, 2, true);

        form.RequestCancel(shift);
        var cancelled = await form.ConfirmCancelAsync();

        Assert.IsTrue(cancelled);
        Assert.IsNull(form.CancelError);
        Assert.AreEqual("Cancelled.", form.FeedbackMessage);
    }

    // UC-VOL-cancel-shift, unknown outcome when shift is still assigned
    [TestMethod]
    public async Task LostCancelResponseReportsFailureWhenReloadShowsStillAssigned()
    {
        var server = new ScriptedServer
        {
            ThrowOnDelete = true,
            ListResponse = (HttpStatusCode.OK, ApiResponse.Success<IReadOnlyList<OpenShiftDto>>(new[]
            {
                new OpenShiftDto(ShiftId, EventId, LocationId, "Commons",
                    new DateTimeOffset(2027, 5, 3, 19, 0, 0, TimeSpan.Zero),
                    new DateTimeOffset(2027, 5, 3, 23, 0, 0, TimeSpan.Zero),
                    3, 2, true)
            }))
        };
        var form = server.Form();

        await form.LoadAsync();
        form.RequestCancel(form.Shifts[0]);
        var cancelled = await form.ConfirmCancelAsync();

        Assert.IsFalse(cancelled);
        Assert.IsNull(form.FeedbackMessage);
        Assert.IsNotNull(form.CancelError);
        Assert.AreEqual("SAVE_FAILED", form.CancelError.Code);
    }

    private sealed class ScriptedServer : HttpMessageHandler
    {
        public int DeleteCalls { get; private set; }
        public bool ThrowOnDelete { get; set; }

        public (HttpStatusCode, ApiResponse<IReadOnlyList<OpenShiftDto>>) ListResponse { get; set; } =
            (HttpStatusCode.OK, ApiResponse.Success<IReadOnlyList<OpenShiftDto>>(new[]
            {
                new OpenShiftDto(ShiftId, EventId, LocationId, "Commons",
                    new DateTimeOffset(2027, 5, 3, 19, 0, 0, TimeSpan.Zero),
                    new DateTimeOffset(2027, 5, 3, 23, 0, 0, TimeSpan.Zero),
                    3, 2, false)
            }));

        public (HttpStatusCode, ApiResponse<SignUpResultDto>) SignUpResponse { get; set; } =
            (HttpStatusCode.Created, ApiResponse.Success(new SignUpResultDto(
                Guid.NewGuid(), ShiftId, AssignmentStatus.Active, 1, false)));

        public (HttpStatusCode, ApiResponse<CancelResultDto>) CancelResponse { get; set; } =
            (HttpStatusCode.OK, ApiResponse.Success(new CancelResultDto(false)));

        public OpenShiftsForm Form() => new(new HttpClient(this) { BaseAddress = new Uri("https://localhost/") });

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = request.RequestUri!.AbsolutePath;
            if (request.Method == HttpMethod.Get && path == "/api/v1/shifts/open")
            {
                return Task.FromResult(Json(ListResponse.Item1, ListResponse.Item2));
            }

            if (request.Method == HttpMethod.Post && path.StartsWith("/api/v1/shifts/", StringComparison.Ordinal) && path.EndsWith("/assignments", StringComparison.Ordinal))
            {
                return Task.FromResult(Json(SignUpResponse.Item1, SignUpResponse.Item2));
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
