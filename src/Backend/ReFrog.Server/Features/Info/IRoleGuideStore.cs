namespace ReFrog.Server.Features.Info;

public interface IRoleGuideStore
{
    Task<RoleGuideRead> FindActiveGuideAsync(string role, CancellationToken cancellationToken);
}

public sealed record RoleGuideRead(bool HasActiveEvent, StoredRoleGuide? Guide);

public sealed record StoredRoleGuide(string Role, string Title, string SummaryText,
    string DetailedStepsJson, string RulesSummary, string FaqsJson);
