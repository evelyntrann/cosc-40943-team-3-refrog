namespace ReFrog.Contracts.Administration;

public static class VolunteerAccessRemovalApi
{
    public const string Path = "api/v1/admin/volunteer-access-removals";
    public const string Account = "ACCOUNT";
    public const string EmailApproval = "EMAIL_APPROVAL";
    public const string RemoveRole = "REMOVE_ROLE";
    public const string RemoveRoleAndRestrict = "REMOVE_ROLE_AND_RESTRICT";
    public const string RevokeApproval = "REVOKE_APPROVAL";
    public const string Removed = "REMOVED";
    public const string AlreadyRemoved = "ALREADY_REMOVED";
}

public sealed record VolunteerRemovalTarget(string TargetKind, Guid TargetId, string Label);

public sealed record VolunteerRemovalContext(
    Guid EventId, string TargetKind, Guid TargetId, string Label, string State, bool? Restricted,
    IReadOnlyList<string> AllowedChoices, string Confirmation);

public sealed record VolunteerRemovalRequest(string? Confirmation, string? Choice, Guid AttemptId);

public sealed record VolunteerRemovalResult(
    Guid AttemptId, Guid EventId, string TargetKind, Guid TargetId, string Choice, string Outcome,
    bool? Restricted);
