using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using ReFrog.Server.Features.Info;
using ReFrog.Server.Features.Volunteer;
using ReFrog.Server.Persistence;

namespace ReFrog.Server.Features.Authentication.Persistence;

public sealed class EfVolunteerAccessStateProvider(
    AuthDbContext db,
    ILookupNormalizer normalizer,
    EventConfigService events,
    TimeProvider clock,
    VolunteerAccessAccountLock accountLock,
    SqlUnitOfWork unitOfWork) : IVolunteerAccessStateProvider, IEventVolunteerAccessProvider, IEventVolunteerAccessWriter
{
    public Task<VolunteerAccessState> CurrentStateAsync(Guid accountId, CancellationToken cancellationToken) =>
        ReadAsync(async () =>
        {
            if (await IsRestrictedAsync(accountId, cancellationToken))
            {
                return VolunteerAccessState.Restricted;
            }

            var current = await events.GetCurrentEventAsync(cancellationToken);
            if (current is null)
            {
                return VolunteerAccessState.None;
            }

            var access = await ReadEventAsync(accountId, current.Id, false, current, cancellationToken);
            return access.State;
        });

    public Task<EventVolunteerAccess> ForEventAsync(
        Guid accountId, Guid eventId, CancellationToken cancellationToken) =>
        ReadAsync(() => ReadEventAsync(accountId, eventId, cancellationToken));

    public Task<EventVolunteerAccess> ForEventForUpdateAsync(
        Guid accountId, Guid eventId, CancellationToken cancellationToken) =>
        WithAccountLockAsync(accountId, () => ReadEventAsync(accountId, eventId, cancellationToken), cancellationToken);

    public Task<VolunteerAccessEndEvidence?> EndEvidenceForUpdateAsync(
        Guid accountId, Guid eventId, long generation, CancellationToken cancellationToken) =>
        WithAccountLockAsync<VolunteerAccessEndEvidence?>(accountId, async () =>
        {
            var grant = await EventRows(accountId, eventId)
                .SingleOrDefaultAsync(row => row.Generation == generation, cancellationToken);
            if (grant?.GrantedAt is not { } grantedAt)
            {
                return null;
            }

            var now = clock.GetUtcNow();
            ValidateGrantDates(grantedAt, grant.RevokedAt, now);
            if (grant.RevokedAt is { } revokedAt)
            {
                return new VolunteerAccessEndEvidence(
                    eventId, generation, VolunteerAccessEndReason.Removed, revokedAt);
            }

            var cutoff = await ReadCutoffAsync(eventId, null, cancellationToken);
            return now >= cutoff
                ? new VolunteerAccessEndEvidence(eventId, generation, VolunteerAccessEndReason.Expired, cutoff)
                : null;
        }, cancellationToken);

    public Task<VolunteerGrantOutcome> GrantForUpdateAsync(
        Guid accountId,
        Guid eventId,
        long expectedGeneration,
        DateTimeOffset grantedAt,
        CancellationToken cancellationToken) =>
        WithAccountLockAsync(accountId, async () =>
        {
            if (await IsRestrictedAsync(accountId, cancellationToken))
            {
                return VolunteerGrantOutcome.Restricted;
            }

            var latest = await db.VolunteerEventAccesses
                .Where(row => row.AccountId == accountId && row.EventId == eventId)
                .OrderByDescending(row => row.Generation)
                .FirstOrDefaultAsync(cancellationToken);
            var generation = latest?.Generation ?? 0;
            if (generation != expectedGeneration)
            {
                return VolunteerGrantOutcome.StaleGeneration;
            }

            if (latest?.GrantedAt is not null && latest.RevokedAt is null)
            {
                return VolunteerGrantOutcome.Existing;
            }

            if (latest is null)
            {
                db.VolunteerEventAccesses.Add(new VolunteerEventAccess
                {
                    AccountId = accountId,
                    EventId = eventId,
                    Generation = expectedGeneration,
                    GrantedAt = grantedAt,
                });
            }
            else
            {
                if (latest.RevokedAt is not null)
                {
                    return VolunteerGrantOutcome.StaleGeneration;
                }

                latest.GrantedAt = grantedAt;
            }

            await db.SaveChangesAsync(cancellationToken);
            return VolunteerGrantOutcome.Granted;
        }, cancellationToken);

    private async Task<EventVolunteerAccess> ReadEventAsync(
        Guid accountId, Guid eventId, CancellationToken cancellationToken) =>
        await ReadEventAsync(accountId, eventId, await IsRestrictedAsync(accountId, cancellationToken),
            null, cancellationToken);

    private async Task<EventVolunteerAccess> ReadEventAsync(
        Guid accountId, Guid eventId, bool restricted, ConfiguredEvent? configuredEvent,
        CancellationToken cancellationToken)
    {
        var row = await EventRows(accountId, eventId).OrderByDescending(row => row.Generation)
            .FirstOrDefaultAsync(cancellationToken);
        var generation = row?.Generation ?? 0;
        if (restricted)
        {
            return new EventVolunteerAccess(VolunteerAccessState.Restricted, generation);
        }

        if (row?.GrantedAt is not { } grantedAt)
        {
            return new EventVolunteerAccess(VolunteerAccessState.None, generation);
        }

        var now = clock.GetUtcNow();
        ValidateGrantDates(grantedAt, row.RevokedAt, now);
        var active = row.RevokedAt is null && now < await ReadCutoffAsync(eventId, configuredEvent, cancellationToken);
        return new EventVolunteerAccess(active ? VolunteerAccessState.RoleActive : VolunteerAccessState.None, generation);
    }

    private IQueryable<VolunteerEventAccess> EventRows(Guid accountId, Guid eventId) =>
        db.VolunteerEventAccesses.AsNoTracking().Where(row => row.AccountId == accountId && row.EventId == eventId);

    private async Task<bool> IsRestrictedAsync(Guid accountId, CancellationToken cancellationToken)
    {
        var normalized = normalizer.NormalizeName(VolunteerAuthorization.VolunteerRestrictedRole);
        var restricted = await db.Users.Where(user => user.Id == accountId)
            .Select(user => (bool?)db.UserRoles.Any(link => link.UserId == user.Id &&
                db.Roles.Any(role => role.Id == link.RoleId && role.NormalizedName == normalized)))
            .SingleOrDefaultAsync(cancellationToken);
        return restricted ?? throw new AccessStateUnavailableException();
    }

    private async Task<DateTimeOffset> ReadCutoffAsync(
        Guid eventId, ConfiguredEvent? configuredEvent, CancellationToken cancellationToken)
    {
        var selected = configuredEvent ?? await events.FindEventAsync(eventId, cancellationToken);
        return selected?.VolunteerAccessEndsAt ?? throw new AccessStateUnavailableException();
    }

    private async Task<T> WithAccountLockAsync<T>(
        Guid accountId, Func<Task<T>> read, CancellationToken cancellationToken)
    {
        if (unitOfWork.Current is null)
        {
            throw new InvalidOperationException("A locked access read requires an open shared transaction.");
        }

        return await ReadAsync(async () =>
        {
            if (!await accountLock.TryAcquireAsync(accountId, cancellationToken))
            {
                throw new AccessStateUnavailableException();
            }

            return await read();
        });
    }

    private static void ValidateGrantDates(DateTimeOffset grantedAt, DateTimeOffset? revokedAt, DateTimeOffset now)
    {
        if (grantedAt > now || revokedAt > now)
        {
            throw new AccessStateUnavailableException();
        }
    }

    private static async Task<T> ReadAsync<T>(Func<Task<T>> read)
    {
        try
        {
            return await read();
        }
        catch (Exception failure) when (failure is not (OperationCanceledException or AccessStateUnavailableException))
        {
            throw new AccessStateUnavailableException(failure);
        }
    }
}
