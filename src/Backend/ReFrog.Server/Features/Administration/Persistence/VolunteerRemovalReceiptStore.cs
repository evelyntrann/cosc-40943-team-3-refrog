using Microsoft.EntityFrameworkCore;
using ReFrog.Contracts.Administration;
using ReFrog.Server.Persistence;

namespace ReFrog.Server.Features.Administration.Persistence;

internal sealed class VolunteerRemovalReceiptStore(AdmDbContext db, SqlUnitOfWork unitOfWork)
{
    public Task<VolunteerRemovalReceipt?> ReadAsync(
        Guid actorId, Guid attemptId, CancellationToken cancellationToken) =>
        db.Set<VolunteerRemovalReceipt>().AsNoTracking().SingleOrDefaultAsync(
            row => row.ActorId == actorId && row.AttemptId == attemptId, cancellationToken);

    public async Task<VolunteerRemovalReceipt?> LockAsync(
        Guid actorId, Guid attemptId, CancellationToken cancellationToken)
    {
        await unitOfWork.EnlistAsync(db, cancellationToken);
        return await db.Set<VolunteerRemovalReceipt>().FromSqlInterpolated($"""
            SELECT * FROM [adm].[VolunteerRemovalReceipts] WITH (UPDLOCK, HOLDLOCK)
            WHERE [ActorId] = {actorId} AND [AttemptId] = {attemptId}
            """).AsNoTracking().SingleOrDefaultAsync(cancellationToken);
    }

    public Task<bool> HasEquivalentChangeAsync(
        Guid eventId, string kind, Guid targetId, string choice, string before, string after,
        CancellationToken cancellationToken) =>
        db.Set<VolunteerRemovalReceipt>().AnyAsync(row => row.EventId == eventId && row.TargetKind == kind &&
            row.TargetId == targetId && row.Choice == choice && row.Outcome == VolunteerAccessRemovalApi.Removed &&
            row.BeforeState == before && row.AfterState == after, cancellationToken);

    public async Task SaveAsync(VolunteerRemovalReceipt receipt, CancellationToken cancellationToken)
    {
        db.Set<VolunteerRemovalReceipt>().Add(receipt);
        await db.SaveChangesAsync(cancellationToken);
    }
}
