using System.Text.Json.Serialization;

namespace ReFrog.Contracts.Authentication;

public sealed record SignInRequest(string Email, string Password, string? ReturnPath = null);

public static class VolunteerApprovalClaimOutcome
{
    public const string Granted = "GRANTED";
    public const string AlreadyActive = "ALREADY_ACTIVE";
    public const string NotRecorded = "NOT_RECORDED";
    public const string OutcomeUnknown = "OUTCOME_UNKNOWN";
}

public sealed record SignInResponse(
    Guid AccountId,
    string Email,
    bool IsAdministrator,
    string Destination,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    string? VolunteerApprovalClaim = null);

public sealed record CurrentSessionResponse(Guid AccountId, string Email, bool IsAdministrator);

public sealed record SignOutResponse(bool SignedOut);

public sealed record AntiforgeryTokenResponse(string Token);
