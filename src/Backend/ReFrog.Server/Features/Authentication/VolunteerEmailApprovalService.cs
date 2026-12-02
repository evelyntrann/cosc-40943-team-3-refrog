using System.Net.Mail;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using ReFrog.Contracts.Administration;
using ReFrog.Contracts.Api;
using ReFrog.Contracts.Authentication;
using ReFrog.Server.Features.Administration;
using ReFrog.Server.Features.Authentication.Persistence;
using ReFrog.Server.Features.Info;
using ReFrog.Server.Features.Volunteer;
using ReFrog.Server.Persistence;

namespace ReFrog.Server.Features.Authentication;

public sealed record VolunteerApprovalClaimResult(string? Outcome);

public sealed class VolunteerEmailApprovalService(
    VolunteerEmailApprovalStore store,
    ILookupNormalizer normalizer,
    EventConfigService events,
    IEventVolunteerAccessProvider access,
    IEventVolunteerAccessWriter grants,
    AssignmentService assignments,
    IAdminAuditLog audit,
    SqlUnitOfWork unitOfWork,
    IDataProtectionProvider protection,
    TimeProvider clock,
    ILogger<VolunteerEmailApprovalService> logger)
{
    private const int MaxEmailLength = 256;
    private readonly IDataProtector protector = protection.CreateProtector(
        "ReFrog.VolunteerEmailApproval.Confirmation.v1");

    private static readonly Action<ILogger, string, Exception?> LogReadFailure =
        LoggerMessage.Define<string>(LogLevel.Error, new EventId(7120, "VolunteerEmailApprovalReadFailure"),
            "Volunteer email approval state could not be read ({FailureType})");
    private static readonly Action<ILogger, string, Exception?> LogWriteFailure =
        LoggerMessage.Define<string>(LogLevel.Error, new EventId(7121, "VolunteerEmailApprovalWriteFailure"),
            "Volunteer email approval could not be completed ({FailureType})");
    private static readonly Action<ILogger, string, Exception?> LogClaimFailure =
        LoggerMessage.Define<string>(LogLevel.Error, new EventId(7122, "VolunteerEmailApprovalClaimFailure"),
            "Volunteer email approval claim could not be completed ({FailureType})");

    public async Task<AdminReply<VolunteerEmailApprovalContext>> ContextAsync(
        CancellationToken cancellationToken)
    {
        try
        {
            var current = await events.GetCurrentEventAsync(cancellationToken);
            return current is null
                ? NoCurrentEvent<VolunteerEmailApprovalContext>()
                : Success(new VolunteerEmailApprovalContext(current.Id, current.EventYear));
        }
        catch (Exception failure) when (failure is not OperationCanceledException)
        {
            LogReadFailure(logger, failure.GetType().Name, null);
            return Unavailable<VolunteerEmailApprovalContext>();
        }
    }

    public async Task<AdminReply<VolunteerEmailApprovalConfirmation>> PrepareAsync(
        PrepareVolunteerEmailApprovalRequest request,
        Guid actorId,
        CancellationToken cancellationToken)
    {
        var email = ValidateEmail(request.Email);
        if (email is null)
        {
            return InvalidEmail<VolunteerEmailApprovalConfirmation>();
        }

        try
        {
            var normalized = normalizer.NormalizeEmail(email)!;
            await using var tx = await unitOfWork.BeginAsync(cancellationToken);
            var current = await events.GetCurrentEventForUpdateAsync(cancellationToken);
            if (current is null)
            {
                return NoCurrentEvent<VolunteerEmailApprovalConfirmation>();
            }

            if (current.Id != request.EventId || clock.GetUtcNow() >= current.VolunteerAccessEndsAt)
            {
                return Stale<VolunteerEmailApprovalConfirmation>();
            }

            var identities = await store.LockIdentityAsync(normalized, cancellationToken);
            if (identities.Count > 1)
            {
                return AccountResolutionRequired<VolunteerEmailApprovalConfirmation>();
            }

            EventVolunteerAccess? state = null;
            if (identities.SingleOrDefault() is { } identity)
            {
                state = await access.ForEventForUpdateAsync(identity.AccountId, current.Id, cancellationToken);
                if (state.State == VolunteerAccessState.Restricted)
                {
                    return Restricted<VolunteerEmailApprovalConfirmation>();
                }
            }

            var key = await store.LockKeyAsync(current.Id, normalized, cancellationToken);
            var selected = identities.SingleOrDefault();
            var payload = new ConfirmationPayload(
                actorId,
                current.Id,
                current.EventYear,
                email,
                normalized,
                selected?.AccountId,
                selected?.EmailConfirmed ?? false,
                state?.Generation,
                key?.Revision ?? 0);
            var confirmation = protector.Protect(JsonSerializer.Serialize(payload));
            return Success(new VolunteerEmailApprovalConfirmation(
                current.Id, current.EventYear, email, confirmation));
        }
        catch (Exception failure) when (failure is not OperationCanceledException)
        {
            LogReadFailure(logger, failure.GetType().Name, null);
            return Unavailable<VolunteerEmailApprovalConfirmation>();
        }
    }

    public async Task<AdminReply<VolunteerEmailApprovalResult>> GrantAsync(
        GrantVolunteerEmailApprovalRequest request,
        Guid actorId,
        CancellationToken cancellationToken)
    {
        if (request.AttemptId == Guid.Empty)
        {
            return Validation<VolunteerEmailApprovalResult>(
                "Start a new approval attempt.", "attemptId", "Start a new approval attempt.");
        }

        if (!TryReadConfirmation(request.Confirmation, out var confirmation) || confirmation.ActorId != actorId)
        {
            return Stale<VolunteerEmailApprovalResult>();
        }

        var commitStarted = false;
        var writeStarted = false;
        try
        {
            await using var tx = await unitOfWork.BeginAsync(cancellationToken);
            var recorded = await store.LockAttemptAsync(actorId, request.AttemptId, cancellationToken);
            if (recorded is not null)
            {
                return recorded.EventId == confirmation.EventId &&
                    recorded.NormalizedEmail == confirmation.NormalizedEmail
                    ? await SavedResultAsync(recorded, cancellationToken)
                    : RequestIdReused();
            }

            var current = await events.GetCurrentEventForUpdateAsync(cancellationToken);
            if (current is null)
            {
                return NoCurrentEvent<VolunteerEmailApprovalResult>();
            }

            if (current.Id != confirmation.EventId || current.EventYear != confirmation.EventYear ||
                clock.GetUtcNow() >= current.VolunteerAccessEndsAt)
            {
                return Stale<VolunteerEmailApprovalResult>();
            }

            var identities = await store.LockIdentityAsync(confirmation.NormalizedEmail, cancellationToken);
            if (identities.Count > 1)
            {
                return AccountResolutionRequired<VolunteerEmailApprovalResult>();
            }

            var identity = identities.SingleOrDefault();
            if (identity?.AccountId != confirmation.AccountId ||
                (identity?.EmailConfirmed ?? false) != confirmation.EmailConfirmed)
            {
                return Stale<VolunteerEmailApprovalResult>();
            }

            EventVolunteerAccess? state = null;
            if (identity is not null)
            {
                state = await access.ForEventForUpdateAsync(identity.AccountId, current.Id, cancellationToken);
                if (state.State == VolunteerAccessState.Restricted)
                {
                    return Restricted<VolunteerEmailApprovalResult>();
                }

                if (state.Generation != confirmation.Generation)
                {
                    return Stale<VolunteerEmailApprovalResult>();
                }
            }

            var key = await store.LockKeyAsync(current.Id, confirmation.NormalizedEmail, cancellationToken);
            var outstanding = await store.FindOutstandingAsync(
                current.Id, confirmation.NormalizedEmail, cancellationToken);
            if ((key?.Revision ?? 0) != confirmation.ApprovalRevision)
            {
                return Stale<VolunteerEmailApprovalResult>();
            }

            var duplicate = outstanding is not null || state?.State == VolunteerAccessState.RoleActive;
            var now = clock.GetUtcNow();
            VolunteerEmailApproval? approval = outstanding;
            string outcome;
            if (duplicate)
            {
                outcome = VolunteerEmailApprovalOutcome.Existing;
            }
            else
            {
                writeStarted = true;
                if (key is null)
                {
                    key = new VolunteerEmailApprovalKey
                    {
                        EventId = current.Id,
                        NormalizedEmail = confirmation.NormalizedEmail,
                        Revision = confirmation.ApprovalRevision,
                    };
                    store.AddKey(key);
                }

                approval = new VolunteerEmailApproval
                {
                    Id = Guid.NewGuid(),
                    EventId = current.Id,
                    NormalizedEmail = confirmation.NormalizedEmail,
                    Revision = key.Revision,
                    ApprovingAdministratorId = actorId,
                    ApprovedAt = now,
                    Disposition = identity?.EmailConfirmed == true
                        ? VolunteerEmailApprovalDisposition.Claimed
                        : VolunteerEmailApprovalDisposition.Outstanding,
                    AccountId = identity?.EmailConfirmed == true ? identity.AccountId : null,
                    ClaimedAt = identity?.EmailConfirmed == true ? now : null,
                };
                store.AddApproval(approval);

                if (identity?.EmailConfirmed == true)
                {
                    var grant = await grants.GrantForUpdateAsync(
                        identity.AccountId, current.Id, state!.Generation, now, cancellationToken);
                    if (grant == VolunteerGrantOutcome.Restricted)
                    {
                        return Restricted<VolunteerEmailApprovalResult>();
                    }

                    if (grant != VolunteerGrantOutcome.Granted)
                    {
                        return Stale<VolunteerEmailApprovalResult>();
                    }

                    await assignments.ConfirmPendingAsync(identity.AccountId, current.Id, cancellationToken);
                    audit.Record(actorId, "VOLUNTEER_EMAIL_ACCESS_GRANTED", "VOLUNTEER_EMAIL_APPROVAL",
                        approval.Id.ToString());
                    outcome = VolunteerEmailApprovalOutcome.Granted;
                }
                else
                {
                    audit.Record(actorId, "VOLUNTEER_EMAIL_APPROVAL_RECORDED", "VOLUNTEER_EMAIL_APPROVAL",
                        approval.Id.ToString());
                    outcome = VolunteerEmailApprovalOutcome.AwaitingVerifiedSignIn;
                }
            }

            writeStarted = true;
            store.AddAttempt(new VolunteerEmailApprovalAttempt
            {
                ActorAccountId = actorId,
                AttemptId = request.AttemptId,
                EventId = current.Id,
                Email = confirmation.Email,
                NormalizedEmail = confirmation.NormalizedEmail,
                Outcome = outcome,
                ApprovalId = approval?.Id,
                AccountId = identity?.AccountId,
                RecordedAt = now,
            });
            await store.SaveAsync(cancellationToken);
            if (!duplicate)
            {
                await audit.SaveAsync(cancellationToken);
            }

            commitStarted = true;
            await tx.CommitAsync(cancellationToken);
            return Result(outcome == VolunteerEmailApprovalOutcome.Existing ? 200 : 201,
                request.AttemptId, confirmation.EventId, confirmation.EventYear, confirmation.Email,
                outcome, approval?.Disposition);
        }
        catch (Exception failure) when (failure is not OperationCanceledException)
        {
            LogWriteFailure(logger, failure.GetType().Name, null);
            return Failure<VolunteerEmailApprovalResult>(503, ApiErrorCategory.Unavailable,
                commitStarted ? "REQUEST_OUTCOME_UNKNOWN" : writeStarted ? "NOT_RECORDED" : "UNAVAILABLE",
                commitStarted
                    ? "The approval may have been saved. Check the original attempt."
                    : "The approval was not confirmed. Try again.");
        }
    }

    public async Task<AdminReply<VolunteerEmailApprovalResult>> RecoverAsync(
        Guid attemptId, Guid eventId, Guid actorId, CancellationToken cancellationToken)
    {
        if (attemptId == Guid.Empty || eventId == Guid.Empty)
        {
            return Validation<VolunteerEmailApprovalResult>(
                "Enter the original attempt and event.", "attemptId", "Use the original approval attempt.");
        }

        try
        {
            var attempt = await store.ReadAttemptAsync(actorId, attemptId, cancellationToken);
            return attempt is null || attempt.EventId != eventId
                ? NotFound()
                : await SavedResultAsync(attempt, cancellationToken);
        }
        catch (Exception failure) when (failure is not OperationCanceledException)
        {
            LogReadFailure(logger, failure.GetType().Name, null);
            return Unavailable<VolunteerEmailApprovalResult>();
        }
    }

    public async Task<VolunteerApprovalClaimResult> ClaimAsync(
        Guid accountId, string normalizedEmail, bool emailConfirmed, CancellationToken cancellationToken)
    {
        if (!emailConfirmed)
        {
            return new(null);
        }

        var commitStarted = false;
        try
        {
            if (!await store.HasOutstandingAsync(normalizedEmail, cancellationToken))
            {
                return new(null);
            }

            await using var tx = await unitOfWork.BeginAsync(cancellationToken);
            var current = await events.GetCurrentEventForUpdateAsync(cancellationToken);
            if (current is null || clock.GetUtcNow() >= current.VolunteerAccessEndsAt)
            {
                return new(null);
            }

            var identities = await store.LockIdentityAsync(normalizedEmail, cancellationToken);
            if (identities.Count != 1 || identities[0].AccountId != accountId || !identities[0].EmailConfirmed)
            {
                return new(null);
            }

            var state = await access.ForEventForUpdateAsync(accountId, current.Id, cancellationToken);
            var key = await store.LockKeyAsync(current.Id, normalizedEmail, cancellationToken);
            var approval = await store.FindOutstandingAsync(current.Id, normalizedEmail, cancellationToken);
            if (approval is null || key is null || approval.Revision != key.Revision)
            {
                return new(null);
            }

            if (state.State == VolunteerAccessState.Restricted)
            {
                return new(VolunteerApprovalClaimOutcome.NotRecorded);
            }

            var now = clock.GetUtcNow();
            string outcome;
            if (state.State == VolunteerAccessState.RoleActive)
            {
                outcome = VolunteerApprovalClaimOutcome.AlreadyActive;
            }
            else
            {
                var grant = await grants.GrantForUpdateAsync(
                    accountId, current.Id, state.Generation, now, cancellationToken);
                if (grant != VolunteerGrantOutcome.Granted)
                {
                    return new(VolunteerApprovalClaimOutcome.NotRecorded);
                }

                await assignments.ConfirmPendingAsync(accountId, current.Id, cancellationToken);
                audit.Record(approval.ApprovingAdministratorId, "VOLUNTEER_EMAIL_ACCESS_GRANTED",
                    "VOLUNTEER_EMAIL_APPROVAL", approval.Id.ToString());
                outcome = VolunteerApprovalClaimOutcome.Granted;
            }

            approval.Disposition = VolunteerEmailApprovalDisposition.Claimed;
            approval.AccountId = accountId;
            approval.ClaimedAt = now;
            key.Revision++;
            await store.SaveAsync(cancellationToken);
            if (outcome == VolunteerApprovalClaimOutcome.Granted)
            {
                await audit.SaveAsync(cancellationToken);
            }

            commitStarted = true;
            await tx.CommitAsync(cancellationToken);
            return new(outcome);
        }
        catch (Exception failure) when (failure is not OperationCanceledException)
        {
            LogClaimFailure(logger, failure.GetType().Name, null);
            return new(commitStarted
                ? VolunteerApprovalClaimOutcome.OutcomeUnknown
                : VolunteerApprovalClaimOutcome.NotRecorded);
        }
    }

    private async Task<AdminReply<VolunteerEmailApprovalResult>> SavedResultAsync(
        VolunteerEmailApprovalAttempt attempt, CancellationToken cancellationToken)
    {
        var configuredEvent = await events.FindEventAsync(attempt.EventId, cancellationToken);
        if (configuredEvent is null)
        {
            return Unavailable<VolunteerEmailApprovalResult>();
        }

        string? disposition = null;
        if (attempt.ApprovalId is { } approvalId)
        {
            disposition = (await store.ReadApprovalAsync(approvalId, cancellationToken))?.Disposition;
        }

        return Result(200, attempt.AttemptId, attempt.EventId, configuredEvent.EventYear,
            attempt.Email, attempt.Outcome, disposition);
    }

    private bool TryReadConfirmation(string? value, out ConfirmationPayload confirmation)
    {
        confirmation = default!;
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        try
        {
            confirmation = JsonSerializer.Deserialize<ConfirmationPayload>(protector.Unprotect(value))!;
            return confirmation is not null;
        }
        catch (Exception failure) when (failure is CryptographicException or JsonException)
        {
            return false;
        }
    }

    private static string? ValidateEmail(string? input)
    {
        var trimmed = input?.Trim();
        return MailAddress.TryCreate(trimmed, out var parsed) && parsed.Address == trimmed &&
            parsed.Address.Length <= MaxEmailLength
                ? parsed.Address
                : null;
    }

    private static AdminReply<T> Success<T>(T value) => new(200, ApiResponse.Success(value));

    private static AdminReply<VolunteerEmailApprovalResult> Result(
        int status, Guid attemptId, Guid eventId, int eventYear, string email, string outcome, string? disposition) =>
        new(status, ApiResponse.Success(new VolunteerEmailApprovalResult(
            attemptId, eventId, eventYear, email, outcome, disposition)));

    private static AdminReply<T> InvalidEmail<T>() => Validation<T>(
        "Enter a valid email address.", "email", "Enter a valid email address.");

    private static AdminReply<T> Validation<T>(string message, string field, string fieldMessage) =>
        Failure<T>(422, ApiErrorCategory.Validation, "VALIDATION_FAILED", message,
            new Dictionary<string, string> { [field] = fieldMessage });

    private static AdminReply<T> NoCurrentEvent<T>() =>
        Failure<T>(409, ApiErrorCategory.Validation, "NO_CURRENT_EVENT",
            "No volunteer event is currently configured.");

    private static AdminReply<T> Stale<T>() =>
        Failure<T>(409, ApiErrorCategory.Validation, "EVENT_CONTEXT_STALE",
            "Volunteer access changed. Review the email again before granting access.");

    private static AdminReply<T> AccountResolutionRequired<T>() =>
        Failure<T>(409, ApiErrorCategory.Validation, "ACCOUNT_RESOLUTION_REQUIRED",
            "The sign-in account could not be resolved uniquely.");

    private static AdminReply<T> Restricted<T>() =>
        Failure<T>(409, ApiErrorCategory.Authorization, "VOLUNTEER_ACCESS_INACTIVE",
            "Volunteer access is restricted for this account.");

    private static AdminReply<VolunteerEmailApprovalResult> RequestIdReused() =>
        Failure<VolunteerEmailApprovalResult>(409, ApiErrorCategory.Validation, "REQUEST_ID_REUSED",
            "Start a new approval attempt for the changed input.");

    private static AdminReply<VolunteerEmailApprovalResult> NotFound() =>
        Failure<VolunteerEmailApprovalResult>(404, ApiErrorCategory.Validation, "NOT_FOUND",
            "The approval attempt was not found.");

    private static AdminReply<T> Unavailable<T>() =>
        Failure<T>(503, ApiErrorCategory.Unavailable, "UNAVAILABLE",
            "Volunteer approval is temporarily unavailable. Try again.");

    private static AdminReply<T> Failure<T>(
        int status,
        ApiErrorCategory category,
        string code,
        string message,
        IReadOnlyDictionary<string, string>? fields = null) =>
        new(status, ApiResponse.Failure<T>(new ApiError(category, code, message, fields)));

    private sealed record ConfirmationPayload(
        Guid ActorId,
        Guid EventId,
        int EventYear,
        string Email,
        string NormalizedEmail,
        Guid? AccountId,
        bool EmailConfirmed,
        long? Generation,
        long ApprovalRevision);
}
