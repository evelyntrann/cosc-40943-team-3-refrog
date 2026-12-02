namespace ReFrog.Contracts.Administration;

public static class VolunteerEmailApprovalApi
{
    public const string Path = "api/v1/admin/volunteer-email-approvals";
}

public static class VolunteerEmailApprovalOutcome
{
    public const string Granted = "GRANTED";
    public const string AwaitingVerifiedSignIn = "AWAITING_VERIFIED_SIGN_IN";
    public const string Existing = "EXISTING";
}

public static class VolunteerEmailApprovalDisposition
{
    public const string Outstanding = "OUTSTANDING";
    public const string Claimed = "CLAIMED";
    public const string Revoked = "REVOKED";
}

public sealed record VolunteerEmailApprovalContext(Guid EventId, int EventYear);

public sealed record PrepareVolunteerEmailApprovalRequest(Guid EventId, string? Email);

public sealed record VolunteerEmailApprovalConfirmation(
    Guid EventId, int EventYear, string Email, string Confirmation);

public sealed record GrantVolunteerEmailApprovalRequest(Guid AttemptId, string? Confirmation);

public sealed record VolunteerEmailApprovalResult(
    Guid AttemptId,
    Guid EventId,
    int EventYear,
    string Email,
    string Outcome,
    string? ApprovalDisposition);
