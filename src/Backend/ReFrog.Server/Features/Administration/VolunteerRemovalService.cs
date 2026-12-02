using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using ReFrog.Contracts.Administration;
using ReFrog.Contracts.Api;
using ReFrog.Server.Features.Administration.Persistence;
using ReFrog.Server.Features.Authentication.Persistence;
using ReFrog.Server.Features.Info;
using ReFrog.Server.Features.Volunteer;
using ReFrog.Server.Persistence;
using static ReFrog.Contracts.Administration.VolunteerAccessRemovalApi;

namespace ReFrog.Server.Features.Administration;

internal sealed class VolunteerRemovalService(
    EventConfigService events,
    VolunteerRemovalAccessStore access,
    VolunteerRemovalReceiptStore receipts,
    VolunteerAccessRequestReviewService requests,
    AssignmentService assignments,
    IAdminAuditLog audit,
    SqlUnitOfWork unitOfWork,
    IDataProtectionProvider protection,
    TimeProvider clock,
    ILogger<VolunteerRemovalService> logger)
{
    private readonly IDataProtector protector = protection.CreateProtector("ReFrog.VolunteerRemoval.Confirmation.v1");
    private static readonly Action<ILogger, string, string, int, Exception?> LogFailure =
        LoggerMessage.Define<string, string, int>(LogLevel.Error, new EventId(7212, "VolunteerRemovalFailure"),
            "Volunteer removal failed at {Stage} ({FailureType}, {FailureCode})");

    public async Task<AdminReply<IReadOnlyList<VolunteerRemovalTarget>>> ListAsync(
        Guid actorId, CancellationToken cancellationToken)
    {
        try
        {
            var selected = await events.GetCurrentEventAsync(cancellationToken);
            return Eligible(selected)
                ? Success(await access.ListAsync(selected!.Id, actorId, cancellationToken))
                : NoEvent<IReadOnlyList<VolunteerRemovalTarget>>();
        }
        catch (Exception failure) when (failure is not OperationCanceledException)
        {
            return Unavailable<IReadOnlyList<VolunteerRemovalTarget>>("list", failure);
        }
    }

    public async Task<AdminReply<VolunteerRemovalContext>> ContextAsync(
        string? kind, string? target, Guid actorId, CancellationToken cancellationToken)
    {
        if (kind is not (Account or EmailApproval))
        {
            return Invalid<VolunteerRemovalContext>("targetKind", "Select a target type.");
        }
        if (!Guid.TryParse(target, out var targetId) || targetId == Guid.Empty)
        {
            return Invalid<VolunteerRemovalContext>("targetId", "Select a volunteer access target.");
        }

        try
        {
            await using var tx = await unitOfWork.BeginAsync(cancellationToken);
            var selected = await events.GetCurrentEventForUpdateAsync(cancellationToken);
            if (!Eligible(selected))
            {
                return NoEvent<VolunteerRemovalContext>();
            }

            var locked = await access.LockAsync(selected!.Id, kind, targetId, actorId, cancellationToken);
            if (locked is null)
            {
                return NotFound<VolunteerRemovalContext>();
            }
            if (!Eligible(selected))
            {
                return NoEvent<VolunteerRemovalContext>();
            }
            var state = locked.Observation;
            var choices = Choices(kind, state);
            if (choices.Length == 0)
            {
                return kind == EmailApproval ? Stale<VolunteerRemovalContext>() : NotFound<VolunteerRemovalContext>();
            }

            var payload = new Confirmation(actorId, selected.Id, kind, targetId, Fingerprint(state), choices);
            return Success(new VolunteerRemovalContext(selected.Id, kind, targetId, state.Label, state.State,
                state.Restricted, choices, protector.Protect(JsonSerializer.Serialize(payload))));
        }
        catch (Exception failure) when (failure is not OperationCanceledException)
        {
            return Unavailable<VolunteerRemovalContext>("confirmation", failure);
        }
    }

    public async Task<AdminReply<VolunteerRemovalResult>> RemoveAsync(
        VolunteerRemovalRequest request, Guid actorId, CancellationToken cancellationToken)
    {
        if (request.AttemptId == Guid.Empty)
        {
            return Invalid<VolunteerRemovalResult>("attemptId", "Use the confirmed removal attempt.");
        }
        if (request.Choice is not (RemoveRole or RemoveRoleAndRestrict or RevokeApproval))
        {
            return Invalid<VolunteerRemovalResult>("choice", "Choose an available removal action.");
        }
        if (string.IsNullOrWhiteSpace(request.Confirmation))
        {
            return Invalid<VolunteerRemovalResult>("confirmation", "Confirm the selected removal action.");
        }

        var confirmation = ReadConfirmation(request.Confirmation);
        if (confirmation is null || confirmation.ActorId != actorId)
        {
            return Stale<VolunteerRemovalResult>();
        }
        var tokenHash = Hash(request.Confirmation);
        var writeStarted = false;
        var commitStarted = false;
        try
        {
            var recorded = await receipts.ReadAsync(actorId, request.AttemptId, cancellationToken);
            if (recorded is not null)
            {
                return Replay(recorded, request.Choice, tokenHash);
            }

            await using var tx = await unitOfWork.BeginAsync(cancellationToken);
            var selected = await events.GetCurrentEventForUpdateAsync(cancellationToken);
            recorded = await receipts.LockAsync(actorId, request.AttemptId, cancellationToken);
            if (recorded is not null)
            {
                return Replay(recorded, request.Choice, tokenHash);
            }
            if (!confirmation.Choices.Contains(request.Choice))
            {
                return Invalid<VolunteerRemovalResult>("choice", "Choose an available removal action.");
            }
            if (!Eligible(selected) || selected!.Id != confirmation.EventId)
            {
                return Stale<VolunteerRemovalResult>();
            }

            var locked = await access.LockAsync(selected.Id, confirmation.Kind, confirmation.TargetId, actorId,
                cancellationToken);
            if (locked is null)
            {
                return NotFound<VolunteerRemovalResult>();
            }
            if (!Eligible(selected))
            {
                return Stale<VolunteerRemovalResult>();
            }
            var state = locked.Observation;
            var actual = Fingerprint(state);
            var sameState = confirmation.State == actual;
            if (!sameState && !await receipts.HasEquivalentChangeAsync(selected.Id, confirmation.Kind,
                    confirmation.TargetId, request.Choice, confirmation.State, actual, cancellationToken))
            {
                return Stale<VolunteerRemovalResult>();
            }
            if (sameState && !Choices(confirmation.Kind, state).Contains(request.Choice))
            {
                return Stale<VolunteerRemovalResult>();
            }

            var accountEffect = request.Choice != RevokeApproval && (locked.Grant is not null ||
                locked.Approval is not null || (request.Choice == RemoveRoleAndRestrict && state.Restricted == false));
            var approvalEffect = request.Choice == RevokeApproval && state.OutstandingId == confirmation.TargetId;
            var effective = sameState && (accountEffect || approvalEffect);
            var after = state;
            if (effective)
            {
                if (accountEffect)
                {
                    await requests.LockGenerationAsync(state.AccountId!.Value, selected.Id, state.Generation,
                        cancellationToken);
                }

                writeStarted = true;
                await access.SaveRemovalAsync(locked, selected.Id, request.Choice, clock.GetUtcNow(), cancellationToken);
                var savedTarget = await access.LockAsync(selected.Id, confirmation.Kind, confirmation.TargetId,
                    actorId, cancellationToken);
                after = savedTarget?.Observation ?? throw new InvalidOperationException("Removal target disappeared.");
                if (accountEffect)
                {
                    await assignments.ReleaseFutureHoldsAsync(state.AccountId!.Value, selected.Id, cancellationToken);
                }
            }

            var receipt = new VolunteerRemovalReceipt
            {
                ActorId = actorId,
                AttemptId = request.AttemptId,
                EventId = selected.Id,
                TargetId = confirmation.TargetId,
                TargetKind = confirmation.Kind,
                Choice = request.Choice,
                Outcome = effective ? Removed : AlreadyRemoved,
                ConfirmationHash = tokenHash,
                BeforeState = confirmation.State,
                AfterState = Fingerprint(after),
                Restricted = after.Restricted,
            };
            writeStarted = true;
            await receipts.SaveAsync(receipt, cancellationToken);
            if (effective)
            {
                audit.Record(actorId, request.Choice, confirmation.Kind, confirmation.TargetId.ToString());
                await audit.SaveAsync(cancellationToken);
            }
            commitStarted = true;
            await tx.CommitAsync(cancellationToken);
            return Success(Result(receipt));
        }
        catch (Exception failure) when (failure is not OperationCanceledException)
        {
            if (!writeStarted)
            {
                return Unavailable<VolunteerRemovalResult>("prerequisites", failure);
            }
            Log(commitStarted ? "commit" : "save", failure);
            return Failure<VolunteerRemovalResult>(503, ApiErrorCategory.Unavailable,
                commitStarted ? "REQUEST_OUTCOME_UNKNOWN" : "NOT_RECORDED",
                commitStarted ? "Removal may have been saved. Check the original attempt." :
                    "Removal was not recorded. Try again.");
        }
    }

    public async Task<AdminReply<VolunteerRemovalResult>> RecoverAsync(
        Guid actorId, string attempt, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(attempt, out var attemptId) || attemptId == Guid.Empty)
        {
            return Invalid<VolunteerRemovalResult>("attemptId", "Use the original removal attempt.");
        }
        try
        {
            var receipt = await receipts.ReadAsync(actorId, attemptId, cancellationToken);
            return receipt is null ? NotFound<VolunteerRemovalResult>() : Success(Result(receipt));
        }
        catch (Exception failure) when (failure is not OperationCanceledException)
        {
            return Unavailable<VolunteerRemovalResult>("recovery", failure);
        }
    }

    private bool Eligible(ConfiguredEvent? selected) =>
        selected is not null && clock.GetUtcNow() < selected.VolunteerAccessEndsAt;

    private static string[] Choices(string kind, RemovalAccessObservation state) =>
        kind == EmailApproval
            ? state.State == VolunteerEmailApprovalDisposition.Outstanding ? [RevokeApproval] : []
            : state.State is "ROLE_ACTIVE" or Removed
                ? state.Restricted == true ? [RemoveRoleAndRestrict] : [RemoveRole, RemoveRoleAndRestrict]
                : [];

    private Confirmation? ReadConfirmation(string value)
    {
        try
        {
            return JsonSerializer.Deserialize<Confirmation>(protector.Unprotect(value));
        }
        catch (Exception failure) when (failure is CryptographicException or JsonException)
        {
            return null;
        }
    }

    private static string Fingerprint(RemovalAccessObservation observation) =>
        Hash(JsonSerializer.Serialize(observation));

    private static string Hash(string text) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));

    private static AdminReply<VolunteerRemovalResult> Replay(
        VolunteerRemovalReceipt receipt, string choice, string confirmationHash) =>
        receipt.Choice == choice && receipt.ConfirmationHash == confirmationHash
            ? Success(Result(receipt))
            : Failure<VolunteerRemovalResult>(409, ApiErrorCategory.Validation, "REQUEST_ID_REUSED",
                "Start a new removal attempt for the changed input.");

    private static VolunteerRemovalResult Result(VolunteerRemovalReceipt receipt) =>
        new(receipt.AttemptId, receipt.EventId, receipt.TargetKind, receipt.TargetId, receipt.Choice,
            receipt.Outcome, receipt.Restricted);

    private static AdminReply<T> Success<T>(T value) => new(200, ApiResponse.Success(value));

    private static AdminReply<T> Invalid<T>(string field, string message) =>
        Failure<T>(422, ApiErrorCategory.Validation, "VALIDATION_FAILED", message,
            new Dictionary<string, string> { [field] = message });

    private static AdminReply<T> Stale<T>() =>
        Failure<T>(409, ApiErrorCategory.Validation, "REMOVAL_CONTEXT_STALE",
            "Volunteer access changed. Review the target and confirm again.");

    private static AdminReply<T> NoEvent<T>() =>
        Failure<T>(409, ApiErrorCategory.Validation, "NO_CURRENT_EVENT", "No eligible volunteer event is configured.");

    private static AdminReply<T> NotFound<T>() =>
        Failure<T>(404, ApiErrorCategory.Validation, "NOT_FOUND", "The removal target or attempt was not found.");

    private AdminReply<T> Unavailable<T>(string stage, Exception failure)
    {
        Log(stage, failure);
        return Failure<T>(503, ApiErrorCategory.Unavailable, "UNAVAILABLE",
            "Volunteer removal is temporarily unavailable. Try again.");
    }

    private void Log(string stage, Exception failure)
    {
        var cause = failure.GetBaseException();
        LogFailure(logger, stage, cause.GetType().Name, cause.HResult, null);
    }

    private static AdminReply<T> Failure<T>(
        int status, ApiErrorCategory category, string code, string message,
        IReadOnlyDictionary<string, string>? fields = null) =>
        new(status, ApiResponse.Failure<T>(new ApiError(category, code, message, fields)));

    private sealed record Confirmation(Guid ActorId, Guid EventId, string Kind, Guid TargetId,
        string State, string[] Choices);
}
