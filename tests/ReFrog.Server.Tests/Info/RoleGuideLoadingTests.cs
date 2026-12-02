using Microsoft.EntityFrameworkCore;
using System.Net.Http.Json;
using ReFrog.Contracts.Api;
using ReFrog.Contracts.Info;
using ReFrog.Server.Features.Info.Persistence;
using ReFrog.Server.Tests.Support;

namespace ReFrog.Server.Tests.Info;

[TestClass]
public sealed class RoleGuideLoadingTests
{
    [TestMethod]
    public async Task ReviewedLoadingScriptCreatesThreeGuidesAndPreservesExistingCopy()
    {
        await using var host = await SqlTestHost.CreateAsync(DateTimeOffset.UnixEpoch);
        var active = RoleGuidePersistenceTests.SampleEvent();
        await host.WithAsync<InfoDbContext>(async db =>
        {
            db.Events.Add(active);
            await db.SaveChangesAsync();
        });
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "ReFrog.slnx")))
        {
            root = root.Parent;
        }

        Assert.IsNotNull(root);
        var script = (await File.ReadAllTextAsync(Path.Combine(root.FullName, "docs/operations/load-role-guides.sql")))
            .Replace("$(EventId)", active.Id.ToString(), StringComparison.Ordinal);
        await host.WithAsync<InfoDbContext>(async db =>
        {
            await ExecuteScriptAsync(db, script);
            var guides = await db.Guidelines.OrderBy(x => x.TargetRole).ToListAsync();
            Assert.HasCount(3, guides);
            StringAssert.Contains(guides[0].DetailedStepsJson, "electronics (working or not)");
            StringAssert.Contains(guides[0].DetailedStepsJson, "mattresses");
            guides[0].Title = "Reviewed event-specific title";
            await db.SaveChangesAsync();
            await ExecuteScriptAsync(db, script);
            Assert.AreEqual(3, await db.Guidelines.CountAsync());
        });
        await host.WithAsync<InfoDbContext>(async db =>
            Assert.AreEqual("Reviewed event-specific title", (await db.Guidelines.SingleAsync(g => g.TargetRole == "DONOR")).Title));
        using var client = host.CreateClient();
        foreach (var role in new[] { "DONOR", "SHOPPER", "VOLUNTEER" })
        {
            var response = await client.GetFromJsonAsync<ApiResponse<RoleGuideResponse>>(
                new Uri($"/api/v1/info/guides?role={role}", UriKind.Relative));
            Assert.IsNull(response?.Error);
            Assert.AreEqual(role, response!.Data!.Guide?.Role);
            Assert.IsNotEmpty(response.Data.Guide!.InstructionalSteps);
            Assert.IsNotEmpty(response.Data.Guide.Faqs);
        }
    }

    private static async Task ExecuteScriptAsync(InfoDbContext db, string script)
    {
        await db.Database.OpenConnectionAsync();
        await using var command = db.Database.GetDbConnection().CreateCommand();
        command.CommandText = script;
        await command.ExecuteNonQueryAsync();
    }
}
