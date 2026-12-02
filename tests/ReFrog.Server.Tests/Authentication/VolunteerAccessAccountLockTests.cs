using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using ReFrog.Server.Features.Authentication;
using ReFrog.Server.Features.Authentication.Persistence;
using ReFrog.Server.Persistence;
using ReFrog.Server.Tests.Support;

namespace ReFrog.Server.Tests.Authentication;

[TestClass]
public sealed class VolunteerAccessAccountLockTests
{
    private static readonly DateTimeOffset Now = new(2027, 5, 4, 20, 0, 0, TimeSpan.Zero);
    private const string Email = "lock-test@example.test";

    [TestMethod]
    public async Task LockRequiresAnOpenSharedTransaction()
    {
        await using var host = await SqlTestHost.CreateAsync(Now);
        await using var scope = host.Factory.Services.CreateAsyncScope();
        var accountLock = scope.ServiceProvider.GetRequiredService<VolunteerAccessAccountLock>();

        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() =>
            accountLock.TryAcquireAsync(Guid.NewGuid(), CancellationToken.None));
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public async Task AccountLockBlocksACompetingWriterUntilTransactionEnds(bool commit)
    {
        await using var host = await SqlTestHost.CreateAsync(Now);
        var accountId = await SeedAccountAsync(host);
        await using var scope = host.Factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var unitOfWork = services.GetRequiredService<SqlUnitOfWork>();
        var db = services.GetRequiredService<AuthDbContext>();
        var accountLock = services.GetRequiredService<VolunteerAccessAccountLock>();
        Assert.AreNotSame(unitOfWork.Connection, db.Database.GetDbConnection());

        await using var competingConnection = new SqlConnection(host.ConnectionString);
        await competingConnection.OpenAsync();
        await using var competingWrite = competingConnection.CreateCommand();
        competingWrite.CommandText =
            "SET LOCK_TIMEOUT 1000; UPDATE [dbo].[AspNetUsers] SET [EmailConfirmed] = 0 WHERE [Id] = @id";
        competingWrite.Parameters.AddWithValue("@id", accountId);

        await using (var transaction = await unitOfWork.BeginAsync(CancellationToken.None))
        {
            Assert.IsTrue(await accountLock.TryAcquireAsync(accountId, CancellationToken.None));
            Assert.AreSame(unitOfWork.Connection, db.Database.GetDbConnection());
            Assert.AreSame(unitOfWork.Current, db.Database.CurrentTransaction?.GetDbTransaction());

            var denied = await Assert.ThrowsExactlyAsync<SqlException>(() => competingWrite.ExecuteNonQueryAsync());
            Assert.AreEqual(1222, denied.Number);

            if (commit)
            {
                await transaction.CommitAsync(CancellationToken.None);
            }
        }

        Assert.IsNull(unitOfWork.Current);
        Assert.IsNull(db.Database.CurrentTransaction);
        Assert.AreEqual(1, await competingWrite.ExecuteNonQueryAsync());
    }

    [TestMethod]
    public async Task AccountDirectoryCanReadWhileAnotherAreaOwnsTheTransaction()
    {
        await using var host = await SqlTestHost.CreateAsync(Now);
        var accountId = await SeedAccountAsync(host);
        await using var scope = host.Factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var unitOfWork = services.GetRequiredService<SqlUnitOfWork>();
        await using var transaction = await unitOfWork.BeginAsync(CancellationToken.None);

        var directory = services.GetRequiredService<IAccountEmailDirectory>();
        var emails = await directory.GetEmailsAsync([accountId], CancellationToken.None);
        Assert.AreEqual(Email, emails[accountId]);
        await transaction.CommitAsync(CancellationToken.None);
    }

    private static async Task<Guid> SeedAccountAsync(SqlTestHost host)
    {
        var id = Guid.NewGuid();
        await host.WithAsync<AuthDbContext>(db =>
        {
            db.Users.Add(new AuthAccount { Id = id, Email = Email, EmailConfirmed = true });
            return db.SaveChangesAsync();
        });
        return id;
    }
}
