using ReFrog.Contracts.Volunteer;
using ReFrog.Server.Features.Volunteer.Persistence;

namespace ReFrog.Server.Features.Volunteer;

/// <summary>
/// VOL-owned administrator contract for <c>UC-ADM-review-volunteer-request</c>. ADM receives immutable projections
/// and asks VOL to lock and transition the request; it never reads or writes VOL tables directly.
/// </summary>
internal sealed class VolunteerAccessRequestReviewService(
    VolunteerAccessRequestStore store,
    TimeProvider clock)
{
    public async Task<IReadOnlyList<VolunteerAccessRequestRecord>> ListPendingAsync(
        Guid eventId, CancellationToken cancellationToken) =>
        (await store.ListPendingAsync(eventId, cancellationToken)).Select(request => Project(request)!).ToList();

    public async Task<VolunteerAccessRequestRecord?> FindByIdAsync(
        Guid requestId, CancellationToken cancellationToken) =>
        Project(await store.FindByIdAsync(requestId, cancellationToken));

    public async Task<VolunteerAccessRequestRecord?> LockByIdAsync(
        Guid requestId, CancellationToken cancellationToken) =>
        Project(await store.LockByIdAsync(requestId, cancellationToken));

    internal async Task LockGenerationAsync(
        Guid accountId, Guid eventId, long generation, CancellationToken cancellationToken) =>
        _ = await store.LockRequestAsync(accountId, eventId, generation, cancellationToken);

    public async Task<VolunteerAccessRequestRecord> SaveDecisionAsync(
        Guid requestId, string status, CancellationToken cancellationToken)
    {
        var locked = await store.LockByIdAsync(requestId, cancellationToken) ??
            throw new InvalidOperationException("The locked volunteer request disappeared.");
        if (locked.Status != VolunteerRequestStatus.Pending ||
            status is not (VolunteerRequestStatus.Approved or VolunteerRequestStatus.Declined))
        {
            throw new InvalidOperationException("Only a pending request can receive a terminal decision.");
        }

        await store.SaveDecisionAsync(locked, status, clock.GetUtcNow(), cancellationToken);
        return Project(locked)!;
    }

    private static VolunteerAccessRequestRecord? Project(VolunteerAccessRequest? request) => request is null
        ? null
        : new VolunteerAccessRequestRecord(
            request.Id,
            request.AccountId,
            request.EventId,
            request.Generation,
            request.Status,
            request.RequestedAt,
            request.StatusChangedAt);
}

internal sealed record VolunteerAccessRequestRecord(
    Guid RequestId,
    Guid AccountId,
    Guid EventId,
    long Generation,
    string Status,
    DateTimeOffset RequestedAt,
    DateTimeOffset StatusChangedAt);
