using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using ReFrog.Contracts.Administration;
using ReFrog.Server.Features.Volunteer;
using static ReFrog.Contracts.Administration.VolunteerAccessRemovalApi;

namespace ReFrog.Server.Features.Authentication.Persistence;

internal sealed record RemovalAccessObservation(
    string Label, Guid? AccountId, bool EmailConfirmed, long Generation, DateTimeOffset? GrantedAt,
    DateTimeOffset? LastRevokedAt, bool? Restricted, long Revision, Guid? OutstandingId, string State);

internal sealed record LockedRemovalAccess(
    RemovalAccessObservation Observation, VolunteerEventAccess? Grant,
    VolunteerEmailApproval? Approval, VolunteerEmailApprovalKey? Key);

internal sealed class VolunteerRemovalAccessStore(
    AuthDbContext db,
    VolunteerEmailApprovalStore approvals,
    VolunteerAccessAccountLock accountLock,
    ILookupNormalizer normalizer,
    TimeProvider clock)
{
    private IQueryable<Guid> Members(string roleName)
    {
        var name = normalizer.NormalizeName(roleName);
        return from link in db.UserRoles
               join role in db.Roles on link.RoleId equals role.Id
               where role.NormalizedName == name
               select link.UserId;
    }

    public async Task<IReadOnlyList<VolunteerRemovalTarget>> ListAsync(
        Guid eventId, Guid actorId, CancellationToken cancellationToken)
    {
        var admins = Members(SessionService.AdministratorRole);
        var accounts = await db.Users.AsNoTracking()
            .Where(user => user.Id != actorId && !admins.Contains(user.Id) && user.Email != null &&
                db.VolunteerEventAccesses.Any(row =>
                    row.AccountId == user.Id && row.EventId == eventId && row.GrantedAt != null))
            .Select(user => new VolunteerRemovalTarget(Account, user.Id, user.Email!))
            .ToListAsync(cancellationToken);
        var pending = await db.VolunteerEmailApprovals.AsNoTracking()
            .Where(row => row.EventId == eventId && row.Disposition == VolunteerEmailApprovalDisposition.Outstanding &&
                !db.Users.Any(user => user.NormalizedEmail == row.NormalizedEmail &&
                    (user.Id == actorId || admins.Contains(user.Id))))
            .Select(row => new VolunteerRemovalTarget(EmailApproval, row.Id, row.NormalizedEmail))
            .ToListAsync(cancellationToken);
        return accounts.Concat(pending).OrderBy(row => row.Label, StringComparer.OrdinalIgnoreCase)
            .ThenBy(row => row.TargetId).ToList();
    }

    public async Task<LockedRemovalAccess?> LockAsync(
        Guid eventId, string kind, Guid targetId, Guid actorId, CancellationToken cancellationToken)
    {
        var selected = kind == EmailApproval ? await approvals.ReadApprovalAsync(targetId, cancellationToken) : null;
        if (kind == EmailApproval && selected?.EventId != eventId)
        {
            return null;
        }

        var email = selected?.NormalizedEmail ?? await db.Users.AsNoTracking().Where(user => user.Id == targetId)
            .Select(user => user.NormalizedEmail).SingleOrDefaultAsync(cancellationToken);
        if (email is null)
        {
            return null;
        }

        var identities = await approvals.LockIdentityAsync(email, cancellationToken);
        if (identities.Count > 1)
        {
            throw new AccessStateUnavailableException();
        }

        var identity = identities.SingleOrDefault();
        var accountId = identity?.AccountId;
        if ((kind == Account && accountId != targetId) || accountId == actorId)
        {
            return null;
        }

        bool? restricted = null;
        string label = email;
        VolunteerEventAccess? latest = null;
        DateTimeOffset? lastRevokedAt = null;
        if (accountId is { } id)
        {
            if (!await accountLock.TryAcquireAsync(id, cancellationToken) ||
                await Members(SessionService.AdministratorRole).ContainsAsync(id, cancellationToken))
            {
                return null;
            }

            label = await db.Users.AsNoTracking().Where(user => user.Id == id)
                .Select(user => user.Email).SingleAsync(cancellationToken) ?? email;
            restricted = await Members(VolunteerAuthorization.VolunteerRestrictedRole)
                .ContainsAsync(id, cancellationToken);
            var history = db.VolunteerEventAccesses.Where(row => row.AccountId == id && row.EventId == eventId);
            latest = await history.OrderByDescending(row => row.Generation).FirstOrDefaultAsync(cancellationToken);
            lastRevokedAt = await history.MaxAsync(row => row.RevokedAt, cancellationToken);
            var now = clock.GetUtcNow();
            if (latest?.GrantedAt > now || lastRevokedAt > now)
            {
                throw new AccessStateUnavailableException();
            }
        }

        var key = await approvals.LockKeyAsync(eventId, email, cancellationToken);
        var outstanding = await approvals.FindOutstandingAsync(eventId, email, cancellationToken);
        if (outstanding is not null && (key is null || outstanding.Revision != key.Revision))
        {
            throw new AccessStateUnavailableException();
        }

        if (selected is not null)
        {
            selected = await approvals.ReadApprovalAsync(targetId, cancellationToken);
            if (selected is null)
            {
                return null;
            }
        }

        var grant = latest is { GrantedAt: not null, RevokedAt: null } ? latest : null;
        var state = selected?.Disposition ?? (grant is not null ? "ROLE_ACTIVE" :
            lastRevokedAt.HasValue ? Removed : "NONE");
        return new LockedRemovalAccess(
            new RemovalAccessObservation(label, accountId, identity?.EmailConfirmed ?? false,
                latest?.Generation ?? 0, grant?.GrantedAt, lastRevokedAt, restricted, key?.Revision ?? 0,
                outstanding?.Id, state),
            grant, outstanding, key);
    }

    public async Task SaveRemovalAsync(
        LockedRemovalAccess target, Guid eventId, string choice, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (choice != RevokeApproval)
        {
            var accountId = target.Observation.AccountId!.Value;
            if (target.Grant is not null)
            {
                target.Grant.RevokedAt = now;
            }

            db.VolunteerEventAccesses.Add(new VolunteerEventAccess
            {
                AccountId = accountId,
                EventId = eventId,
                Generation = checked(target.Observation.Generation + 1),
            });

            if (choice == RemoveRoleAndRestrict && target.Observation.Restricted == false)
            {
                var name = normalizer.NormalizeName(VolunteerAuthorization.VolunteerRestrictedRole);
                var role = await db.Roles.SingleOrDefaultAsync(row => row.NormalizedName == name, cancellationToken);
                if (role is null)
                {
                    role = new IdentityRole<Guid>(VolunteerAuthorization.VolunteerRestrictedRole)
                    {
                        Id = Guid.NewGuid(),
                        NormalizedName = name,
                        ConcurrencyStamp = Guid.NewGuid().ToString(),
                    };
                    db.Roles.Add(role);
                }
                db.UserRoles.Add(new IdentityUserRole<Guid> { UserId = accountId, RoleId = role.Id });
            }
        }

        if (target.Approval is { } approval)
        {
            approval.Disposition = VolunteerEmailApprovalDisposition.Revoked;
            approval.RevokedAt = now;
            target.Key!.Revision = checked(target.Key.Revision + 1);
        }

        await approvals.SaveAsync(cancellationToken);
    }
}
