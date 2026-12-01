using Microsoft.EntityFrameworkCore;

namespace ReFrog.Server.Features.Info.Persistence;

public sealed class EfRoleGuideStore(InfoDbContext db) : IRoleGuideStore
{
    public async Task<RoleGuideRead> FindActiveGuideAsync(string role, CancellationToken cancellationToken)
    {
        var result = await db.Events.AsNoTracking()
            .Where(e => e.Status == ReFrogEventStatus.Active)
            .Select(e => new
            {
                Guide = db.Guidelines.Where(g => g.EventId == e.Id && g.TargetRole == role)
                    .Select(g => new StoredRoleGuide(g.TargetRole, g.Title, g.SummaryText,
                        g.DetailedStepsJson, g.RulesSummary, g.FaqsJson)).SingleOrDefault(),
            })
            .SingleOrDefaultAsync(cancellationToken);
        return new RoleGuideRead(result is not null, result?.Guide);
    }
}
