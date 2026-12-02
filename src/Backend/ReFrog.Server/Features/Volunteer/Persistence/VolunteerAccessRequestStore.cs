using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using ReFrog.Contracts.Volunteer;
using ReFrog.Server.Persistence;

namespace ReFrog.Server.Features.Volunteer.Persistence;

internal sealed class VolunteerAccessRequestStore(VolDbContext db, SqlUnitOfWork unitOfWork)
{
    public const string RequestScopeIndex = "UQ_VolunteerAccessRequest_Account_Event_Generation";

    public async Task<VolunteerAccessAttempt?> ReadAttemptAsync(
        Guid accountId, Guid attemptId, CancellationToken cancellationToken)
    {
        await unitOfWork.JoinIfOpenAsync(db, cancellationToken);
        return await db.Set<VolunteerAccessAttempt>().AsNoTracking()
            .SingleOrDefaultAsync(row => row.AccountId == accountId && row.AttemptId == attemptId, cancellationToken);
    }

    public async Task<VolunteerAccessRequest?> LockRequestAsync(
        Guid accountId, Guid eventId, long generation, CancellationToken cancellationToken)
    {
        await unitOfWork.EnlistAsync(db, cancellationToken);
        return await db.Set<VolunteerAccessRequest>()
            .FromSqlInterpolated($"""
                SELECT * FROM [vol].[VolunteerAccessRequests] WITH (UPDLOCK, HOLDLOCK, INDEX([UQ_VolunteerAccessRequest_Account_Event_Generation]))
                WHERE [AccountId] = {accountId} AND [EventId] = {eventId} AND [Generation] = {generation}
                """)
            .AsNoTracking().SingleOrDefaultAsync(cancellationToken);
    }

    public Task<VolunteerAccessRequest?> LatestDeclineAsync(
        Guid accountId, Guid eventId, CancellationToken cancellationToken) =>
        EventRequests(accountId, eventId, VolunteerRequestStatus.Declined).FirstOrDefaultAsync(cancellationToken);

    public Task<VolunteerAccessRequest?> LatestApprovalAsync(
        Guid accountId, Guid eventId, CancellationToken cancellationToken) =>
        EventRequests(accountId, eventId, VolunteerRequestStatus.Approved).FirstOrDefaultAsync(cancellationToken);

    private IOrderedQueryable<VolunteerAccessRequest> EventRequests(Guid accountId, Guid eventId, string status) =>
        db.Set<VolunteerAccessRequest>().AsNoTracking()
            .Where(row => row.AccountId == accountId && row.EventId == eventId && row.Status == status)
            .OrderByDescending(row => row.Generation);

    public async Task SaveAsync(
        VolunteerAccessRequest? newRequest, VolunteerAccessAttempt attempt, CancellationToken cancellationToken)
    {
        await unitOfWork.EnlistAsync(db, cancellationToken);
        if (newRequest is not null)
        {
            db.Set<VolunteerAccessRequest>().Add(newRequest);
        }
        db.Set<VolunteerAccessAttempt>().Add(attempt);
        await db.SaveChangesAsync(cancellationToken);
    }

    public static bool IsDuplicateScope(DbUpdateException failure) =>
        failure.InnerException is SqlException { Number: 2601 or 2627 } sql &&
        sql.Message.Contains($"'{RequestScopeIndex}'", StringComparison.Ordinal);
}
