namespace ReFrog.Contracts.Administration;

public static class VolunteerRequestReviewApi
{
    public const string Path = "api/v1/admin/volunteer-access-requests";
}

public static class VolunteerRequestDecision
{
    public const string Approve = "APPROVE";
    public const string Decline = "DECLINE";
}

public sealed record VolunteerRequestReviewSummary(
    Guid RequestId, string AccountEmail, DateTimeOffset RequestedAt);

public sealed record VolunteerRequestReviewList(
    Guid EventId, int EventYear, IReadOnlyList<VolunteerRequestReviewSummary> Requests);

public sealed record VolunteerRequestReviewDetail(
    Guid RequestId,
    Guid EventId,
    int EventYear,
    string? AccountEmail,
    string Status,
    string? VolunteerAccess,
    bool CanDecide,
    DateTimeOffset? RequestedAt,
    DateTimeOffset? StatusChangedAt);

public sealed record VolunteerRequestDecisionRequest(string? Decision);
