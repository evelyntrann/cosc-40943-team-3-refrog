using System.Security.Claims;

namespace ReFrog.Server.Features.Authentication;

/// <summary>Current volunteer access (AUTH.md <c>IVolunteerAccessStateProvider</c>; <c>BR-volunteer-role-lifecycle</c>).</summary>
public enum VolunteerAccessState
{
    None,
    RoleActive,
    Restricted,
}

public sealed record EventVolunteerAccess(VolunteerAccessState State, long Generation);

public enum VolunteerAccessEndReason
{
    Removed,
    Expired,
}

public sealed record VolunteerAccessEndEvidence(
    Guid EventId, long Generation, VolunteerAccessEndReason Reason, DateTimeOffset EndedAt);

/// <summary>
/// Reads an account's current volunteer access from the database on every call, never from cookie claims
/// (<c>FR-AUTH-shopping-eligibility</c>). A failed read throws <see cref="AccessStateUnavailableException"/>,
/// never <see cref="VolunteerAccessState.None"/>.
/// </summary>
public interface IVolunteerAccessStateProvider
{
    Task<VolunteerAccessState> CurrentStateAsync(Guid accountId, CancellationToken cancellationToken);
}

/// <summary>Event IDs and generations come from trusted server records, never from client input.</summary>
public interface IEventVolunteerAccessProvider
{
    Task<EventVolunteerAccess> ForEventAsync(Guid accountId, Guid eventId, CancellationToken cancellationToken);

    Task<EventVolunteerAccess> ForEventForUpdateAsync(
        Guid accountId, Guid eventId, CancellationToken cancellationToken);

    Task<VolunteerAccessEndEvidence?> EndEvidenceForUpdateAsync(
        Guid accountId, Guid eventId, long generation, CancellationToken cancellationToken);
}

public enum VolunteerGrantOutcome
{
    Granted,
    Existing,
    Restricted,
    StaleGeneration,
}

/// <summary>
/// AUTH-owned event grant writer shared by every administrator grant path. The caller must already own the
/// coordinated transaction and supplies only trusted account, event, and generation values.
/// </summary>
public interface IEventVolunteerAccessWriter
{
    Task<VolunteerGrantOutcome> GrantForUpdateAsync(
        Guid accountId,
        Guid eventId,
        long expectedGeneration,
        DateTimeOffset grantedAt,
        CancellationToken cancellationToken);
}

/// <summary>
/// The signed-in account, taken only from the validated server principal, and its current trusted access
/// (AUTH.md <c>ICurrentUser</c>). No caller accepts an account id or role from the browser.
/// </summary>
public interface ICurrentUser
{
    /// <summary>The account id, or null when the request is not signed in.</summary>
    Guid? AccountId { get; }

    Task<VolunteerAccessState> CurrentVolunteerAccessAsync(CancellationToken cancellationToken);

    Task<EventVolunteerAccess> GetVolunteerAccessAsync(Guid eventId, CancellationToken cancellationToken);

    Task<EventVolunteerAccess> GetVolunteerAccessForUpdateAsync(Guid eventId, CancellationToken cancellationToken);

    Task<VolunteerAccessEndEvidence?> GetVolunteerAccessEndForUpdateAsync(
        Guid eventId, long generation, CancellationToken cancellationToken);
}

public sealed class CurrentUser(
    IHttpContextAccessor http,
    IVolunteerAccessStateProvider access,
    IEventVolunteerAccessProvider eventAccess) : ICurrentUser
{
    public Guid? AccountId
    {
        get
        {
            // The cookie handler has already validated the security stamp for this request (AuthCookieValidation).
            var principal = http.HttpContext?.User;
            return principal?.Identity?.IsAuthenticated == true &&
                Guid.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out var id)
                ? id
                : null;
        }
    }

    public Task<VolunteerAccessState> CurrentVolunteerAccessAsync(CancellationToken cancellationToken) =>
        access.CurrentStateAsync(RequireAccount(), cancellationToken);

    public Task<EventVolunteerAccess> GetVolunteerAccessAsync(Guid eventId, CancellationToken cancellationToken) =>
        eventAccess.ForEventAsync(RequireAccount(), eventId, cancellationToken);

    public Task<EventVolunteerAccess> GetVolunteerAccessForUpdateAsync(
        Guid eventId, CancellationToken cancellationToken) =>
        eventAccess.ForEventForUpdateAsync(RequireAccount(), eventId, cancellationToken);

    public Task<VolunteerAccessEndEvidence?> GetVolunteerAccessEndForUpdateAsync(
        Guid eventId, long generation, CancellationToken cancellationToken) =>
        eventAccess.EndEvidenceForUpdateAsync(RequireAccount(), eventId, generation, cancellationToken);

    private Guid RequireAccount() => AccountId ?? throw new InvalidOperationException("No signed-in account.");
}
