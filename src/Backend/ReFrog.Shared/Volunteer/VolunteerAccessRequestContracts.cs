namespace ReFrog.Contracts.Volunteer;

public static class VolunteerRequestStatus
{
    public const string Pending = "PENDING";
    public const string Approved = "APPROVED";
    public const string Declined = "DECLINED";
}

public static class VolunteerRequestOutcome
{
    public const string Created = "CREATED";
    public const string Existing = "EXISTING";
}

public static class VolunteerAccessRequestApi
{
    public const string Path = "api/v1/me/volunteer-access-requests";
    public const string AttemptHeader = "Idempotency-Key";
}

public sealed record VolunteerRequestSummary(
    Guid RequestId, string Status, DateTimeOffset RequestedAt, DateTimeOffset StatusChangedAt);

public sealed record VolunteerRequestStatusResponse(
    Guid EventId, int EventYear, string VolunteerAccess, bool CanRequest, bool DeclinedForEvent,
    VolunteerRequestSummary? CurrentRequest, VolunteerRequestSummary? HistoricalApproval);

public sealed record VolunteerRequestReceipt(
    Guid AttemptId, Guid EventId, int EventYear, Guid RequestId, string Outcome, DateTimeOffset RecordedAt);

public sealed record VolunteerRequestSubmission(string? VolunteerAccess, VolunteerRequestReceipt? Receipt);
