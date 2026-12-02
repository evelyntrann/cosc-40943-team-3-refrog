using Microsoft.EntityFrameworkCore;
using ReFrog.Server.Persistence;

namespace ReFrog.Server.Features.Authentication.Persistence;

/// <summary>
/// Serializes coordinated volunteer access changes on the stable AUTH account even when no grant exists.
/// The caller owns the open transaction and must acquire this lock before reading access state (#150).
/// </summary>
public sealed class VolunteerAccessAccountLock(AuthDbContext db, SqlUnitOfWork unitOfWork)
{
    public async Task<bool> TryAcquireAsync(Guid accountId, CancellationToken cancellationToken)
    {
        if (unitOfWork.Current is null)
        {
            throw new InvalidOperationException("Volunteer access locking requires an open shared transaction.");
        }

        // Bind only for coordinated access. The independently configured context is also used to create databases.
        db.Database.SetDbConnection(unitOfWork.Connection, contextOwnsConnection: false);
        await unitOfWork.EnlistAsync(db, cancellationToken);

        var lockedAccount = await db.Users
            .FromSqlInterpolated($"SELECT * FROM [dbo].[AspNetUsers] WITH (UPDLOCK, HOLDLOCK) WHERE [Id] = {accountId}")
            .AsNoTracking()
            .Select(account => (Guid?)account.Id)
            .SingleOrDefaultAsync(cancellationToken);

        return lockedAccount.HasValue;
    }
}
