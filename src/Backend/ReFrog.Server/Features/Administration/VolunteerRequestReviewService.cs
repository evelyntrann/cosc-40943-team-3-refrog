using ReFrog.Contracts.Administration;
using ReFrog.Contracts.Api;
using ReFrog.Contracts.IdentityVerification;
using ReFrog.Contracts.Volunteer;
using ReFrog.Server.Features.Authentication;
using ReFrog.Server.Features.Info;
using ReFrog.Server.Features.Volunteer;
using ReFrog.Server.Persistence;

namespace ReFrog.Server.Features.Administration;

/// <summary>
/// ADM coordinator for <c>UC-ADM-review-volunteer-request</c>. VOL owns requests, AUTH owns access, INF owns event
/// scope, and ADM owns the audit. A decision and its effects commit in one shared transaction.
/// </summary>
internal sealed class VolunteerRequestReviewService(
    EventConfigService events,
    IEventVolunteerAccessProvider access,
    IEventVolunteerAccessWriter grants,
    IAccountEmailDirectory accounts,
    VolunteerAccessRequestReviewService requests,
    AssignmentService assignments,
    IAdminAuditLog audit,
    SqlUnitOfWork unitOfWork,
    TimeProvider clock,
    ILogger<VolunteerRequestReviewService> logger)
{
    private static readonly Action<ILogger, string, Exception?> LogReadFailure =
        LoggerMessage.Define<string>(LogLevel.Error, new EventId(7210, "VolunteerRequestReviewReadFailure"),
            "Volunteer request review could not be read ({FailureType})");

    private static readonly Action<ILogger, string, Exception?> LogWriteFailure =
        LoggerMessage.Define<string>(LogLevel.Error, new EventId(7211, "VolunteerRequestReviewWriteFailure"),
            "Volunteer request decision could not be completed ({FailureType})");

    public async Task<AdminReply<VolunteerRequestReviewList>> ListAsync(CancellationToken cancellationToken)
    {
        try
        {
            var current = await events.GetCurrentEventAsync(cancellationToken);
            if (current is null)
            {
                return Failure<VolunteerRequestReviewList>(409, ApiErrorCategory.Validation,
                    "NO_CURRENT_EVENT", "No volunteer event is currently configured.");
            }

            var pending = await requests.ListPendingAsync(current.Id, cancellationToken);
            var actionable = new List<VolunteerAccessRequestRecord>();
            foreach (var request in pending)
            {
                var state = await access.ForEventAsync(request.AccountId, request.EventId, cancellationToken);
                if (state.Generation == request.Generation && state.State == VolunteerAccessState.None &&
                    clock.GetUtcNow() < current.VolunteerAccessEndsAt)
                {
                    actionable.Add(request);
                }
            }

            var emails = await accounts.GetEmailsAsync(
                actionable.Select(request => request.AccountId).Distinct().ToList(), cancellationToken);
            if (actionable.Any(request => !emails.ContainsKey(request.AccountId)))
            {
                return Unavailable<VolunteerRequestReviewList>("Volunteer request details are temporarily unavailable.");
            }

            return Success(new VolunteerRequestReviewList(
                current.Id,
                current.EventYear,
                actionable.Select(request => new VolunteerRequestReviewSummary(
                    request.RequestId, emails[request.AccountId], request.RequestedAt)).ToList()));
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogReadFailure(logger, exception.GetType().Name, null);
            return Unavailable<VolunteerRequestReviewList>("Volunteer requests are temporarily unavailable. Try again.");
        }
    }

    public async Task<AdminReply<VolunteerRequestReviewDetail>> DetailAsync(
        Guid requestId, CancellationToken cancellationToken)
    {
        try
        {
            var request = await requests.FindByIdAsync(requestId, cancellationToken);
            if (request is null)
            {
                return NotFound();
            }

            var requestEvent = await events.FindEventAsync(request.EventId, cancellationToken);
            if (requestEvent is null)
            {
                return Unavailable<VolunteerRequestReviewDetail>("Volunteer request details are temporarily unavailable.");
            }

            var current = await events.GetCurrentEventAsync(cancellationToken);
            if (current?.Id != request.EventId)
            {
                return Success(Project(request, requestEvent.EventYear, null, null, false));
            }

            await using var tx = await unitOfWork.BeginAsync(cancellationToken);
            var lockedEvent = await events.GetCurrentEventForUpdateAsync(cancellationToken);
            if (lockedEvent?.Id != request.EventId)
            {
                return Success(Project(request, requestEvent.EventYear, null, null, false));
            }

            var state = await access.ForEventForUpdateAsync(request.AccountId, request.EventId, cancellationToken);
            request = await requests.FindByIdAsync(requestId, cancellationToken);
            if (request is null)
            {
                return NotFound();
            }

            if (request.Status == VolunteerRequestStatus.Approved &&
                state.State == VolunteerAccessState.None &&
                await access.EndEvidenceForUpdateAsync(
                    request.AccountId, request.EventId, request.Generation, cancellationToken) is null)
            {
                return Unavailable<VolunteerRequestReviewDetail>("The saved request state cannot be verified. Try again.",
                    "REQUEST_STATE_UNAVAILABLE");
            }

            var emails = await accounts.GetEmailsAsync([request.AccountId], cancellationToken);
            if (!emails.TryGetValue(request.AccountId, out var email))
            {
                return Unavailable<VolunteerRequestReviewDetail>("Volunteer request details are temporarily unavailable.");
            }

            var canDecide = request.Status == VolunteerRequestStatus.Pending &&
                request.Generation == state.Generation && state.State == VolunteerAccessState.None &&
                clock.GetUtcNow() < lockedEvent.VolunteerAccessEndsAt;
            return Success(Project(request, requestEvent.EventYear, email, Wire(state.State), canDecide));
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogReadFailure(logger, exception.GetType().Name, null);
            return Unavailable<VolunteerRequestReviewDetail>("Volunteer request details are temporarily unavailable. Try again.");
        }
    }

    public async Task<AdminReply<VolunteerRequestReviewDetail>> DecideAsync(
        Guid requestId, string decision, Guid actorId, CancellationToken cancellationToken)
    {
        if (decision is not (VolunteerRequestDecision.Approve or VolunteerRequestDecision.Decline))
        {
            return Failure<VolunteerRequestReviewDetail>(422, ApiErrorCategory.Validation,
                "VALIDATION_FAILED", "Choose approve or decline.",
                new Dictionary<string, string> { ["decision"] = "Choose approve or decline." });
        }

        var approve = decision == VolunteerRequestDecision.Approve;
        var targetStatus = approve ? VolunteerRequestStatus.Approved : VolunteerRequestStatus.Declined;
        var writeStarted = false;
        var commitStarted = false;
        try
        {
            await using var tx = await unitOfWork.BeginAsync(cancellationToken);
            var current = await events.GetCurrentEventForUpdateAsync(cancellationToken);
            if (current is null)
            {
                return Failure<VolunteerRequestReviewDetail>(409, ApiErrorCategory.Validation,
                    "NO_CURRENT_EVENT", "No volunteer event is currently configured.");
            }

            var selected = await requests.FindByIdAsync(requestId, cancellationToken);
            if (selected is null || selected.EventId != current.Id)
            {
                return NotFound();
            }

            var state = await access.ForEventForUpdateAsync(selected.AccountId, selected.EventId, cancellationToken);
            var locked = await requests.LockByIdAsync(requestId, cancellationToken);
            if (locked is null || locked.AccountId != selected.AccountId || locked.EventId != current.Id)
            {
                return NotFound();
            }

            if (locked.Status != VolunteerRequestStatus.Pending)
            {
                if (locked.Status == targetStatus)
                {
                    if (approve && state.State == VolunteerAccessState.None &&
                        await access.EndEvidenceForUpdateAsync(
                            locked.AccountId, locked.EventId, locked.Generation, cancellationToken) is null)
                    {
                        return Unavailable<VolunteerRequestReviewDetail>(
                            "The saved request state cannot be verified. Try again.", "REQUEST_STATE_UNAVAILABLE");
                    }

                    return await CurrentResultAsync(locked, current.EventYear, state, cancellationToken);
                }

                return Failure<VolunteerRequestReviewDetail>(409, ApiErrorCategory.Validation,
                    "VOLUNTEER_REQUEST_ALREADY_DECIDED",
                    locked.Status == VolunteerRequestStatus.Approved
                        ? "This request was already approved." : "This request was already declined.",
                    new Dictionary<string, string> { ["status"] = locked.Status });
            }

            if (approve && state.State == VolunteerAccessState.Restricted)
            {
                return Restricted();
            }

            var now = clock.GetUtcNow();
            if (locked.Generation != state.Generation || state.State == VolunteerAccessState.RoleActive ||
                now >= current.VolunteerAccessEndsAt)
            {
                return NotFound();
            }

            var email = await ReadEmailAsync(locked.AccountId, cancellationToken);
            writeStarted = true;
            if (approve)
            {
                var grant = await grants.GrantForUpdateAsync(
                    locked.AccountId, locked.EventId, locked.Generation, now, cancellationToken);
                if (grant != VolunteerGrantOutcome.Granted)
                {
                    return grant == VolunteerGrantOutcome.Restricted ? Restricted() : NotFound();
                }

                await assignments.ConfirmPendingAsync(locked.AccountId, locked.EventId, cancellationToken);
            }

            var saved = await requests.SaveDecisionAsync(requestId, targetStatus, cancellationToken);
            audit.Record(actorId, approve ? "VOLUNTEER_REQUEST_APPROVED" : "VOLUNTEER_REQUEST_DECLINED",
                "VOLUNTEER_ACCESS_REQUEST", requestId.ToString());
            await audit.SaveAsync(cancellationToken);
            commitStarted = true;
            await tx.CommitAsync(cancellationToken);

            return Success(Project(saved, current.EventYear, email,
                approve ? VolunteerAccessValues.RoleActive : Wire(state.State), false));
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogWriteFailure(logger, exception.GetType().Name, null);
            if (!writeStarted)
            {
                return Unavailable<VolunteerRequestReviewDetail>(
                    "Volunteer request details are temporarily unavailable. Try again.");
            }

            return Unavailable<VolunteerRequestReviewDetail>(
                commitStarted
                    ? "The decision may have been saved. Reload the request to check its stored result."
                    : "The decision was not recorded. Try again.",
                commitStarted ? "REQUEST_OUTCOME_UNKNOWN" : "NOT_RECORDED");
        }
    }

    private async Task<AdminReply<VolunteerRequestReviewDetail>> CurrentResultAsync(
        VolunteerAccessRequestRecord request,
        int eventYear,
        EventVolunteerAccess state,
        CancellationToken cancellationToken) =>
        Success(Project(request, eventYear, await ReadEmailAsync(request.AccountId, cancellationToken), Wire(state.State), false));

    private async Task<string> ReadEmailAsync(Guid accountId, CancellationToken cancellationToken)
    {
        var emails = await accounts.GetEmailsAsync([accountId], cancellationToken);
        return emails.TryGetValue(accountId, out var email)
            ? email
            : throw new InvalidOperationException("The request account could not be read.");
    }

    private static VolunteerRequestReviewDetail Project(
        VolunteerAccessRequestRecord request, int eventYear, string? email, string? volunteerAccess, bool canDecide) =>
        new(request.RequestId, request.EventId, eventYear, email, request.Status, volunteerAccess, canDecide,
            email is null ? null : request.RequestedAt, email is null ? null : request.StatusChangedAt);

    private static string Wire(VolunteerAccessState state) => state switch
    {
        VolunteerAccessState.RoleActive => VolunteerAccessValues.RoleActive,
        VolunteerAccessState.Restricted => VolunteerAccessValues.Restricted,
        _ => VolunteerAccessValues.None,
    };

    private static AdminReply<T> Success<T>(T value) => new(200, ApiResponse.Success(value));

    private static AdminReply<VolunteerRequestReviewDetail> NotFound() =>
        Failure<VolunteerRequestReviewDetail>(404, ApiErrorCategory.Validation,
            "NOT_FOUND", "The volunteer request was not found.");

    private static AdminReply<VolunteerRequestReviewDetail> Restricted() =>
        Failure<VolunteerRequestReviewDetail>(409, ApiErrorCategory.Authorization,
            "VOLUNTEER_ACCESS_INACTIVE", "Volunteer access is restricted.");

    private static AdminReply<T> Unavailable<T>(string message, string code = "UNAVAILABLE") =>
        Failure<T>(503, ApiErrorCategory.Unavailable, code, message);

    private static AdminReply<T> Failure<T>(
        int status, ApiErrorCategory category, string code, string message,
        IReadOnlyDictionary<string, string>? fields = null) =>
        new(status, ApiResponse.Failure<T>(new ApiError(category, code, message, fields)));
}
