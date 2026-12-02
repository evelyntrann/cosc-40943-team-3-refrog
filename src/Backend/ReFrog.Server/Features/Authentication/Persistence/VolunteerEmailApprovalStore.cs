using Microsoft.EntityFrameworkCore;
using ReFrog.Contracts.Administration;
using ReFrog.Server.Persistence;

namespace ReFrog.Server.Features.Authentication.Persistence;

public sealed record VolunteerEmailIdentity(Guid AccountId, bool EmailConfirmed);

/// <summary>
/// AUTH-owned persistence for manual email approvals. SQL Server locks the normalized Identity key before the
/// approval key so registration, claim, grant and later revocation cannot retarget an approval.
/// </summary>
public class VolunteerEmailApprovalStore(AuthDbContext db, SqlUnitOfWork unitOfWork)
{
    public virtual async Task<IReadOnlyList<VolunteerEmailIdentity>> LockIdentityAsync(
        string normalizedEmail, CancellationToken cancellationToken)
    {
        await JoinAsync(cancellationToken);
        return await db.Users.FromSqlInterpolated($$"""
                SELECT * FROM [dbo].[AspNetUsers] WITH (UPDLOCK, HOLDLOCK, INDEX([EmailIndex]))
                WHERE [NormalizedEmail] = {{normalizedEmail}}
                """)
            .AsNoTracking()
            .Select(account => new VolunteerEmailIdentity(account.Id, account.EmailConfirmed))
            .ToListAsync(cancellationToken);
    }

    public virtual async Task<VolunteerEmailApprovalKey?> LockKeyAsync(
        Guid eventId, string normalizedEmail, CancellationToken cancellationToken)
    {
        await JoinAsync(cancellationToken);
        return await db.VolunteerEmailApprovalKeys.FromSqlInterpolated($$"""
                SELECT * FROM [VolunteerEmailApprovalKeys] WITH (UPDLOCK, HOLDLOCK)
                WHERE [EventId] = {{eventId}} AND [NormalizedEmail] = {{normalizedEmail}}
                """)
            .SingleOrDefaultAsync(cancellationToken);
    }

    public virtual async Task<VolunteerEmailApprovalAttempt?> LockAttemptAsync(
        Guid actorId, Guid attemptId, CancellationToken cancellationToken)
    {
        await JoinAsync(cancellationToken);
        return await db.VolunteerEmailApprovalAttempts.FromSqlInterpolated($$"""
                SELECT * FROM [VolunteerEmailApprovalAttempts] WITH (UPDLOCK, HOLDLOCK)
                WHERE [ActorAccountId] = {{actorId}} AND [AttemptId] = {{attemptId}}
                """)
            .AsNoTracking()
            .SingleOrDefaultAsync(cancellationToken);
    }

    public virtual Task<VolunteerEmailApproval?> FindOutstandingAsync(
        Guid eventId, string normalizedEmail, CancellationToken cancellationToken) =>
        db.VolunteerEmailApprovals.SingleOrDefaultAsync(row =>
            row.EventId == eventId && row.NormalizedEmail == normalizedEmail &&
            row.Disposition == VolunteerEmailApprovalDisposition.Outstanding, cancellationToken);

    public virtual Task<bool> HasOutstandingAsync(string normalizedEmail, CancellationToken cancellationToken) =>
        db.VolunteerEmailApprovals.AsNoTracking().AnyAsync(row =>
            row.NormalizedEmail == normalizedEmail &&
            row.Disposition == VolunteerEmailApprovalDisposition.Outstanding, cancellationToken);

    public virtual Task<VolunteerEmailApprovalAttempt?> ReadAttemptAsync(
        Guid actorId, Guid attemptId, CancellationToken cancellationToken) =>
        db.VolunteerEmailApprovalAttempts.AsNoTracking().SingleOrDefaultAsync(
            row => row.ActorAccountId == actorId && row.AttemptId == attemptId, cancellationToken);

    public virtual Task<VolunteerEmailApproval?> ReadApprovalAsync(
        Guid approvalId, CancellationToken cancellationToken) =>
        db.VolunteerEmailApprovals.AsNoTracking().SingleOrDefaultAsync(
            row => row.Id == approvalId, cancellationToken);

    public virtual void AddKey(VolunteerEmailApprovalKey key) => db.VolunteerEmailApprovalKeys.Add(key);

    public virtual void AddApproval(VolunteerEmailApproval approval) => db.VolunteerEmailApprovals.Add(approval);

    public virtual void AddAttempt(VolunteerEmailApprovalAttempt attempt) =>
        db.VolunteerEmailApprovalAttempts.Add(attempt);

    public virtual Task SaveAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);

    private async Task JoinAsync(CancellationToken cancellationToken)
    {
        if (unitOfWork.Current is null)
        {
            throw new InvalidOperationException("Volunteer email approval locking requires an open shared transaction.");
        }

        db.Database.SetDbConnection(unitOfWork.Connection, contextOwnsConnection: false);
        await unitOfWork.EnlistAsync(db, cancellationToken);
    }
}
