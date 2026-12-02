using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using ReFrog.Contracts.Api;
using ReFrog.Contracts.IdentityVerification;
using ReFrog.Contracts.Volunteer;
using ReFrog.Server.Features.Authentication;
using ReFrog.Server.Features.Info;
using ReFrog.Server.Features.Volunteer.Persistence;
using ReFrog.Server.Persistence;

namespace ReFrog.Server.Features.Volunteer;

internal sealed class VolunteerAccessRequestService(
    ICurrentUser user, EventConfigService events, SqlUnitOfWork unitOfWork,
    VolunteerAccessRequestStore store, TimeProvider clock, IServiceScopeFactory scopes,
    ILogger<VolunteerAccessRequestService> logger)
{
    private static readonly Action<ILogger, string, string, Exception?> LogFailure =
        LoggerMessage.Define<string, string>(LogLevel.Error, new EventId(7305, "VolunteerRequestPersistenceFailure"),
            "Volunteer request operation failed at {Stage} ({FailureType})");

    public async Task<VolunteerRequestStatusResponse> GetCurrentAsync(Guid accountId, CancellationToken cancellationToken)
    {
        await using var tx = await BeginAsync(cancellationToken);
        var (selected, access) = await ReadScopeAsync(cancellationToken);
        if (access.State == VolunteerAccessState.Restricted)
        {
            return new VolunteerRequestStatusResponse(selected.Id, selected.EventYear, Wire(access.State),
                false, false, null, null);
        }
        var current = await ReadAsync(() => store.LockRequestAsync(
            accountId, selected.Id, access.Generation, cancellationToken));
        var decline = await ReadAsync(() => store.LatestDeclineAsync(accountId, selected.Id, cancellationToken));
        var historical = access.State == VolunteerAccessState.None
            ? await ReadHistoricalApprovalAsync(accountId, selected.Id, cancellationToken)
            : null;
        var canRequest = access.State == VolunteerAccessState.None && decline is null && current is null &&
            clock.GetUtcNow() < selected.VolunteerAccessEndsAt;
        var currentRequest = current?.Id == historical?.Id ? null : Summary(current);
        return new VolunteerRequestStatusResponse(selected.Id, selected.EventYear, Wire(access.State),
            canRequest, decline is not null && access.State == VolunteerAccessState.None, currentRequest, Summary(historical));
    }

    public async Task<(VolunteerRequestSubmission Submission, bool Created)> RequestAsync(
        Guid accountId, Guid attemptId, CancellationToken cancellationToken)
    {
        var recorded = await ReadAttemptAsync(accountId, attemptId, cancellationToken);
        if (recorded is not null)
        {
            return (new VolunteerRequestSubmission(null, recorded), false);
        }

        (Guid Event, long Generation)? originalScope = null;
        try
        {
            await using var tx = await BeginAsync(cancellationToken);
            var (selected, access) = await ReadScopeAsync(cancellationToken);
            recorded = await ReadAttemptAsync(accountId, attemptId, cancellationToken);
            if (recorded is not null)
            {
                return (new VolunteerRequestSubmission(null, recorded), false);
            }

            if (access.State == VolunteerAccessState.RoleActive)
            {
                return (new VolunteerRequestSubmission(VolunteerAccessValues.RoleActive, null), false);
            }
            if (access.State == VolunteerAccessState.Restricted)
            {
                throw VolunteerRequestFailure.Restricted();
            }

            originalScope = (selected.Id, access.Generation);
            var current = await ReadAsync(() => store.LockRequestAsync(
                accountId, selected.Id, access.Generation, cancellationToken));
            if (await ReadAsync(() => store.LatestDeclineAsync(accountId, selected.Id, cancellationToken)) is not null)
            {
                throw VolunteerRequestFailure.Conflict("REQUEST_DECLINED_FOR_EVENT",
                    "Your request was declined. Request again next year or ask an administrator about a manual grant.");
            }

            var historical = await ReadHistoricalApprovalAsync(accountId, selected.Id, cancellationToken);
            if (current?.Status == VolunteerRequestStatus.Pending)
            {
                return await SaveAsync(tx, selected, current, attemptId, false, cancellationToken);
            }

            if (clock.GetUtcNow() >= selected.VolunteerAccessEndsAt)
            {
                throw VolunteerRequestFailure.Conflict("VOLUNTEER_EVENT_ENDED", "This volunteer event has ended.");
            }
            if (current is not null || historical?.Generation == access.Generation)
            {
                throw VolunteerRequestFailure.Unavailable("REQUEST_STATE_UNAVAILABLE", "Unable to verify access. Try again.");
            }

            var now = clock.GetUtcNow();
            var request = new VolunteerAccessRequest
            {
                Id = Guid.NewGuid(),
                AccountId = accountId,
                EventId = selected.Id,
                Generation = access.Generation,
                RequestedAt = now,
                StatusChangedAt = now,
            };
            return await SaveAsync(tx, selected, request, attemptId, true, cancellationToken);
        }
        catch (DbUpdateException failure) when (originalScope.HasValue && VolunteerAccessRequestStore.IsDuplicateScope(failure))
        {
            var expected = originalScope.Value;
            await using var scope = scopes.CreateAsyncScope();
            var fresh = scope.ServiceProvider.GetRequiredService<VolunteerAccessRequestService>();
            return await fresh.RecoverDuplicateAsync(accountId, attemptId, expected.Event, expected.Generation, cancellationToken);
        }
        catch (DbUpdateException failure)
        {
            LogFailure(logger, "save", failure.GetType().Name, null);
            throw VolunteerRequestFailure.NotRecorded();
        }
    }

    public async Task<VolunteerRequestReceipt?> ReadAttemptAsync(
        Guid accountId, Guid attemptId, CancellationToken cancellationToken)
    {
        var receipt = await ReadAsync(() => store.ReadAttemptAsync(accountId, attemptId, cancellationToken));
        return receipt is null ? null : Receipt(receipt);
    }

    private async Task<(VolunteerRequestSubmission Submission, bool Created)> RecoverDuplicateAsync(
        Guid accountId, Guid attemptId, Guid originalEventId, long originalGeneration,
        CancellationToken cancellationToken)
    {
        await using var tx = await BeginAsync(cancellationToken);
        var (selected, access) = await ReadScopeAsync(cancellationToken);
        if (selected.Id != originalEventId || access.Generation != originalGeneration ||
            access.State != VolunteerAccessState.None)
        {
            throw VolunteerRequestFailure.Conflict("REQUEST_CONTEXT_STALE",
                "Volunteer access changed before the request was saved. Refresh your status.");
        }
        var recorded = await ReadAttemptAsync(accountId, attemptId, cancellationToken);
        if (recorded is not null)
        {
            return (new VolunteerRequestSubmission(null, recorded), false);
        }

        var current = await ReadAsync(() => store.LockRequestAsync(
            accountId, originalEventId, originalGeneration, cancellationToken));
        if (current?.Status != VolunteerRequestStatus.Pending ||
            await ReadAsync(() => store.LatestDeclineAsync(accountId, originalEventId, cancellationToken)) is not null)
        {
            throw VolunteerRequestFailure.NotRecorded();
        }
        try
        {
            return await SaveAsync(tx, selected, current, attemptId, false, cancellationToken);
        }
        catch (DbUpdateException failure)
        {
            LogFailure(logger, "duplicate recovery", failure.GetType().Name, null);
            throw VolunteerRequestFailure.NotRecorded();
        }
    }

    private async Task<(VolunteerRequestSubmission Submission, bool Created)> SaveAsync(
        SharedTransaction tx, ConfiguredEvent selected, VolunteerAccessRequest request,
        Guid attemptId, bool created, CancellationToken cancellationToken)
    {
        var receipt = new VolunteerAccessAttempt
        {
            AccountId = request.AccountId,
            AttemptId = attemptId,
            EventId = request.EventId,
            EventYear = selected.EventYear,
            RequestId = request.Id,
            Generation = request.Generation,
            Outcome = created ? VolunteerRequestOutcome.Created : VolunteerRequestOutcome.Existing,
            RecordedAt = clock.GetUtcNow(),
        };
        await store.SaveAsync(created ? request : null, receipt, cancellationToken);
        try
        {
            await tx.CommitAsync(cancellationToken);
        }
        catch (Exception failure) when (failure is DbException or InvalidOperationException)
        {
            LogFailure(logger, "commit", failure.GetType().Name, null);
            throw VolunteerRequestFailure.Unavailable("REQUEST_OUTCOME_UNKNOWN",
                "The request outcome is unconfirmed. Check this submission before trying again.");
        }
        return (new VolunteerRequestSubmission(null, Receipt(receipt)), created);
    }

    private async Task<VolunteerAccessRequest?> ReadHistoricalApprovalAsync(
        Guid accountId, Guid eventId, CancellationToken cancellationToken)
    {
        var approved = await ReadAsync(() => store.LatestApprovalAsync(accountId, eventId, cancellationToken));
        if (approved is null)
        {
            return null;
        }
        return await user.GetVolunteerAccessEndForUpdateAsync(eventId, approved.Generation, cancellationToken) is not null
            ? approved
            : throw VolunteerRequestFailure.Unavailable("REQUEST_STATE_UNAVAILABLE", "Unable to verify access. Try again.");
    }

    private async Task<(ConfiguredEvent Event, EventVolunteerAccess Access)> ReadScopeAsync(
        CancellationToken cancellationToken)
    {
        ConfiguredEvent? selected;
        try
        {
            selected = await events.GetCurrentEventForUpdateAsync(cancellationToken);
            _ = selected?.VolunteerAccessEndsAt;
        }
        catch (Exception failure) when (failure is DbException or InvalidOperationException or
            ArgumentOutOfRangeException or TimeZoneNotFoundException or InvalidTimeZoneException)
        {
            LogFailure(logger, "event lookup", failure.GetType().Name, null);
            throw EventUnavailable();
        }
        if (selected is null)
        {
            throw EventUnavailable();
        }
        return (selected, await user.GetVolunteerAccessForUpdateAsync(selected.Id, cancellationToken));
    }

    private async Task<SharedTransaction> BeginAsync(CancellationToken cancellationToken)
    {
        try
        {
            return await unitOfWork.BeginAsync(cancellationToken);
        }
        catch (DbException failure)
        {
            LogFailure(logger, "transaction open", failure.GetType().Name, null);
            throw EventUnavailable();
        }
    }

    private async Task<T> ReadAsync<T>(Func<Task<T>> operation)
    {
        try
        {
            return await operation();
        }
        catch (DbException failure)
        {
            LogFailure(logger, "request read", failure.GetType().Name, null);
            throw VolunteerRequestFailure.Unavailable("REQUEST_STATUS_UNAVAILABLE", "Unable to read the request. Try again.");
        }
    }

    private static VolunteerRequestFailure EventUnavailable() =>
        VolunteerRequestFailure.Unavailable("VOLUNTEER_EVENT_UNAVAILABLE", "Unable to determine the volunteer event. Try again.");

    private static VolunteerRequestSummary? Summary(VolunteerAccessRequest? row) => row is null
        ? null : new VolunteerRequestSummary(row.Id, row.Status, row.RequestedAt, row.StatusChangedAt);

    private static VolunteerRequestReceipt Receipt(VolunteerAccessAttempt row) =>
        new(row.AttemptId, row.EventId, row.EventYear, row.RequestId, row.Outcome, row.RecordedAt);

    private static string Wire(VolunteerAccessState state) => state switch
    {
        VolunteerAccessState.RoleActive => VolunteerAccessValues.RoleActive,
        VolunteerAccessState.Restricted => VolunteerAccessValues.Restricted,
        _ => VolunteerAccessValues.None,
    };
}

internal sealed class VolunteerRequestFailure(int statusCode, ApiError error) : Exception(error.Message)
{
    public int StatusCode { get; } = statusCode;
    public ApiError Error { get; } = error;

    public static VolunteerRequestFailure Unavailable(string code, string message) =>
        new(StatusCodes.Status503ServiceUnavailable, new ApiError(ApiErrorCategory.Unavailable, code, message));

    public static VolunteerRequestFailure NotRecorded() =>
        Unavailable("REQUEST_NOT_RECORDED", "The request was not recorded. Try again.");

    public static VolunteerRequestFailure Conflict(string code, string message) =>
        new(StatusCodes.Status409Conflict, new ApiError(ApiErrorCategory.Validation, code, message));

    public static VolunteerRequestFailure Restricted() => new(StatusCodes.Status403Forbidden,
        new ApiError(ApiErrorCategory.Authorization, "VOLUNTEER_ACCESS_INACTIVE", "Administrator review is required."));
}
